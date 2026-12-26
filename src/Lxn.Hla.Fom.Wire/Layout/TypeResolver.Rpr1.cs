using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Records of RPR FOM 1.0 in which a field gives the length of another in a way only a note says
/// (docs/wire-design.md, "HLA 1.3 and RPR conventions"). Each is recognised by its exact name and
/// fields; anything else keeps the layout of an ordinary complex type.
/// </summary>
internal sealed partial class TypeResolver {
    private const string Rpr1ObjectId = "RTIObjectIdStruct";
    private const string Rpr1ObjectIdArray = "RTIObjectIdArrayStruct";

    /// <summary>The boundary the padding of a variable datum reaches (RPR 1.0 note 47).</summary>
    private const int DatumBoundary = 8;

    /// <summary>The size of the field before the length of a variable datum or an attribute pair.</summary>
    private const int IdentifierSize = 4;

    /// <summary>The wire type of a RPR 1.0 record whose lengths its notes define; null for any other record.</summary>
    private (WireType Type, int Nesting)? BuildRpr1Record(FixedRecordDataType record, int depth) =>
        BuildObjectIdList(record, depth) ?? BuildOpaqueValue(record, depth) ?? BuildSphericalHarmonic(record, depth);

    /// <summary>
    /// The RPR 1.0 list of object IDs (its note 5): <c>Length</c> is the octets of <c>ID</c>, which is
    /// null-terminated strings, then one NULL that ends the list.
    /// </summary>
    private (WireType Type, int Nesting)? BuildObjectIdList(FixedRecordDataType record, int depth) {
        if (!NameComparison.AreEqual(record.Name, Rpr1ObjectIdArray) || !HasRpr1ObjectIdList()) {
            return null;
        }

        var (length, _) = ResolvePrimitive("unsigned short", depth);
        var (element, elementNesting) = ResolveComponent(record, record.Fields[1].DataType, depth + 1);
        var nesting = elementNesting + 1;
        if (ReferenceEquals(length, TooDeep) || ReferenceEquals(element, TooDeep)) {
            return (TooDeep, nesting);
        }

        // Never an ordinary list: its length would then be read as a count of elements.
        if (element is not WireStringType { Layout: WireArrayLayout.NullTerminated }) {
            return (RejectField(record, 1, "lists elements that are not single strings, which Wire does not support"), nesting);
        }

        const WireArrayLayout Layout = WireArrayLayout.NullTerminatedList;
        ArrayGeometry.TryCreate(element, Layout, ZeroOrMore, null, 0, IsPacked(null), out var geometry);
        var list = new WireArrayType(element.Name + "[]", null, element, geometry, TypeSignature.OfArray(element, geometry)!, WireAssumptions.RprEncoding);
        return (LayOutRecord(record, new() { length, list }, (List: 1, Counter: 0, CountRule.Octets)), nesting);
    }

    /// <summary>
    /// The RPR 1.0 records of an identifier, a length and a value of type <c>any</c>, which is laid out as
    /// octets: <c>VariableDatumStruct</c>, whose length is in bits (note 46) and whose padding brings the
    /// value to a multiple of 64 bits (note 47), and <c>AttributePairStruct</c>, whose length is in octets.
    /// </summary>
    private (WireType Type, int Nesting)? BuildOpaqueValue(FixedRecordDataType record, int depth) {
        var fields = record.Fields;
        var isDatum = IsVariableDatum(record);
        if (!IsPacked(record) || (!isDatum && !IsAttributePair(record))) {
            return null;
        }

        var (identifier, identifierNesting) = ResolveComponent(record, fields[0].DataType, depth);
        var (length, _) = ResolvePrimitive("unsigned long", depth);
        var (octet, octetNesting) = ResolvePrimitive("octet", depth + 1);
        var nesting = Math.Max(identifierNesting, octetNesting + 1);
        if (ReferenceEquals(identifier, TooDeep) || ReferenceEquals(length, TooDeep) || ReferenceEquals(octet, TooDeep)) {
            return (TooDeep, nesting);
        }

        // The value must start 8 octets into the record, so that padding measured from the record is padding measured from the value.
        if (identifier?.FixedSize != IdentifierSize || !TryApplyCardinality(octet, ZeroOrMore, out var value, out _)) {
            return null;
        }

        var types = new List<WireType> { identifier, length, value };
        if (isDatum) {
            types.Add(Padding(octet.Name + "[]", null, octet, fields[3].Cardinality, DatumBoundary));
        }

        return (LayOutRecord(record, types, (List: 2, Counter: 1, isDatum ? CountRule.Bits : CountRule.Elements)), nesting);
    }

