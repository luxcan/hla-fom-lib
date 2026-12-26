using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Conventions of the RPR FOM (docs/wire-design.md, "HLA 1.3 and RPR conventions"). "GRIM" is
/// SISO-STD-001-2015, the guidance for RPR FOM 2.0.
/// </summary>
/// <remarks>
/// HLA 1.3 has no strings with an encoding, no variant records and no array datatypes, so the 1.3
/// form of the RPR FOM spells them out as complex types; GRIM section 1 says both forms encode
/// identically. A complex type of exactly one of the shapes below is laid out as the type it stands
/// for, by the same code. Any other shape keeps the layout of an ordinary complex type.
/// </remarks>
internal sealed partial class TypeResolver {
    private const string CountNotePrefix = "RPRlengthlessArrayLength=";

    /// <summary>What separates note references: spaces in an IEEE 1516 file, commas in an HLA 1.3 one.</summary>
    private static readonly char[] NoteSeparators = { ' ', ',', '\t', '\r', '\n' };

    /// <summary>The RPR 2.0 complex types that are one string (GRIM 6.8.5.2).</summary>
    private static readonly string[] NullTerminatedNames = { "RTIobjectId", "RPRUserDefinedTag" };

    /// <summary>The RPR 2.0 padding arrays (GRIM 6.8.1.4: the name gives the encoding) and the boundary each reaches.</summary>
    private static readonly (string Name, int Boundary)[] PaddingTypeNames = { ("OctetPadding32Array", 4), ("OctetPadding64Array", 8) };

    /// <summary>
    /// The fields the HLA 1.3 form of RPR 2.0 files has where IEEE 1516 padding is implicit, and the boundary
    /// each reaches. GRIM page 181, note 7 asks for such fields but does not name them.
    /// </summary>
    private static readonly (string Name, int Boundary)[] PaddingFieldNames = { ("AutoPaddingTo16", 2), ("AutoPaddingTo32", 4) };

    /// <summary>The antenna patterns for which RPR 1.0 note 8 says the structure is empty: such a value is its discriminant alone.</summary>
    private static readonly string[] AntennaPatternsWithoutData = { "Other", "OmniDirectional" };

    private Dictionary<string, FomNote>? _notes;

    /// <summary>
    /// The type an HLA 1.3 complex type stands for, when it has exactly one of the RPR shapes: a
    /// null-terminated string, padding, a lengthless or counted array, a variant record or a RPR 1.0 record
    /// whose lengths its notes define; otherwise null.
    /// </summary>
    private (WireType Type, int Nesting)? BuildHla13RprShape(FixedRecordDataType record, int depth) {
        if (IsIeee1516(_document.Standard)) {
            return null;
        }

        return BuildObjectId(record, depth)
               ?? BuildPaddingType(record, depth)
               ?? BuildListType(record, depth)
               ?? BuildConditionalFields(record, depth)
               ?? BuildRpr1Record(record, depth);
    }

    /// <summary>
    /// A complex type of one <c>string</c> named as a RPR object ID or user-defined tag. RPR 2.0 states
    /// the terminator (GRIM 6.8.5.2). RPR 1.0 states it only for the strings of an ID list (its note 5), each
    /// of which ends with a NULL character; a single ID there is read by the RPR 2.0 rule too, by choice.
    /// </summary>
    private (WireType Type, int Nesting)? BuildObjectId(FixedRecordDataType record, int depth) {
        if (record.Fields.Count != 1 || !IsOne(record.Fields[0]) || !IsHla13Primitive(record.Fields[0].DataType, "string")) {
            return null;
        }

        if (!Array.Exists(NullTerminatedNames, name => NameComparison.AreEqual(name, record.Name)) &&
            !(NameComparison.AreEqual(record.Name, Rpr1ObjectId) && HasRpr1ObjectIdList())) {
            return null;
        }

        var (element, nesting) = ResolvePrimitive("char", depth);
        return ReferenceEquals(element, TooDeep)
            ? (TooDeep, nesting)
            : (LayOutNullTerminated(record, element, default), nesting);
    }

    /// <summary>The RPR 2.0 padding arrays: a complex type of one <c>octet</c> field of any count.</summary>
    private (WireType Type, int Nesting)? BuildPaddingType(FixedRecordDataType record, int depth) {
        var boundary = BoundaryNamed(PaddingTypeNames, record.Name);
        if (boundary == 0 || record.Fields.Count != 1 || !IsOpenList(record.Fields[0]) || !IsHla13Primitive(record.Fields[0].DataType, "octet")) {
            return null;
        }

        var (element, nesting) = ResolvePrimitive("octet", depth);
        return ReferenceEquals(element, TooDeep)
            ? (TooDeep, nesting)
            : (Padding(record.Name, record, element, record.Fields[0].Cardinality, boundary), nesting);
    }

