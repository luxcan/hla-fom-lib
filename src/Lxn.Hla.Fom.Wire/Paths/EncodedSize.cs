using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>
/// The size of a whole value of one type given the chosen alternatives and array counts,
/// laid out by the same rules as the type. Stateless.
/// </summary>
/// <remarks>
/// Each item is sized from its own start, which is valid because padding is measured from the start of the
/// aggregate that holds it. A choice or count is looked
/// up by the item's path, built as path resolution builds it: field names as the FOM spells them,
/// subscripts in decimal, a record payload's fields directly under the variant and any other payload
/// under the chosen enumerator name.
/// </remarks>
internal static class EncodedSize {
    /// <summary>The size of a value of <paramref name="type"/> at <paramref name="path"/>, or the WIRE4xxx finding.</summary>
    public static bool TryCompute(WireType type, string path, WireChoices choices, out int size, [NotNullWhen(false)] out WireFinding? error) {
        var fits = TrySizeOf(type, path, choices, out var octets, out error);
        size = fits ? (int)octets : 0;
        return fits;
    }

    /// <summary>The size of one item; every size returned fits an <see cref="int"/>.</summary>
    private static bool TrySizeOf(WireType type, string path, WireChoices choices, out long size, [NotNullWhen(false)] out WireFinding? error) {
        size = 0;
        switch (type) {
            case { FixedSize: { } fixedSize }:
                size = fixedSize;
                error = null;
                return true;

            case WireUnresolvedType unresolved:
                error = PathResolver.ThroughUnresolved(path, unresolved);
                return false;

            case WireArrayType { Layout: WireArrayLayout.PaddingToBoundary }:
                // On its own it starts on every boundary, so it is empty; as a field, TrySizeOfRecord sizes it.
                error = null;
                return true;

            case WireArrayType array:
                return TrySizeOfArray(array, path, choices, out size, out error);

            case WireRecordType record:
                return TrySizeOfRecord(record, path, choices, out size, out error);

            case WireVariantType variant:
                return TrySizeOfVariant(variant, path, choices, out size, out error);

            default:
                throw new InvalidOperationException($"A {type.Kind} type always has a fixed size.");
        }
    }

    /// <summary>
    /// An array of its fixed count, or of the count given for its path (WIRE4009 when there is none).
    /// </summary>
    private static bool TrySizeOfArray(WireArrayType array, string path, WireChoices choices, out long size, [NotNullWhen(false)] out WireFinding? error) {
        size = 0;
        int count;
        if (array.FixedCount is { } fixedCount) {
            count = fixedCount;
        } else if (!choices.TryGetCount(path, out count)) {
            error = WireFinding.ForPath(
                WireFindingKind.CountRequired,
                path,
                array.Name,
                $"The size of {FieldPathSyntax.Describe(path)} ({array.Name}) depends on its element count; give one for that path.");
            return false;
        }

        if (array.ElementStride is { } stride && count > 0) {
            size = array.FirstElementOffset + ArrayGeometry.SpanOf(count, stride, array.ElementType.FixedSize!.Value) + array.TerminatorSize;
            return Fits(size, path, array, out error);
        }

        // Each element sized on its own: a variable-size element needs its own choices or counts.
        long end = array.FirstElementOffset;
        for (var index = 0; index < count; index++) {
            if (!TrySizeOf(array.ElementType, FieldPathSyntax.Element(path, index), choices, out var elementSize, out error)) {
                return false;
            }

            // UNVERIFIED: IEEE 1516.2-2010 R7 and R8. Each element starts on the element boundary, with
            // nothing after the last element (implementations agree).
            end = (index == 0 ? end : Alignment.StartOf(0, end, array.ElementType.Boundary, array.IsPacked)) + elementSize;
            if (!Fits(end, path, array, out error)) {
                return false;
            }
        }

        size = end + array.TerminatorSize;
        error = null;
        return true;
    }

    /// <summary>A record whose fields are sized one by one, each padded to its own boundary unless the record is packed.</summary>
    private static bool TrySizeOfRecord(WireRecordType record, string path, WireChoices choices, out long size, [NotNullWhen(false)] out WireFinding? error) {
        size = 0;
        long end = 0;
        foreach (var field in record.Fields) {
            if (!TrySizeOf(field.Type, FieldPathSyntax.Child(path, field.Name), choices, out var fieldSize, out error)) {
                return false;
            }

            // UNVERIFIED: IEEE 1516.2-2010 R6. Padding before each field to that field's boundary and none
            // after the last field (implementations agree, beyond the verified trailing padding).
            end = Alignment.StartOf(0, end, field.Type.Boundary, record.IsPacked) + fieldSize;
            if (field.Type is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary } padding) {
                end += padding.PaddingLengthAt(0, end);
            }

            if (!Fits(end, path, record, out error)) {
                return false;
            }
        }

        size = end;
        error = null;
        return true;
    }

    /// <summary>
    /// A variant of the alternative chosen for its path: the payload offset, plus the payload's size
    /// when it carries data (R9, through <see cref="WireAlternative.PayloadOffset"/>).
    /// </summary>
    private static bool TrySizeOfVariant(WireVariantType variant, string path, WireChoices choices, out long size, [NotNullWhen(false)] out WireFinding? error) {
        size = 0;
        if (!VariantChoice.TrySelect(variant, path, choices, out var alternative, out var chosen, out error)) {
            return false;
        }

        long payloadSize = 0;
        if (alternative.Type is { } payload) {
            var payloadPath = payload is WireRecordType ? path : FieldPathSyntax.Child(path, chosen);
            if (!TrySizeOf(payload, payloadPath, choices, out payloadSize, out error)) {
                return false;
            }
        }

        // UNVERIFIED: IEEE 1516.2-2010 R9. The payload starts at PayloadOffset whichever alternative is chosen,
        // and a no-data alternative still has its padding written (implementations agree).
        size = alternative.PayloadOffset + payloadSize;
        return Fits(size, path, variant, out error);
    }

    /// <summary>
    /// WIRE4005 when <paramref name="size"/> is above <see cref="int.MaxValue"/> octets, which only a
    /// given count can cause (the model lays out nothing larger).
    /// </summary>
    private static bool Fits(long size, string path, WireType type, [NotNullWhen(false)] out WireFinding? error) {
        error = Alignment.IsOversize(size)
            ? WireFinding.ForPath(
                WireFindingKind.IndexOutOfRange,
                path,
                type.Name,
                $"With the counts given, {FieldPathSyntax.Describe(path)} ({type.Name}) would be larger than {int.MaxValue} octets.",
                expected: "at most " + int.MaxValue.ToString(CultureInfo.InvariantCulture) + " octets",
                actual: size.ToString(CultureInfo.InvariantCulture) + " octets")
            : null;
        return error is null;
    }
}