    /// <summary>
    /// The RPR 1.0 <c>SphericalHarmonicAntennaStruct</c>, which its note 12 takes from DIS as it is, off the
    /// usual alignment: the order N in one octet, (N + 1) * (N + 1) coefficients, then the reference system.
    /// That count comes from DIS and RPR 2.0; RPR 1.0 does not state it.
    /// </summary>
    private (WireType Type, int Nesting)? BuildSphericalHarmonic(FixedRecordDataType record, int depth) {
        if (!IsPacked(record) || !IsSphericalHarmonic(record)) {
            return null;
        }

        // The FOM makes the order a char, but it is a number.
        var (order, _) = ResolvePrimitive("unsigned char", depth);
        var (coefficient, coefficientNesting) = ResolvePrimitive("float", depth + 1);
        var (system, systemNesting) = ResolveComponent(record, record.Fields[2].DataType, depth);
        var nesting = Math.Max(coefficientNesting + 1, systemNesting);
        if (ReferenceEquals(order, TooDeep) || ReferenceEquals(coefficient, TooDeep) || ReferenceEquals(system, TooDeep)) {
            return (TooDeep, nesting);
        }

        if (system is not WireEnumType { FixedSize: 1 } || !TryApplyCardinality(coefficient, record.Fields[1].Cardinality, out var coefficients, out _)) {
            return null;
        }

        return (LayOutRecord(record, new() { order, coefficients, system }, (List: 1, Counter: 0, CountRule.HarmonicOrder)), nesting);
    }

    private bool IsVariableDatum(FixedRecordDataType record) =>
        NameComparison.AreEqual(record.Name, "VariableDatumStruct") &&
        record.Fields.Count == 4 &&
        NameComparison.AreEqual(record.Fields[0].Name, "DatumID") && IsOne(record.Fields[0]) &&
        IsOnePrimitive(record.Fields[1], "DatumLength", "unsigned long") &&
        IsOneOpaque(record.Fields[2], "DatumValue") &&
        NameComparison.AreEqual(record.Fields[3].Name, "Padding") &&
        IsOpenList(record.Fields[3]) &&
        IsHla13Primitive(record.Fields[3].DataType, "octet");

    private bool IsAttributePair(FixedRecordDataType record) =>
        NameComparison.AreEqual(record.Name, "AttributePairStruct") &&
        record.Fields.Count == 3 &&
        IsOnePrimitive(record.Fields[0], "AttributeHandle", "unsigned long") &&
        IsOnePrimitive(record.Fields[1], "ValueLength", "unsigned long") &&
        IsOneOpaque(record.Fields[2], "Value");

    private bool IsSphericalHarmonic(FixedRecordDataType record) =>
        NameComparison.AreEqual(record.Name, "SphericalHarmonicAntennaStruct") &&
        record.Fields.Count == 3 &&
        IsOnePrimitive(record.Fields[0], "Order", "char") &&
        NameComparison.AreEqual(record.Fields[1].Name, "Coefficients") &&
        record.Fields[1].Cardinality is { Kind: FomCardinalityKind.Range, Minimum: 1, Maximum: null } &&
        IsHla13Primitive(record.Fields[1].DataType, "float") &&
        NameComparison.AreEqual(record.Fields[2].Name, "ReferenceSystem") && IsOne(record.Fields[2]);

    /// <summary>
    /// True when the document lists object IDs as RPR 1.0 does, in <c>RTIObjectIdArrayStruct</c>: a
    /// <c>Length</c>, then an ID of cardinality <c>1+ (Length)</c>. Its note 5 says each string there ends
    /// with a NULL character. For another list under the same names no source says how its strings end.
    /// </summary>
    private bool HasRpr1ObjectIdList() =>
        _document.TryResolveDataType(Rpr1ObjectIdArray, out var dataType) &&
        dataType is FixedRecordDataType { Fields.Count: 2 } list &&
        IsOnePrimitive(list.Fields[0], "Length", "unsigned short") &&
        NameComparison.AreEqual(list.Fields[1].DataType, Rpr1ObjectId) &&
        NameComparison.IsKeyword(list.Fields[1].Cardinality.Text, "1+ (Length)");

    private bool IsOnePrimitive(RecordField field, string name, string primitive) =>
        NameComparison.AreEqual(field.Name, name) && IsOne(field) && IsHla13Primitive(field.DataType, primitive);

    private bool IsOneOpaque(RecordField field, string name) =>
        NameComparison.AreEqual(field.Name, name) && IsOne(field) && IsHla13Any(field.DataType);

    /// <summary>True for the HLA 1.3 type <c>any</c>, octets of no stated format, unless the document defines a datatype of that name.</summary>
    private bool IsHla13Any(string? dataTypeName) =>
        !IsIeee1516(_document.Standard) &&
        NameComparison.IsKeyword(dataTypeName, "any") &&
        !_document.TryResolveDataType(dataTypeName!, out _);
}