    /// <summary>
    /// The RPR 2.0 array types: a field of cardinality <c>0+</c> or <c>1+</c> with the complex type's own
    /// name, alone (a lengthless array, GRIM 6.8.1.4) or after a <c>NumberOf…</c> count and the padding
    /// an <c>HLAvariableArray</c> has there (GRIM page 180, note 6).
    /// </summary>
    private (WireType Type, int Nesting)? BuildListType(FixedRecordDataType record, int depth) {
        var fields = record.Fields;
        if (fields.Count is 0 or > 3 ||
            !IsOpenList(fields[fields.Count - 1]) ||
            !NameComparison.AreEqual(fields[fields.Count - 1].Name, record.Name)) {
            return null;
        }

        var list = fields[fields.Count - 1];
        var isCounted = fields.Count > 1;
        var statedPadding = 0;
        if (isCounted &&
            (!fields[0].Name.StartsWith("NumberOf", StringComparison.OrdinalIgnoreCase) ||
             !IsOne(fields[0]) ||
             !IsHla13Primitive(fields[0].DataType, "unsigned long") ||
             (fields.Count == 3 && !IsFixedPadding(fields[1], out statedPadding)))) {
            return null;
        }

        var (element, nesting) = ResolveComponent(record, list.DataType, depth);
        if (ReferenceEquals(element, TooDeep)) {
            return (TooDeep, nesting);
        }

        if (element is null || (isCounted && statedPadding != Alignment.Pad(ArrayGeometry.CountSize, element.Boundary) - ArrayGeometry.CountSize)) {
            return null;
        }

        return (LayOutArray(
            record,
            element,
            isCounted ? WireArrayLayout.VariableCounted : WireArrayLayout.LengthFromBuffer,
            list.Cardinality,
            fixedCount: null,
            isCounted ? WireAssumptions.RprEncoding : WireAssumptions.LengthFromBuffer), nesting);
    }

    /// <summary>
    /// A variant record spelt out (GRIM 6.8.7, RPR 1.0 notes 7 and 34): an enumeration, the padding a
    /// variant record has there or the payload size of a <c>RPRextendedVariantRecord</c>, then fields of
    /// cardinality <c>0-1 (Field = Enumerator)</c>, each naming the first field and an enumerator no other names.
    /// An HLA 1.3 document lists all its padding, so its payload starts where the FOM says; in a document
    /// of unknown standard the padding must be what a variant record has (R9).
    /// </summary>
    private (WireType Type, int Nesting)? BuildConditionalFields(FixedRecordDataType record, int depth) {
        var fields = record.Fields;
        var statedPadding = 0;
        var hasPayloadSize = fields.Count > 1 && IsPayloadSize(fields[1]);
        var first = hasPayloadSize || (fields.Count > 1 && IsFixedPadding(fields[1], out statedPadding)) ? 2 : 1;
        if (fields.Count <= first || !IsOne(fields[0])) {
            return null;
        }

        var alternatives = new List<VariantAlternative>();
        foreach (var field in fields.Skip(first)) {
            if (!TryReadCondition(field.Cardinality.Text, out var conditionField, out var enumerator) ||
                !NameComparison.AreEqual(conditionField, fields[0].Name)) {
                return null;
            }

            alternatives.Add(new VariantAlternative(field.Name, enumerator, field.DataType));
        }

        // HLA 1.3 has no HLAother, so an enumerator of that name is not the default a 1516 variant would make of it.
        if (alternatives.Exists(alternative => alternative.IsOther)) {
            return null;
        }

        var (discriminant, nesting) = ResolveComponent(record, fields[0].DataType, depth);
        if (ReferenceEquals(discriminant, TooDeep)) {
            return (TooDeep, nesting);
        }

        if (discriminant is not WireEnumType { HasKnownValues: true } enumeration || !NamesDistinctValues(enumeration, alternatives)) {
            return null;
        }

        var (payloads, payloadNesting) = ResolvePayloads(record, alternatives, depth);
        nesting = Math.Max(nesting, payloadNesting);
        if (payloads is null) {
            return (TooDeep, nesting);
        }

        // A field with no datatype is a gap in the FOM, which the ordinary layout reports, not an alternative without data.
        var listedPayloadOffset = hasPayloadSize ? (int?)null : enumeration.FixedSize!.Value + statedPadding;
        if (payloads.Contains(null) ||
            (!IsPacked(record) && listedPayloadOffset is { } listed && listed != PayloadOffsetOf(enumeration, payloads, out _))) {
            return null;
        }

        if (NameComparison.AreEqual(record.Name, "AntennaPatternStruct")) {
            AddAntennaPatternsWithoutData(enumeration, alternatives, payloads);
        }

        return (LayOutVariant(record, fields[0].Name, alternatives, enumeration, payloads, hasPayloadSize, listedPayloadOffset, WireAssumptions.RprEncoding), nesting);
    }

