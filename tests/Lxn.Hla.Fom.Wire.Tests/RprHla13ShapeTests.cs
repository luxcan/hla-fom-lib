using System.Collections.Generic;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.RprEncodingFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// HLA 1.3 complex types that stand for a RPR string, padding, array or variant record: each is laid
/// out as its IEEE 1516 form is, and any shape that is not exactly one of them is not.
/// </summary>
public class RprHla13ShapeTests {
    private static readonly WireModel Model = WireModel.Create(Hla13Document());

    private static readonly WireModel Ieee1516Model = WireModel.Create(Ieee1516Document());

    [Theory]
    [InlineData("RTIobjectId", "sz")]
    [InlineData("RTIobjectIdArray", "sz[#]")]
    [InlineData("Blob", "{x8[#],x8[pad4]}")]
    [InlineData("BlobList", "{x8[#],x8[pad4]}[#]")]
    [InlineData("Badges", "i32be[*]")]
    [InlineData("Doubles", "f64be[#]")]
    [InlineData("Motion", "<e(u8)|1:f32be;2:{f64be,f32be}>")]
    [InlineData("Link", "{sz,x8[pad2],i16be,x8[pad8],<e(u8)|1:f32be;2:{f64be,f32be}>}")]
    [InlineData("Crew", "{u16be,x8*2,i32be[=0]}")]
    [InlineData("Shape", "<e(u32be)+u32be|1:{f64be*2};2:i16be[#]>")]
    public void ComplexType_IsLaidOutAsTheTypeItStandsFor(string name, string signature) {
        Assert.Empty(Model.Findings);
        Assert.Equal(signature, Model.Type(name).Signature);
        Assert.Equal(name, Model.Type(name).DataType!.Name);
    }

    [Theory]
    [InlineData("RTIobjectIdArray")]
    [InlineData("BlobList")]
    [InlineData("CrewList")]
    [InlineData("Link")]
    [InlineData("ShapeList")]
    public void BothForms_ReadTheSameOctetsAlike(string name) {
        for (var seed = 0; seed < 20; seed++) {
            var builder = new WireValueBuilder(Ieee1516Model.Type(name), null);
            new ValueFiller(builder, seed).Fill(Ieee1516Model.Type(name), "");

            var octets = builder.Clean();

            var result = Model.Type(name).Decode(octets);
            Assert.Empty(result.Findings);
            Assert.Equal(octets.Length, result.ConsumedLength);
        }
    }

    [Fact]
    public void PaddingNames_GiveTheirBoundary() {
        var model = Hla13(
            ComplexType("OctetPadding64Array", Component("OctetPadding64Array", "octet", "0+")),
            ComplexType(
                "Mixed",
                Component("D", "double", "1"),
                Component("A", "octet", "1"),
                Component("AutoPaddingTo16", "octet", "0+"),
                Component("B", "short", "1"),
                Component("AutoPaddingTo32", "octet", "0+"),
                Component("P", "OctetPadding64Array", "1")));

        Assert.Equal("{f64be,x8,x8[pad2],i16be,x8[pad4],x8[pad8]}", model.Type("Mixed").Signature);
        Assert.Empty(model.Findings);
    }

    /// <summary>A field or type of a padding name that is not a run of octets is no padding.</summary>
    [Fact]
    public void PaddingNames_OverOtherTypes_AreNotPadding() {
        var model = Hla13(
            ComplexType("OctetPadding32Array", Component("OctetPadding32Array", "short", "0+")),
            ComplexType("Tail", Component("A", "double", "1"), Component("AutoPaddingTo32", "short", "0+")));

        Assert.Equal("i16be[*]", model.Type("OctetPadding32Array").Signature);
        Assert.Equal("{f64be,i16be[*]}", model.Type("Tail").Signature);
    }

