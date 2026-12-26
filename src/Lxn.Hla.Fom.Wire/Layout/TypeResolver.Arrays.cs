using System.Diagnostics.CodeAnalysis;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>Arrays and strings (docs/wire-design.md, "Resolution" and "HLA 1.3 and RPR conventions").</summary>
internal sealed partial class TypeResolver {
    // The custom array encodings in the registry, compared ignoring case and trimmed. All are defined by
    // SISO-STD-001-2015 (the RPR FOM 2.0 guidance), sections 6.8.5.1 to 6.8.5.4.
    private const string RprLengthlessArray = "RPRlengthlessArray";
    private const string RprNullTerminatedArray = "RPRnullTerminatedArray";
    private const string RprPaddingTo32Array = "RPRpaddingTo32Array";
    private const string RprPaddingTo64Array = "RPRpaddingTo64Array";

    /// <summary>
    /// An array: its element, a layout from the encoding and cardinality, then the placement of the
    /// count and elements (R7, R8). An element that takes every remaining octet is never in tail
    /// position, so such an array is WIRE1004.
    /// </summary>
    private (WireType Type, int Nesting) BuildArray(ArrayDataType array, int depth) {
        var (element, nesting) = ResolveComponent(array, array.DataType, depth);
        if (ReferenceEquals(element, TooDeep)) {
            return (TooDeep, nesting);
        }

        if (element is null) {
            return (Unresolved(array, WireFindingKind.UnsupportedConstruct,
                $"Array datatype '{array.Name}' names no element datatype; it is not laid out."), nesting);
        }

        if (array.EncodingKind == FomEncodingKind.Custom && BuildRprArray(array, element) is { } rprArray) {
            return (rprArray, nesting);
        }

        if (!TryChooseArrayLayout(array, out var choice, out var rejected)) {
            return (rejected, nesting);
        }

        return (LayOutArray(array, element, choice.Layout, array.Cardinality, choice.FixedCount, choice.Assumptions), nesting);
    }

    /// <summary>
    /// The array <paramref name="source"/> stands for, or the unresolved type and its finding: an element
    /// that takes every remaining octet, or is padding, or a size or signature that is too large.
    /// </summary>
    private WireType LayOutArray(
        FomDataType source,
        WireType element,
        WireArrayLayout layout,
        FomCardinality cardinality,
        int? fixedCount,
        WireAssumptions assumptions) {
        if (element.TakesRemainder) {
            return Unresolved(source, WireFindingKind.UnsupportedConstruct,
                $"Array datatype '{source.Name}' has element '{element.Name}', which takes every remaining octet; " +
                "that is only laid out in tail position, so the array is not laid out.");
        }

        if (IsPadding(element)) {
            return Unresolved(source, WireFindingKind.UnsupportedConstruct,
                $"Array datatype '{source.Name}' has element '{element.Name}', which is padding; " +
                "that is only laid out as a record field, so the array is not laid out.");
        }

        if (!ArrayGeometry.TryCreate(element, layout, cardinality, fixedCount, 0, IsPacked(source), out var geometry)) {
            return Oversize(source);
        }

        if (TextEncodingOf(source, element, layout) is { } textEncoding) {
            return new WireStringType(source.Name, source, element, geometry, textEncoding, assumptions);
        }

        return TypeSignature.OfArray(element, geometry) is { } signature
            ? new WireArrayType(source.Name, source, element, geometry, signature, assumptions)
            : SignatureTooLong(source);
    }

