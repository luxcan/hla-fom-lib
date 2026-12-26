using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The typed companions read from the raw text when a document is sealed: every token each one
/// knows, the HLA 1.3 spellings, and text it does not know, which never throws and keeps the raw text.
/// </summary>
public sealed class TypedValuesTests {
    // ---- FomCardinality.Parse -----------------------------------------------------------------

    [Theory]
    [InlineData(null, FomCardinalityKind.Unspecified, null, null)]
    [InlineData("", FomCardinalityKind.Unspecified, null, null)]
    [InlineData("   ", FomCardinalityKind.Unspecified, null, null)]
    [InlineData("3", FomCardinalityKind.Fixed, 3, 3)]
    [InlineData("0", FomCardinalityKind.Fixed, 0, 0)]
    [InlineData(" 12 ", FomCardinalityKind.Fixed, 12, 12)]
    [InlineData("Dynamic", FomCardinalityKind.Dynamic, null, null)]
    [InlineData("dynamic", FomCardinalityKind.Dynamic, null, null)]
    [InlineData(" DYNAMIC ", FomCardinalityKind.Dynamic, null, null)]
    [InlineData("[1..10]", FomCardinalityKind.Range, 1, 10)]
    [InlineData("[ 0 .. 5 ]", FomCardinalityKind.Range, 0, 5)]
    [InlineData("[2..2]", FomCardinalityKind.Range, 2, 2)]
    [InlineData("0+", FomCardinalityKind.Range, 0, null)]
    [InlineData("1+", FomCardinalityKind.Range, 1, null)]
    [InlineData("12+", FomCardinalityKind.Range, 12, null)]
    [InlineData("-1", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("+3", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("3.5", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("1 2", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("99999999999", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("many", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("+", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("Dynamic+", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("1..10", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[3]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[1..]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[..3]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[10..1]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[1..2..3]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[1..Dynamic]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[1..10],[1..5]", FomCardinalityKind.Unrecognized, null, null)]
    [InlineData("[1..10][1..5]", FomCardinalityKind.Unrecognized, null, null)]
    public void Cardinality_Parse_ReadsTheShapeAndKeepsTheText(string? text, FomCardinalityKind kind, int? minimum, int? maximum) {
        var cardinality = FomCardinality.Parse(text);

        Assert.Equal(kind, cardinality.Kind);
        Assert.Equal(minimum, cardinality.Minimum);
        Assert.Equal(maximum, cardinality.Maximum);
        Assert.Same(text, cardinality.Text);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2147483647")]
    public void Cardinality_Fixed_HasMinimumEqualToMaximum(string text) {
        var cardinality = FomCardinality.Parse(text);

        Assert.Equal(FomCardinalityKind.Fixed, cardinality.Kind);
        Assert.NotNull(cardinality.Maximum);
        Assert.Equal(cardinality.Minimum, cardinality.Maximum);
    }

    [Fact]
    public void Cardinality_Default_IsUnspecifiedWithNoText() {
        var cardinality = default(FomCardinality);

        Assert.Equal(FomCardinalityKind.Unspecified, cardinality.Kind);
        Assert.Null(cardinality.Text);
        Assert.Null(cardinality.Minimum);
        Assert.Null(cardinality.Maximum);
        Assert.Equal(FomCardinality.Parse(null), cardinality);
    }

    [Fact]
    public void Cardinality_Equality_ComparesKindTextAndBounds() {
        var three = FomCardinality.Parse("3");

        Assert.True(three == FomCardinality.Parse("3"));
        Assert.False(three != FomCardinality.Parse("3"));
        Assert.True(three.Equals((object)FomCardinality.Parse("3")));
        Assert.Equal(three.GetHashCode(), FomCardinality.Parse("3").GetHashCode());

        Assert.True(three != FomCardinality.Parse(" 3 "));
        Assert.True(three != FomCardinality.Parse("4"));
        Assert.True(FomCardinality.Parse("") != FomCardinality.Parse(null));
        Assert.True(FomCardinality.Parse("Dynamic") != FomCardinality.Parse("dynamic"));
        Assert.False(three.Equals("3"));
        Assert.False(three.Equals(null));
    }

    [Theory]
    [InlineData("3")]
    [InlineData(" [1..10] ")]
    [InlineData("whatever")]
    [InlineData("")]
    public void Cardinality_ToString_ReturnsTheRawText(string text) {
        Assert.Equal(text, FomCardinality.Parse(text).ToString());
    }

    [Fact]
    public void Cardinality_ToStringWithoutText_ReturnsAnEmptyString() {
        Assert.Equal(string.Empty, FomCardinality.Parse(null).ToString());
    }

    // ---- cardinality on its four owners -------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("Dynamic")]
    [InlineData("[1..4]")]
    [InlineData("1+")]
    [InlineData("two")]
    public void Cardinality_OnEveryOwner_IsParsedAtSealAndKeepsTheRawText(string? text) {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var attribute = new FomAttribute { Name = "Load", CardinalityText = text };
        var parameter = new FomParameter { Name = "Count", CardinalityText = text };
        var array = new ArrayDataType { Name = "Loads", CardinalityText = text };
        var field = new RecordField { Name = "Tension", CardinalityText = text };
        var objectClass = new FomObjectClass { Name = "HLAobjectRoot" };
        objectClass.Attributes.Add(attribute);
        var interactionClass = new FomInteractionClass { Name = "HLAinteractionRoot" };
        interactionClass.Parameters.Add(parameter);
        var record = new FixedRecordDataType { Name = "Line" };
        record.Fields.Add(field);
        document.ObjectClasses.Add(objectClass);
        document.InteractionClasses.Add(interactionClass);
        document.DataTypes.ArrayDataTypes.Add(array);
        document.DataTypes.FixedRecordDataTypes.Add(record);

        document.Seal();

        var expected = FomCardinality.Parse(text);
        Assert.Equal(expected, attribute.Cardinality);
        Assert.Equal(expected, parameter.Cardinality);
        Assert.Equal(expected, array.Cardinality);
        Assert.Equal(expected, field.Cardinality);
        Assert.Same(text, attribute.Cardinality.Text);
        Assert.Same(text, parameter.Cardinality.Text);
        Assert.Same(text, array.Cardinality.Text);
        Assert.Same(text, field.Cardinality.Text);
    }

    // ---- transportation and order -------------------------------------------------------------

    [Theory]
    [InlineData(null, FomTransportationKind.Unspecified)]
    [InlineData("", FomTransportationKind.Unspecified)]
    [InlineData("  ", FomTransportationKind.Unspecified)]
    [InlineData("HLAreliable", FomTransportationKind.Reliable)]
    [InlineData("reliable", FomTransportationKind.Reliable)]
    [InlineData("RELIABLE", FomTransportationKind.Reliable)]
    [InlineData(" HLAreliable ", FomTransportationKind.Reliable)]
    [InlineData("HLAbestEffort", FomTransportationKind.BestEffort)]
    [InlineData("best_effort", FomTransportationKind.BestEffort)]
    [InlineData("hlabesteffort", FomTransportationKind.BestEffort)]
    [InlineData("HLAmulticast", FomTransportationKind.Custom)]
    [InlineData("bestEffort", FomTransportationKind.Custom)]
    public void Transportation_IsReadOnAttributesAndInteractionClassesAndTheRawTextKept(string? text, FomTransportationKind kind) {
        var (attribute, interactionClass) = SealedMembersWith(transportation: text, order: null);

        Assert.Equal(kind, attribute.TransportationKind);
        Assert.Equal(kind, interactionClass.TransportationKind);
        Assert.Same(text, attribute.Transportation);
        Assert.Same(text, interactionClass.Transportation);
    }

    [Theory]
    [InlineData(null, FomOrderKind.Unspecified)]
    [InlineData("", FomOrderKind.Unspecified)]
    [InlineData("Receive", FomOrderKind.Receive)]
    [InlineData("receive", FomOrderKind.Receive)]
    [InlineData("TimeStamp", FomOrderKind.TimeStamp)]
    [InlineData("timestamp", FomOrderKind.TimeStamp)]
    [InlineData(" TIMESTAMP ", FomOrderKind.TimeStamp)]
    [InlineData("Causal", FomOrderKind.Unrecognized)]
    [InlineData("Time Stamp", FomOrderKind.Unrecognized)]
    public void Order_IsReadOnAttributesAndInteractionClassesAndTheRawTextKept(string? text, FomOrderKind kind) {
        var (attribute, interactionClass) = SealedMembersWith(transportation: null, order: text);

        Assert.Equal(kind, attribute.OrderKind);
        Assert.Equal(kind, interactionClass.OrderKind);
        Assert.Same(text, attribute.Order);
        Assert.Same(text, interactionClass.Order);
    }

    // ---- basic and array datatypes ------------------------------------------------------------

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("32", 32)]
    [InlineData(" 8 ", 8)]
    [InlineData("0", 0)]
    [InlineData("32 bits", null)]
    [InlineData("-8", null)]
    [InlineData("large", null)]
    [InlineData("99999999999", null)]
    public void BasicSize_IsReadAsBits(string? text, int? bits) {
        var basic = SealedDataType(new BasicDataType { Name = "Word", Size = text });

        Assert.Equal(bits, basic.SizeInBits);
        Assert.Same(text, basic.Size);
    }

    [Theory]
    [InlineData(null, Endianness.Unspecified)]
    [InlineData("", Endianness.Unspecified)]
    [InlineData("Big", Endianness.Big)]
    [InlineData("big", Endianness.Big)]
    [InlineData("Little", Endianness.Little)]
    [InlineData(" LITTLE ", Endianness.Little)]
    [InlineData("Middle", Endianness.Unspecified)]
    [InlineData("BigEndian", Endianness.Unspecified)]
    public void BasicEndian_IsReadAsAByteOrder(string? text, Endianness endianness) {
        var basic = SealedDataType(new BasicDataType { Name = "Word", Endian = text });

        Assert.Equal(endianness, basic.Endianness);
        Assert.Same(text, basic.Endian);
    }

    [Theory]
    [InlineData(null, FomEncodingKind.Unspecified)]
    [InlineData(" ", FomEncodingKind.Unspecified)]
    [InlineData("HLAfixedArray", FomEncodingKind.HlaFixedArray)]
    [InlineData("hlafixedarray", FomEncodingKind.HlaFixedArray)]
    [InlineData("HLAvariableArray", FomEncodingKind.HlaVariableArray)]
    [InlineData(" HLAVARIABLEARRAY ", FomEncodingKind.HlaVariableArray)]
    [InlineData("RPRlengthlessArray", FomEncodingKind.Custom)]
    [InlineData("HLAfixedRecord", FomEncodingKind.Custom)]
    public void ArrayEncoding_IsReadAndTheRawTextKept(string? text, FomEncodingKind kind) {
        var array = SealedDataType(new ArrayDataType { Name = "Loads", Encoding = text });

        Assert.Equal(kind, array.EncodingKind);
        Assert.Same(text, array.Encoding);
    }

    // ---- enumerators and variant alternatives -------------------------------------------------

    [Theory]
    [InlineData(null, new long[0])]
    [InlineData("", new long[0])]
    [InlineData("1", new long[] { 1 })]
    [InlineData("1, 2", new long[] { 1, 2 })]
    [InlineData(" 7 ,8,9 ", new long[] { 7, 8, 9 })]
    [InlineData("-3", new long[] { -3 })]
    [InlineData("9223372036854775807", new long[] { long.MaxValue })]
    [InlineData("1, x", new long[0])]
    [InlineData("1,,2", new long[0])]
    [InlineData("1.5", new long[0])]
    [InlineData("1 2", new long[0])]
    [InlineData("9223372036854775808", new long[0])]
    public void EnumeratorValues_AreReadAsIntegersOrNotAtAll(string? text, long[] values) {
        var enumerator = new EnumeratorValue { Name = "Port", Values = text };
        var enumerated = new EnumeratedDataType { Name = "QuaySide" };
        enumerated.Enumerators.Add(enumerator);

        SealedDataType(enumerated);

        Assert.Equal(values, enumerator.NumericValues);
        Assert.Same(text, enumerator.Values);
    }

    [Theory]
    [InlineData(null, new string[0], false)]
    [InlineData("", new string[0], false)]
    [InlineData(",", new string[0], false)]
    [InlineData("Slack", new[] { "Slack" }, false)]
    [InlineData("Slack, Taut", new[] { "Slack", "Taut" }, false)]
    [InlineData(" A ,,B ", new[] { "A", "B" }, false)]
    [InlineData("HLAother", new[] { "HLAother" }, true)]
    [InlineData("Slack, HLAother", new[] { "Slack", "HLAother" }, true)]
    [InlineData("hlaother", new[] { "hlaother" }, true)]
    [InlineData("HLAotherwise", new[] { "HLAotherwise" }, false)]
    public void VariantAlternativeEnumerators_AreSplitAndHlaOtherNoticed(string? text, string[] names, bool isOther) {
        var alternative = new VariantAlternative { Name = "Tension", Enumerator = text };
        var variant = new VariantRecordDataType { Name = "LineState" };
        variant.Alternatives.Add(alternative);

        SealedDataType(variant);

        Assert.Equal(names, alternative.EnumeratorNames);
        Assert.Equal(isOther, alternative.IsOther);
        Assert.Same(text, alternative.Enumerator);
    }

    [Fact]
    public void TypedListCompanions_CannotBeChangedThroughACast() {
        var enumerator = new EnumeratorValue { Name = "Port", Values = "1, 2" };
        var enumerated = new EnumeratedDataType { Name = "QuaySide" };
        enumerated.Enumerators.Add(enumerator);

        SealedDataType(enumerated);

        var list = Assert.IsAssignableFrom<System.Collections.Generic.IList<long>>(enumerator.NumericValues);
        Assert.True(list.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => list.Add(3));
    }

    // ---- loaded files -------------------------------------------------------------------------

    [Fact]
    public void Load_Hla13Fed_ReadsTheLowerCaseSpellings() {
        var document = FomLoader.Load(TestFiles.Path("Loader", "harbour.fed")).Document;

        Assert.True(document.TryGetObjectClass("Vessel", out var vessel));
        Assert.True(vessel.TryGetAttribute("Name", out var name));
        Assert.True(vessel.TryGetAttribute("Draught", out var draught));
        Assert.True(document.TryGetInteractionClass("BerthRequest", out var berthRequest));
        Assert.Equal(FomTransportationKind.Reliable, name.Attribute.TransportationKind);
        Assert.Equal(FomOrderKind.TimeStamp, name.Attribute.OrderKind);
        Assert.Equal(FomTransportationKind.BestEffort, draught.Attribute.TransportationKind);
        Assert.Equal(FomOrderKind.Receive, draught.Attribute.OrderKind);
        Assert.Equal(FomTransportationKind.Reliable, berthRequest.TransportationKind);
        Assert.Equal(FomOrderKind.TimeStamp, berthRequest.OrderKind);
    }

    [Fact]
    public void Load_Ieee1516Xml_ReadsTheStandardSpellings() {
        var document = FomLoader.Load(TestFiles.Path("Loader", "harbour-base.xml")).Document;

        var attributes = document.AllObjectClasses().SelectMany(c => c.Attributes).ToDictionary(a => a.Name, StringComparer.Ordinal);
        Assert.Equal(FomTransportationKind.Reliable, attributes["CallSign"].TransportationKind);
        Assert.Equal(FomOrderKind.TimeStamp, attributes["CallSign"].OrderKind);
        Assert.Equal(FomTransportationKind.BestEffort, attributes["Draught"].TransportationKind);
        Assert.Equal(FomOrderKind.Receive, attributes["Draught"].OrderKind);
        Assert.Equal(FomCardinalityKind.Unspecified, attributes["CallSign"].Cardinality.Kind);
        Assert.Null(attributes["CallSign"].Cardinality.Text);
    }

    [Fact]
    public void Load_Hla13Omt_ReadsCardinalityAndEnumeratorRepresentations() {
        var document = FomLoader.Load(TestFiles.Path("Omt", "harbour.omt")).Document;

        var attributes = document.AllObjectClasses().SelectMany(c => c.Attributes).ToDictionary(a => a.Name, StringComparer.Ordinal);
        var callsign = attributes["Callsign"].Cardinality;
        Assert.Equal("1", callsign.Text);
        Assert.Equal(FomCardinalityKind.Fixed, callsign.Kind);
        Assert.Equal(1, callsign.Minimum);
        Assert.Equal(1, callsign.Maximum);

        var withOne = attributes.Values.Where(a => a.Cardinality.Text == "1").ToList();
        Assert.NotEmpty(withOne);
        Assert.All(withOne, a => {
            Assert.Equal(FomCardinalityKind.Fixed, a.Cardinality.Kind);
            Assert.Equal(1, a.Cardinality.Minimum);
            Assert.Equal(1, a.Cardinality.Maximum);
        });

        var quaySide = Assert.Single(document.DataTypes.EnumeratedDataTypes, e => e.Name == "QuaySide");
        Assert.Equal(new long[] { 0 }, quaySide.Enumerators[0].NumericValues);
        Assert.Equal(new long[] { 1 }, quaySide.Enumerators[1].NumericValues);
    }

    private static (FomAttribute Attribute, FomInteractionClass InteractionClass) SealedMembersWith(string? transportation, string? order) {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var attribute = new FomAttribute { Name = "Draught", Transportation = transportation, Order = order };
        var objectClass = new FomObjectClass { Name = "HLAobjectRoot" };
        objectClass.Attributes.Add(attribute);
        var interactionClass = new FomInteractionClass { Name = "HLAinteractionRoot", Transportation = transportation, Order = order };
        document.ObjectClasses.Add(objectClass);
        document.InteractionClasses.Add(interactionClass);

        document.Seal();

        return (attribute, interactionClass);
    }

    private static T SealedDataType<T>(T dataType) where T : FomDataType {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        switch (dataType) {
            case BasicDataType basic:
                document.DataTypes.BasicDataRepresentations.Add(basic);
                break;
            case EnumeratedDataType enumerated:
                document.DataTypes.EnumeratedDataTypes.Add(enumerated);
                break;
            case ArrayDataType array:
                document.DataTypes.ArrayDataTypes.Add(array);
                break;
            case VariantRecordDataType variant:
                document.DataTypes.VariantRecordDataTypes.Add(variant);
                break;
            default:
                throw new ArgumentException($"No table for {dataType.GetType().Name} in this helper.", nameof(dataType));
        }

        document.Seal();
        return dataType;
    }
}