    /// <summary>A padding field is a synthesised array, one level above its octets, as any other is.</summary>
    [Theory]
    [InlineData("0+")]
    [InlineData("3")]
    public void PaddingField_CountsTowardsTheNestingLimit(string cardinality) {
        var types = new List<FomDataType> {
            ComplexType("N0", Component("V", "long", "1"), Component("AutoPaddingTo32", "octet", cardinality), Component("W", "long", "1")),
        };
        for (var level = 1; level <= 30; level++) {
            types.Add(ComplexType("N" + level, Component("Inner", "N" + (level - 1), "1")));
        }

        var model = Hla13(types.ToArray());

        Assert.True(model.Type("N29").IsResolved);
        Assert.False(model.Type("N30").IsResolved);
    }

    // ------------------------------------------------------------- object IDs

    [Theory]
    [InlineData("RTIobjectId", true)]
    [InlineData("RPRUserDefinedTag", true)]
    [InlineData("Callsign", false)]
    [InlineData("RTIObjectIdStruct", false)]
    public void OnlyTheKnownStringTypes_AreNullTerminated(string name, bool isLaidOut) {
        var model = Hla13(ComplexType(name, Component("ID", "string", "1")));

        Assert.Equal(isLaidOut, model.Type(name).IsResolved);
        Assert.Equal(isLaidOut, model.Findings.Count == 0);
    }

    [Fact]
    public void ObjectIdName_OverMoreThanOneString_IsNotAnObjectId() {
        var model = Hla13(
            ComplexType("RTIobjectId", Component("A", "string", "1"), Component("B", "string", "1")),
            ComplexType("RPRUserDefinedTag", Component("A", "string", "2")));

        Assert.All(new[] { "RTIobjectId", "RPRUserDefinedTag" }, name => Assert.False(model.Type(name).IsResolved));
    }

    [Theory]
    [InlineData("1+ (Length)", true)]
    [InlineData("1+", false)]
    public void Rpr1ObjectId_NeedsTheRpr1ListOfThem(string cardinality, bool isLaidOut) {
        var model = Hla13(
            ComplexType("RTIObjectIdStruct", Component("ID", "string", "1")),
            ComplexType("RTIObjectIdArrayStruct", Component("Length", "unsigned short", "1"), Component("ID", "RTIObjectIdStruct", cardinality)));

        Assert.Equal(isLaidOut, model.Type("RTIObjectIdStruct").IsResolved);
        Assert.Equal(isLaidOut, model.Type("RTIObjectIdArrayStruct").IsResolved);
        if (isLaidOut) {
            var finding = model.Type("RTIObjectIdStruct").Decode(new byte[] { 0x41 }).Single(WireFindingKind.StringNotTerminated);
            Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        }
    }

    // ------------------------------------------------------------- variants spelt out

    [Fact]
    public void Variant_DecodesByItsConditionAndSharesThe1516Paths() {
        var octets = new OctetWriter().Octet(2).Zeros(7).Float64(1.5).Float32(0.25f).ToArray();

        var result = Model.Type("Motion").Decode(octets, "M");

        Assert.Empty(result.Findings);
        Assert.Equal("TrackPart", result.Value.Alternative!.Name);
        Assert.Equal(1.5, result.Value.Number("M.X"));
        Assert.Equal(WireAssumptions.RprEncoding, Model.Type("Motion").Assumptions & WireAssumptions.RprEncoding);
        Assert.Equal(8, Model.Type<WireVariantType>("Motion").Alternatives[0].PayloadOffset);
    }

    [Fact]
    public void Variant_AnEnumeratorWithNoField_IsAcceptedOnlyAtTheEnd() {
        Model.Type("Motion").Decode(new byte[8]).Single(WireFindingKind.NoAlternativeDefined);
        Model.Type("Motion").Decode(new byte[12]).Single(WireFindingKind.NoAlternativeDefined);
        Model.Type("Motion").Decode(new OctetWriter().Zeros(11).Octet(1).ToArray()).Single(WireFindingKind.NoMatchingAlternative);
    }