    /// <summary>
    /// An array with the RPR null-terminated or padding encoding, or null for any other encoding. The
    /// NULL element is defined for ASCII strings only (6.8.5.2), so any other element, and any
    /// cardinality that is not variable, is WIRE1004.
    /// </summary>
    private WireType? BuildRprArray(ArrayDataType array, WireType element) {
        var paddingBoundary =
            NameComparison.IsKeyword(array.Encoding, RprPaddingTo32Array) ? 4
            : NameComparison.IsKeyword(array.Encoding, RprPaddingTo64Array) ? 8
            : 0;
        var isNullTerminated = NameComparison.IsKeyword(array.Encoding, RprNullTerminatedArray);
        if (paddingBoundary == 0 && !isNullTerminated) {
            return null;
        }

        if (array.Cardinality.Kind is not (FomCardinalityKind.Dynamic or FomCardinalityKind.Range) || FixedCountOf(array.Cardinality) is not null) {
            return RejectArray(array, WireFindingKind.UnsupportedConstruct,
                $"has encoding '{array.Encoding}' and cardinality '{array.Cardinality.Text}', which is not a variable count");
        }

        var isCharacter = NameComparison.AreEqual(element.Name, "HLAASCIIchar");
        if (element is not WireScalarType { FixedSize: 1 } || (isNullTerminated && !isCharacter)) {
            return RejectArray(array, WireFindingKind.UnsupportedConstruct,
                $"has encoding '{array.Encoding}' over '{element.Name}', which is not {(isNullTerminated ? "a one-octet HLAASCIIchar" : "one octet")}");
        }

        return isNullTerminated
            ? LayOutNullTerminated(array, element, array.Cardinality)
            : Padding(array.Name, array, element, array.Cardinality, paddingBoundary);
    }

    /// <summary>
    /// The layout an array's encoding and cardinality give, with the convention flags it rests on.
    /// When there is none, <paramref name="rejected"/> is the unresolved array, its finding reported
    /// (WIRE1002 or WIRE1004).
    /// </summary>
    private bool TryChooseArrayLayout(
        ArrayDataType array,
        out (WireArrayLayout Layout, int? FixedCount, WireAssumptions Assumptions) choice,
        [NotNullWhen(false)] out WireUnresolvedType? rejected) {
        choice = default;
        rejected = null;
        var cardinality = array.Cardinality;
        var fixedCount = FixedCountOf(cardinality);
        var isLengthless = array.EncodingKind == FomEncodingKind.Custom && NameComparison.IsKeyword(array.Encoding, RprLengthlessArray);
        if (array.EncodingKind == FomEncodingKind.Custom && !isLengthless) {
            rejected = RejectArray(array, WireFindingKind.UnsupportedEncoding,
                $"has encoding '{array.Encoding}', which is neither standard nor a registered convention");
        } else if (cardinality.Kind == FomCardinalityKind.Unrecognized) {
            rejected = RejectArray(array, WireFindingKind.UnsupportedConstruct,
                $"has cardinality '{cardinality.Text}', which Wire does not support");
        } else if (array.EncodingKind == FomEncodingKind.HlaVariableArray) {
            choice = (WireArrayLayout.VariableCounted, null, WireAssumptions.None);
        } else if (fixedCount is not null) {
            // HLAfixedArray; the convention "No <encoding> on a 1516 array" (a fixed cardinality is taken
            // as HLAfixedArray); or the convention "RPRlengthlessArray" with a fixed cardinality.
            var inferred = array.EncodingKind == FomEncodingKind.Unspecified ? WireAssumptions.ArrayEncodingInferred : WireAssumptions.None;
            choice = (WireArrayLayout.Fixed, fixedCount, inferred);
        } else if (isLengthless && cardinality.Kind is FomCardinalityKind.Dynamic or FomCardinalityKind.Range) {
            // Convention "RPRlengthlessArray" with a Dynamic or range cardinality: the elements fill the rest of the value.
            choice = (WireArrayLayout.LengthFromBuffer, null, WireAssumptions.LengthFromBuffer);
        } else if (array.EncodingKind == FomEncodingKind.Unspecified) {
            rejected = RejectArray(array, WireFindingKind.UnsupportedEncoding,
                $"states no encoding, and its cardinality '{cardinality.Text}' is not one fixed count");
        } else {
            rejected = RejectArray(array, WireFindingKind.UnsupportedConstruct,
                $"has encoding '{array.Encoding}' and cardinality '{cardinality.Text}', which is not one fixed count" +
                (isLengthless ? ", a range nor Dynamic" : ""));
        }

        return rejected is null;
    }

