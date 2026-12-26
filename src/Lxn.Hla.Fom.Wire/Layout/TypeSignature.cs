using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Builds <see cref="WireType.Signature"/>: a name-blind, deterministic description of the wire
/// format (grammar in docs/wire-design.md, "Signatures"). Padding is implied by the rules, so it is
/// not written; where an HLA 1.3 type has none and a value would differ, a mark says so. Records stay
/// nested and byte order is included.
/// </summary>
/// <remarks>
/// A signature copies its parts' signatures, so a type that holds one lower type twice doubles in
/// length at each level. The aggregate builders therefore stop at <see cref="MaxLength"/> and return
/// null, and the resolver makes such a type unresolved (docs/wire-design.md, "Resolution", Guards).
/// </remarks>
internal static class TypeSignature {
    /// <summary>The signature of an unresolved type.</summary>
    public const string Unresolved = "?";

    /// <summary>The longest signature written, in characters (64 KiB).</summary>
    public const int MaxLength = 65536;

    /// <summary>
    /// The interpretation letter, the size in bits, then <c>be</c> or <c>le</c> above 8 bits; for
    /// example <c>i32be</c>, <c>f64le</c>, <c>u8</c>, <c>x16be</c>.
    /// </summary>
    public static string OfScalar(int size, Endianness endianness, PrimitiveKind? kind) {
        var bits = (size * 8L).ToString(CultureInfo.InvariantCulture);
        var order = size > 1 && endianness != Endianness.Unspecified
            ? endianness == Endianness.Little ? "le" : "be"
            : "";
        return LetterOf(kind) + bits + order;
    }

    /// <summary><c>e(</c> the representation <c>)</c>, for example <c>e(i32be)</c> for HLAboolean.</summary>
    public static string OfEnumeration(WireScalarType representation) => "e(" + representation.Signature + ")";

    /// <summary><c>sa</c> for HLAASCIIstring, <c>su</c> for HLAunicodeString, <c>sz</c> for a null-terminated string.</summary>
    public static string OfString(WireTextEncoding encoding, WireArrayLayout layout) =>
        layout == WireArrayLayout.NullTerminated ? "sz" : encoding == WireTextEncoding.Latin1 ? "sa" : "su";

    /// <summary>
    /// The element, then <c>[n]</c> (fixed), <c>[#]</c> (counted), <c>[*]</c> (length from buffer) or
    /// <c>[padN]</c> (padding to a boundary of N octets) or <c>[z]</c> (up to a zero octet), with <c>~</c> after the bracket when packed elements
    /// leave their boundary; null when that is longer than <see cref="MaxLength"/>.
    /// </summary>
    public static string? OfArray(WireType element, in ArrayGeometry geometry) {
        var count = geometry.Layout switch {
            WireArrayLayout.Fixed => geometry.FixedCount.GetValueOrDefault().ToString(CultureInfo.InvariantCulture),
            WireArrayLayout.VariableCounted => "#",
            WireArrayLayout.PaddingToBoundary => "pad" + geometry.PaddingBoundary.ToString(CultureInfo.InvariantCulture),
            WireArrayLayout.NullTerminatedList => "z",
            _ => "*",
        };
        var isOffBoundary = LeavesBoundary(element, geometry.IsPacked, geometry.FixedCount ?? geometry.Cardinality.Maximum);
        return Bounded(element.Signature + Brackets(count, isOffBoundary));
    }

    /// <summary>
    /// <c>{</c> the fields separated by commas <c>}</c>; a run of identical adjacent fields is <c>T*n</c>,
    /// and a list counted by the field at position i is its element, then <c>[=i]</c>,
    /// or <c>[=ib]</c>, <c>[=iz]</c> or <c>[=ih]</c> when that field gives its length in bits, its octets up to a
    /// zero octet or its harmonic order. A field that a
    /// packed record does not always start on its boundary has <c>~</c> before it.
    /// Null when that is longer than <see cref="MaxLength"/>.
    /// </summary>
    public static string? OfRecord(IReadOnlyList<WireField> fields) {
        var text = new StringBuilder("{");
        var index = 0;
        while (index < fields.Count) {
            var signature = OfField(fields[index]);
            var run = 1;
            while (index + run < fields.Count && OfField(fields[index + run]) == signature) {
                run++;
            }

            if (index > 0) {
                text.Append(',');
            }

            text.Append(signature);
            if (run > 1) {
                text.Append('*').Append(run.ToString(CultureInfo.InvariantCulture));
            }

            if (text.Length > MaxLength) {
                return null;
            }

            index += run;
        }

        return Bounded(text.Append('}').ToString());
    }