    /// <summary>The HLA 1.3 form lists its padding, so the payload starts where the FOM says.</summary>
    [Theory]
    [InlineData("3", 4)]
    [InlineData(null, 1)]
    public void Variant_WhosePaddingIsNotWhatAVariantHas_StartsItsPayloadAsListed(string? padding, int payloadOffset) {
        var model = Hla13(OddlyPadded(padding));
        var motion = model.Type<WireVariantType>("Motion");

        Assert.Empty(model.Findings);
        Assert.Equal($"<e(u8)@{payloadOffset}|1:f32be;2:{{f64be}}>", motion.Signature);
        Assert.All(motion.Alternatives, alternative => Assert.Equal(payloadOffset, alternative.PayloadOffset));
        var octets = new OctetWriter().Octet(2).Zeros(payloadOffset - 1).Float64(1.5).ToArray();
        Assert.Equal(octets, new WireValueBuilder(motion, null).Choose("", "Track").Set("X", 1.5).Clean());
        var result = motion.Decode(octets, "M");
        Assert.Empty(result.Findings);
        Assert.Equal(1.5, result.Value.Number("M.X"));
        Assert.Equal(octets.Length, motion.EncodedSize("M", WireChoices.Empty.WithAlternative("M", "Track")));
    }

    [Theory]
    [InlineData("3")]
    [InlineData(null)]
    public void Variant_WhosePaddingIsNotWhatAVariantHas_IsUnresolvedInADocumentOfUnknownStandard(string? padding) {
        var model = WireModel.Create(Document(FomStandard.Unknown, OddlyPadded(padding)));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Motion");
    }

    private static FomDataType[] OddlyPadded(string? padding) => new FomDataType[] {
        Enumerated("ModeEnum8", null, "Still=0", "Drift=1", "Track=2"),
        ComplexType("TrackData", Component("X", "double", "1")),
        Motion("Motion", padding),
    };

    [Theory]
    [InlineData("0-1 (Mode = Sideways)", "0-1 (Mode = Track)")]
    [InlineData("0-1 (Mode = Track)", "0-1 (Mode = Track)")]
    [InlineData("0-1 (Kind = Drift)", "0-1 (Mode = Track)")]
    [InlineData("0-1", "0-1 (Mode = Track)")]
    [InlineData("0-1 (Mode = Drift, Track)", "0-1 (Mode = Track)")]
    [InlineData("0-1 (Mode = HLAother)", "0-1 (Mode = Track)")]
    public void Variant_WithAConditionThatDoesNotSelect_IsUnresolved(string first, string second) {
        var model = Hla13(
            Enumerated("ModeEnum32", null, "Still=0", "Drift=1", "Track=2", "HLAother=3"),
            ComplexType("Motion", Component("Mode", "ModeEnum32", "1"), Component("A", "float", first), Component("B", "float", second)));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Motion");
    }

    [Fact]
    public void Variant_WithAnotherFieldAfterTheDiscriminant_IsUnresolved() {
        var model = Hla13(
            Enumerated("ModeEnum32", null, "Drift=1"),
            ComplexType("Motion", Component("Mode", "ModeEnum32", "1"), Component("Size", "unsigned long", "1"), Component("A", "float", "0-1 (Mode = Drift)")));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Motion");
    }

    [Fact]
    public void Variant_WithADiscriminantThatCannotSelect_IsUnresolved() {
        var model = Hla13(
            Enumerated("VagueEnum32", null, "Drift=1", "Track=two"),
            ComplexType("Vague", Component("Mode", "VagueEnum32", "1"), Component("A", "float", "0-1 (Mode = Drift)")),
            Enumerated("ModeEnum32", null, "Drift=1"),
            ComplexType("Twice", Component("Mode", "ModeEnum32", "2"), Component("A", "float", "0-1 (Mode = Drift)")));

        Assert.All(new[] { "Vague", "Twice" }, name => Assert.IsType<WireUnresolvedType>(model.Type(name)));
    }