    private WireUnresolvedType RejectArray(ArrayDataType array, WireFindingKind reason, string why) =>
        Unresolved(array, reason, $"Array datatype '{array.Name}' {why}; it is not laid out.");

    /// <summary>The count of a fixed cardinality, or of a range whose bounds are equal; otherwise null.</summary>
    private static int? FixedCountOf(FomCardinality cardinality) => cardinality.Kind switch {
        FomCardinalityKind.Fixed => cardinality.Minimum,
        FomCardinalityKind.Range when cardinality.Maximum is { } maximum && cardinality.Minimum == maximum => maximum,
        _ => null,
    };

    /// <summary>
    /// The text encoding of a counted array that is a string by name (R10, R11): the array is named
    /// <c>HLAASCIIstring</c> or <c>HLAunicodeString</c>, or its element <c>HLAASCIIchar</c> or
    /// <c>HLAunicodeChar</c>. Never by element shape, so octet arrays stay generic; but a named one
    /// whose element is not a scalar of one octet (Latin-1) or two (UTF-16) stays generic too.
    /// </summary>
    private static WireTextEncoding? TextEncodingOf(FomDataType array, WireType element, WireArrayLayout layout) {
        if (layout != WireArrayLayout.VariableCounted || element is not WireScalarType) {
            return null;
        }

        // UNVERIFIED: IEEE 1516.2-2010 R10 and R11. The layouts are verified against the MIM file; that
        // HLAASCIIstring text is Latin-1 and HLAunicodeString has no byte order mark is where the
        // implementations agree.
        WireTextEncoding? encoding =
            NameComparison.AreEqual(array.Name, "HLAASCIIstring") || NameComparison.AreEqual(element.Name, "HLAASCIIchar") ? WireTextEncoding.Latin1
            : NameComparison.AreEqual(array.Name, "HLAunicodeString") || NameComparison.AreEqual(element.Name, "HLAunicodeChar") ? WireTextEncoding.Utf16BigEndian
            : null;
        var characterSize = encoding == WireTextEncoding.Latin1 ? 1 : 2;
        return encoding is not null && element.FixedSize == characterSize ? encoding : null;
    }

    /// <summary>A type whose size or an offset in it is above <see cref="int.MaxValue"/> octets: WIRE1004.</summary>
    private WireUnresolvedType Oversize(FomDataType dataType) =>
        Unresolved(dataType, WireFindingKind.UnsupportedConstruct,
            $"Datatype '{dataType.Name}' would take more than {int.MaxValue} octets; it is not laid out.");

    /// <summary>
    /// A type a value of which holds more items than a walk visits in one call (<see cref="WalkItems.Limit"/>):
    /// WIRE1004. Bounds the work of decoding, building and sizing a value whatever the model, such as a
    /// FOM whose records each hold the one below them twice.
    /// </summary>
    private WireUnresolvedType TooManyItems(FomDataType dataType) =>
        Unresolved(dataType, WireFindingKind.UnsupportedConstruct,
            $"Datatype '{dataType.Name}' holds more than {WalkItems.Limit} fields, elements, discriminants and payloads, " +
            "more than a decoder walks in one value; it is not laid out.");

    /// <summary>
    /// A type whose signature would be longer than <see cref="TypeSignature.MaxLength"/> characters: WIRE1004.
    /// Bounds the work and memory of a FOM whose types each hold one lower type more than once.
    /// </summary>
    private WireUnresolvedType SignatureTooLong(FomDataType dataType) =>
        Unresolved(dataType, WireFindingKind.UnsupportedConstruct,
            $"Datatype '{dataType.Name}' has a signature longer than {TypeSignature.MaxLength} characters, too large to describe; it is not laid out.");
}