    /// <summary>
    /// Adds an alternative without data for each of <see cref="AntennaPatternsWithoutData"/> that
    /// <paramref name="discriminant"/> has and whose values no field claims. Any other enumerator without
    /// a field has no known encoding and gets none.
    /// </summary>
    private static void AddAntennaPatternsWithoutData(WireEnumType discriminant, List<VariantAlternative> alternatives, List<WireType?> payloads) {
        foreach (var name in AntennaPatternsWithoutData) {
            var alternative = new VariantAlternative(name, name, null);
            if (discriminant.TryGetEnumerator(name, out _) && NamesDistinctValues(discriminant, new List<VariantAlternative>(alternatives) { alternative })) {
                alternatives.Add(alternative);
                payloads.Add(null);
            }
        }
    }

    /// <summary>True when each alternative names one enumerator of <paramref name="discriminant"/>, and no two share a value.</summary>
    private static bool NamesDistinctValues(WireEnumType discriminant, List<VariantAlternative> alternatives) {
        var claimed = new HashSet<long>();
        return alternatives.All(alternative =>
            discriminant.TryGetEnumerator(alternative.Enumerator!, out var enumerator) && enumerator.NumericValues.All(claimed.Add));
    }

    /// <summary>Reads <c>0-1 (Field = Enumerator)</c>.</summary>
    private static bool TryReadCondition(string? cardinality, out string field, out string enumerator) {
        field = "";
        enumerator = "";
        if (!TryReadQualified(cardinality, "0-1", out var condition)) {
            return false;
        }

        var sides = condition.Split('=');
        if (sides.Length != 2) {
            return false;
        }

        field = sides[0].Trim();
        enumerator = sides[1].Trim();
        return field.Length > 0 && enumerator.Length > 0;
    }

    /// <summary>Reads <paramref name="count"/>, then <c>(</c><paramref name="qualifier"/><c>)</c>.</summary>
    private static bool TryReadQualified(string? cardinality, string count, out string qualifier) {
        qualifier = "";
        var text = cardinality?.Trim() ?? "";
        if (!text.StartsWith(count, StringComparison.Ordinal)) {
            return false;
        }

        var rest = text.Substring(count.Length).Trim();
        if (rest.Length < 2 || rest[0] != '(' || rest[rest.Length - 1] != ')') {
            return false;
        }

        qualifier = rest.Substring(1, rest.Length - 2).Trim();
        return true;
    }

    /// <summary>
    /// The padding type of an HLA 1.3 <c>octet</c> field named as RPR 2.0 padding, a synthesised array one
    /// nesting level deeper; null for any other field.
    /// </summary>
    private (WireType Type, int Nesting)? PaddingFieldOf(RecordField field, int depth) {
        var boundary = BoundaryNamed(PaddingFieldNames, field.Name);
        if (boundary == 0 || !IsOpenList(field) || !IsHla13Primitive(field.DataType, "octet")) {
            return null;
        }

        var (element, nesting) = ResolvePrimitive("octet", depth + 1);
        return ReferenceEquals(element, TooDeep)
            ? (TooDeep, nesting)
            : (Padding(element.Name + "[]", null, element, field.Cardinality, boundary), nesting + 1);
    }

    private static WireArrayType Padding(string name, FomDataType? source, WireType element, FomCardinality cardinality, int boundary) {
        const WireArrayLayout Layout = WireArrayLayout.PaddingToBoundary;
        ArrayGeometry.TryCreate(element, Layout, cardinality, null, boundary, isPacked: false, out var geometry);
        return new WireArrayType(name, source, element, geometry, TypeSignature.OfArray(element, geometry)!, WireAssumptions.RprEncoding);
    }

    private static WireStringType LayOutNullTerminated(FomDataType source, WireType element, FomCardinality cardinality) {
        ArrayGeometry.TryCreate(element, WireArrayLayout.NullTerminated, cardinality, null, 0, isPacked: false, out var geometry);
        return new WireStringType(source.Name, source, element, geometry, WireTextEncoding.Latin1, WireAssumptions.RprEncoding);
    }

    /// <summary>Finds the count field of each list that names one while the fields of one record are laid out in order.</summary>
    private sealed class CountFields {
        private readonly TypeResolver _resolver;
        private readonly Dictionary<string, int> _positions = new(NameComparison.Comparer);
        private readonly HashSet<int> _used = new();

        public CountFields(TypeResolver resolver) {
            _resolver = resolver;
        }