    [Fact]
    public void Variant_WhoseConditionalFieldNamesNoDatatype_IsUnresolved() {
        var model = Hla13(
            Enumerated("ModeEnum32", null, "Drift=1"),
            ComplexType("Motion", Component("Mode", "ModeEnum32", "1"), Component("A", "NA", "0-1 (Mode = Drift)")));

        Assert.Equal("A", model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Motion").FieldPath);
    }

    [Fact]
    public void ACycleThroughANearShape_IsReportedOnce() {
        var model = Hla13(Counted("Loop", "Loop", 4));

        model.SingleFinding(WireFindingKind.RecursiveType, "Loop");
    }

    [Theory]
    [InlineData("long", "1")]
    [InlineData("unsigned long", "2")]
    public void Variant_WhosePayloadSizeFieldIsNotOneUnsignedLong_IsUnresolved(string dataType, string cardinality) {
        var model = Hla13(
            Enumerated("ModeEnum32", null, "Drift=1"),
            ComplexType(
                "Motion",
                Component("Mode", "ModeEnum32", "1"),
                Component("AlternativeLengthInBytes", dataType, cardinality),
                Component("A", "float", "0-1 (Mode = Drift)")));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Motion");
    }

    // ------------------------------------------------------------- lists

    [Fact]
    public void List_OfAtLeastOne_IsAWarningWhenEmpty() {
        var model = Hla13(Counted("Counts", "octet", 0, "1+"), ComplexType("Bare", Component("Bare", "octet", "1+")));

        Assert.Equal("x8[#]", model.Type("Counts").Signature);
        Assert.Equal(WireAssumptions.RprEncoding, model.Type("Counts").Assumptions);
        Assert.Equal("x8[*]", model.Type("Bare").Signature);
        model.Type("Counts").Decode(new byte[4]).Single(WireFindingKind.CountOutsideCardinality);
        model.Type("Bare").Decode(System.Array.Empty<byte>()).Single(WireFindingKind.CountOutsideCardinality);
    }

    [Fact]
    public void CountedList_ChecksItsCount() {
        Assert.Empty(Model.Type("Doubles").Decode(new OctetWriter().Int32(1).Zeros(4).Float64(2).ToArray()).Findings);
        Model.Type("Doubles").Decode(new OctetWriter().Int32(2).Zeros(4).Float64(2).ToArray()).Single(WireFindingKind.CountExceedsRemaining);
        Model.Type("Doubles").Decode(new OctetWriter().Int32(0).ToArray()).Single(WireFindingKind.PaddingAbsent);
    }

    /// <summary>A record that is not exactly a list with its own count keeps the ordinary layout.</summary>
    public static IEnumerable<object[]> NearlyLists() => new[] {
        new object[] { Counted("Values", "double", 0) },
        new object[] { Counted("Values", "double", 2) },
        new object[] { ComplexType("Values", Component("Total", "unsigned long", "1"), Component("Values", "octet", "0+")) },
        new object[] { ComplexType("Values", Component("NumberOfOctet", "unsigned short", "1"), Component("Values", "octet", "0+")) },
        new object[] { ComplexType("Values", Component("NumberOfOctet", "unsigned long", "1"), Component("Data", "octet", "0+")) },
        new object[] { ComplexType("Values", Component("Data", "octet", "0+")) },
        new object[] { ComplexType("Values", Component("NumberOfdouble", "unsigned long", "1"), Component("Spare", "octet", "4"), Component("Values", "double", "0+")) },
    };

    [Theory]
    [MemberData(nameof(NearlyLists))]
    public void NearlyAList_StaysAnOrdinaryRecord(FixedRecordDataType record) {
        Assert.Equal(WireTypeKind.Record, Hla13(record).Type("Values").Kind);
    }

    [Fact]
    public void AnIeee1516Record_IsNeverReadAsAnHla13Shape() {
        var model = Ieee1516(Record("Values", "NumberOfOctet:HLAinteger32BE", "Values:HLAoctet"), Record("OctetPadding32Array", "OctetPadding32Array:HLAoctet"));

        Assert.All(new[] { "Values", "OctetPadding32Array" }, name => Assert.Equal(WireTypeKind.Record, model.Type(name).Kind));
    }

    [Fact]
    public void ADocumentsOwnStringType_IsNotThePrimitive() {
        var model = Hla13(
            Basic("string", "32", "Big"),
            ComplexType("RTIobjectId", Component("RTIobjectId", "string", "1")));

        Assert.Equal(WireTypeKind.Record, model.Type("RTIobjectId").Kind);
        Assert.DoesNotContain(model.Findings, finding => finding.Severity == DiagnosticSeverity.Error);
    }
}