    /// <summary>
    /// <c>&lt;</c>, the discriminant, <c>+u32be</c> when a payload size follows it or <c>@N</c> when the FOM
    /// lists a payload offset N other than R9's, <c>|</c>, then the alternatives separated by <c>;</c>, then
    /// <c>&gt;</c>; null when that is longer than <see cref="MaxLength"/>. Each alternative is the
    /// discriminant values it is selected by, as they are read, joined by <c>/</c>, a <c>:</c>, then its type or
    /// <c>-</c> for no data. Alternatives a value selects come first, sorted by their smallest value;
    /// then, in declaration order, every other alternative that has a datatype (no value selects it,
    /// but its boundary still counts towards R9), written with no values; then <c>*</c>, standing for
    /// the HLAother default, last. An alternative that neither is selected nor has data changes no
    /// octet, so it is left out.
    /// </summary>
    public static string? OfVariant(WireType discriminant, IReadOnlyList<WireAlternative> alternatives, WireAlternative? other, bool hasPayloadSize, int? unusualPayloadOffset) {
        var selected = alternatives
            .Where(alternative => alternative.DiscriminantValues.Count > 0)
            .Select(alternative => (Values: alternative.DiscriminantValues.Select(value => ScalarReader.AsRead(value, Discriminants.ScalarOf(discriminant))).Distinct().OrderBy(value => value).ToList(), Alternative: alternative))
            .OrderBy(part => part.Values[0])
            .Select(part => (Label: string.Join("/", part.Values.Select(value => value.ToString(CultureInfo.InvariantCulture))), part.Alternative));
        var unselected = alternatives
            .Where(alternative => alternative.DiscriminantValues.Count == 0 && alternative.Type is not null && !ReferenceEquals(alternative, other))
            .Select(alternative => (Label: "", Alternative: alternative));
        var parts = selected.Concat(unselected);
        if (other is not null) {
            parts = parts.Concat(new[] { (Label: "*", Alternative: other) });
        }

        var text = new StringBuilder("<").Append(discriminant.Signature).Append(hasPayloadSize ? "+u32be" : "");
        if (unusualPayloadOffset is { } offset) {
            text.Append('@').Append(offset.ToString(CultureInfo.InvariantCulture));
        }

        text.Append('|');
        var first = true;
        foreach (var (label, alternative) in parts) {
            if (!first) {
                text.Append(';');
            }

            text.Append(label).Append(':').Append(OfPayload(alternative));
            if (text.Length > MaxLength) {
                return null;
            }

            first = false;
        }

        return Bounded(text.Append('>').ToString());
    }

    private static string OfField(WireField field) =>
        (field.IsOffBoundary ? "~" : "") +
        (field is { CountFieldIndex: { } counter, Type: WireArrayType list }
            ? list.ElementType.Signature + Brackets("=" + counter.ToString(CultureInfo.InvariantCulture) + MarkOf(field.CountRule), LeavesBoundary(list.ElementType, list.IsPacked, list.Cardinality.Maximum))
            : field.Type.Signature);

    private static string MarkOf(CountRule rule) => rule switch {
        CountRule.Bits => "b",
        CountRule.Octets => "z",
        CountRule.HarmonicOrder => "h",
        _ => "",
    };

    /// <summary>True when an element after the first of a packed array can start off its boundary; <paramref name="maximum"/> is the most elements, null for any number.</summary>
    private static bool LeavesBoundary(WireType element, bool isPacked, int? maximum) =>
        isPacked && maximum is null or > 1 && element.SizeMultiple < element.Boundary;

    private static string Brackets(string count, bool isOffBoundary) => (isOffBoundary ? "[~" : "[") + count + "]";

    private static string? Bounded(string signature) => signature.Length > MaxLength ? null : signature;

    private static string OfPayload(WireAlternative alternative) => alternative.Type?.Signature ?? "-";

    private static string LetterOf(PrimitiveKind? kind) => kind switch {
        PrimitiveKind.SignedInteger => "i",
        PrimitiveKind.UnsignedInteger => "u",
        PrimitiveKind.FloatingPoint => "f",
        PrimitiveKind.Character => "c",
        PrimitiveKind.Boolean => "b",
        _ => "x",
    };
}