        /// <summary>
        /// The position of the earlier field that the cardinality of <paramref name="source"/>
        /// (<c>1+ (Field)</c>) or its count note (<c>RPRlengthlessArrayLength=Field</c>) names as its
        /// element count; null when neither does, or it names anything but an unsigned scalar of at most 4 octets at a known offset that counts no other
        /// list. Call once per field, in order.
        /// </summary>
        /// <param name="source">The field about to be laid out.</param>
        /// <param name="type">Its type.</param>
        /// <param name="earlier">The fields laid out before it.</param>
        public int? Find(RecordField source, WireType type, List<WireField> earlier) {
            if (earlier.Count > 0) {
                // The first field of a repeated name keeps it.
                _positions.TryAdd(earlier[earlier.Count - 1].Name, earlier.Count - 1);
            }

            return type is WireArrayType { Layout: WireArrayLayout.LengthFromBuffer } &&
                   (_resolver.CountFieldNamedBy(source.Cardinality) ?? _resolver.CountNoteOf(source)) is { } name &&
                   _positions.TryGetValue(name, out var position) &&
                   earlier[position] is { Offset: not null, Type: WireScalarType { PrimitiveKind: PrimitiveKind.UnsignedInteger, FixedSize: <= 4 } } &&
                   _used.Add(position)
                ? position
                : null;
        }
    }

    /// <summary>What follows <c>RPRlengthlessArrayLength=</c> in a note <paramref name="field"/> refers to, or null.</summary>
    private string? CountNoteOf(RecordField field) {
        if (string.IsNullOrWhiteSpace(field.Notes)) {
            return null;
        }

        foreach (var label in field.Notes!.Split(NoteSeparators, StringSplitOptions.RemoveEmptyEntries)) {
            if (TryGetNote(label, out var note) && (CountNoteIn(note.Text) ?? CountNoteIn(note.Semantics)) is { } count) {
                return count;
            }
        }

        return null;
    }

    private static string? CountNoteIn(string? text) {
        var trimmed = text?.Trim() ?? "";
        return trimmed.StartsWith(CountNotePrefix, StringComparison.OrdinalIgnoreCase) ? trimmed.Substring(CountNotePrefix.Length).Trim() : null;
    }

    private bool TryGetNote(string label, [NotNullWhen(true)] out FomNote? note) {
        if (_notes is null) {
            _notes = new Dictionary<string, FomNote>(NameComparison.Comparer);
            foreach (var candidate in _document.Notes) {
                // The first note of a repeated label keeps it.
                _notes.TryAdd(candidate.Label ?? candidate.Name, candidate);
            }
        }

        return _notes.TryGetValue(label, out note);
    }

    /// <summary>True when <paramref name="dataTypeName"/> is the HLA 1.3 primitive <paramref name="primitive"/>, not a datatype of the document.</summary>
    private bool IsHla13Primitive(string? dataTypeName, string primitive) =>
        NameComparison.IsKeyword(dataTypeName, primitive) &&
        _document.TryResolveDataType(dataTypeName!, out var dataType) &&
        dataType.Origin == FomDataTypeOrigin.Hla13Primitive;

    /// <summary>True for a fixed number of <c>octet</c>s whose name says they are padding; <paramref name="size"/> is that number.</summary>
    private bool IsFixedPadding(RecordField field, out int size) {
        var isPadding = field.Name.IndexOf("Padding", StringComparison.OrdinalIgnoreCase) >= 0 && IsHla13Primitive(field.DataType, "octet");
        size = isPadding ? FixedCountOf(field.Cardinality) ?? (IsOne(field) ? 1 : 0) : 0;
        return size > 0;
    }

    /// <summary>True for the field that spells out the payload size of GRIM 6.8.5.5 in the HLA 1.3 form of RPR 2.0 files; the GRIM does not name it.</summary>
    private bool IsPayloadSize(RecordField field) =>
        NameComparison.AreEqual(field.Name, "AlternativeLengthInBytes") && IsOne(field) && IsHla13Primitive(field.DataType, "unsigned long");

    private static bool IsOne(RecordField field) => field.Cardinality.Kind == FomCardinalityKind.Unspecified || FixedCountOf(field.Cardinality) == 1;

    /// <summary>True for the cardinalities <c>0+</c> and <c>1+</c>.</summary>
    private static bool IsOpenList(RecordField field) =>
        field.Cardinality is { Kind: FomCardinalityKind.Range, Minimum: 0 or 1, Maximum: null };

    private static bool IsPadding(WireType? type) => type is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary };

    private static int BoundaryNamed((string Name, int Boundary)[] names, string name) =>
        Array.Find(names, entry => NameComparison.AreEqual(entry.Name, name)).Boundary;
}
