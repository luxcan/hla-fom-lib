using System;
#if NET
using System.Collections.Generic;
#endif
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.RprEncodingFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// HLA 1.3 complex types are laid out exactly as listed (docs/wire-design.md, "HLA 1.3 and RPR
/// conventions"): no padding the FOM does not list, between fields, between elements or before a payload.
/// </summary>
public class ExactPackingTests {
    private static readonly WireModel Model = WireModel.Create(PackedDocument());

    /// <summary>
    /// <c>Buoy</c> (an octet and a double, 9 octets), two of them in <c>Mooring</c> before an octet, a
    /// counted <c>BuoyList</c> and <c>BuoyLog</c>, whose list a note counts; <c>Quay</c>, an octet before
    /// <c>Berth</c>, which states the IEEE 1516 encoding; <c>Slip</c>, an octet before <c>Dock</c>, which
    /// lists padding by name; and <c>Doubles</c>, a counted list with its padding listed.
    /// </summary>
    public static FomDocument PackedDocument() {
        var builder = new FomDocumentBuilder(FomStandard.Hla13);
        builder.AddDataType(ComplexType("Buoy", Component("Flag", "octet", "1"), Component("Depth", "double", "1")));
        builder.AddDataType(ComplexType("Mooring", Component("Pair", "Buoy", "2"), Component("Tail", "octet", "1")));
        builder.AddDataType(Counted("BuoyList", "Buoy", 4));
        builder.AddDataType(ComplexType("BuoyLog", Component("Size", "unsigned short", "1"), Noted("Buoys", "Buoy", "0+", "52")));
        builder.AddDataType(RecordEncoded("Berth", "HLAfixedRecord", "Name:HLAASCIIstring", "Code:HLAinteger32BE", "Mark:HLAoctet"));
        builder.AddDataType(ComplexType("Quay", Component("Flag", "octet", "1"), Component("Berth", "Berth", "1")));
        builder.AddDataType(ComplexType(
            "Dock",
            Component("Length", "long", "1"),
            Component("Lamp", "octet", "1"),
            Component("AutoPaddingTo32", "octet", "0+"),
            Component("Width", "long", "1")));
        builder.AddDataType(ComplexType("Slip", Component("Flag", "octet", "1"), Component("Dock", "Dock", "1")));
        builder.AddDataType(Counted("Doubles", "double", 4));
        builder.AddNote(new FomNote("52", "52", "RPRlengthlessArrayLength=Size"));
        return builder.Build();
    }

    // ------------------------------------------------------------- placement

    [Theory]
    [InlineData("Buoy", "{x8,~f64be}")]
    [InlineData("Mooring", "{{x8,~f64be}[~2],x8}")]
    [InlineData("BuoyList", "{x8,~f64be}[~#]")]
    [InlineData("BuoyLog", "{u16be,~{x8,~f64be}[~=0]}")]
    [InlineData("Berth", "{sa,i32be,x8}")]
    [InlineData("Quay", "{x8,~{sa,i32be,x8}}")]
    [InlineData("Slip", "{x8,~{i32be,x8,x8[pad4],i32be}}")]
    [InlineData("Doubles", "f64be[#]")]
    public void Signature_MarksWhatLeavesItsBoundary(string name, string signature) {
        Assert.Empty(Model.Findings);
        Assert.Equal(signature, Model.Type(name).Signature);
    }

    [Fact]
    public void Record_StartsEachFieldWhereTheOneBeforeItEnds() {
        var buoy = Model.Type<WireRecordType>("Buoy");

        Assert.Equal(new int?[] { 0, 1 }, buoy.Fields.Select(field => field.Offset));
        Assert.Equal(9, buoy.FixedSize);
        Assert.Equal(9, buoy.MinimumSize);
        Assert.Equal(8, buoy.Boundary);
        Assert.True((buoy.Assumptions & WireAssumptions.Hla13ExactPacking) != 0);
        AssertBothWays(
            "Buoy",
            new WireValueBuilder(buoy, null).Octets("Flag", 1).Set("Depth", 1.0),
            new OctetWriter().Octet(1).Float64(1));
    }

    [Fact]
    public void FixedArray_StartsEachElementWhereTheOneBeforeItEnds() {
        var mooring = Model.Type("Mooring");

        Assert.Equal(19, mooring.FixedSize);
        Assert.Equal(10, mooring.Resolve(null, "Pair[1].Depth").Offset);
        Assert.Equal(18, mooring.Resolve(null, "Tail").Offset);
        AssertBothWays(
            "Mooring",
            new WireValueBuilder(mooring, null)
                .Octets("Pair[0].Flag", 1).Set("Pair[0].Depth", 1.0).Octets("Pair[1].Flag", 2).Set("Pair[1].Depth", 2.0).Octets("Tail", 3),
            new OctetWriter().Octet(1).Float64(1).Octet(2).Float64(2).Octet(3));
    }

    /// <summary>The padding after a count is listed, so element 0 follows it, and the next element follows element 0.</summary>
    [Fact]
    public void CountedList_KeepsItsListedPaddingAndPacksItsElements() {
        var list = Model.Type<WireArrayType>("BuoyList");

        Assert.Equal(8, list.FirstElementOffset);
        Assert.Equal(9, list.ElementStride);
        Assert.Equal(26, list.GetEncodedSize(2));
        Assert.Equal(26, list.EncodedSize("L", WireChoices.Empty.WithCount("L", 2)));
        Assert.Equal(18, list.Resolve(null, "[1].Depth").Offset);
        AssertBothWays(
            "BuoyList",
            new WireValueBuilder(list, null).Octets("[0].Flag", 1).Set("[0].Depth", 1.0).Octets("[1].Flag", 2).Set("[1].Depth", 2.0),
            new OctetWriter().Int32(2).Zeros(4).Octet(1).Float64(1).Octet(2).Float64(2));
        AssertBothWays("BuoyList", new WireValueBuilder(list, null).Count("", 0), new OctetWriter().Int32(0).Zeros(4));
        AssertBothWays("Doubles", new WireValueBuilder(Model.Type("Doubles"), null).Set("[0]", 1.5), new OctetWriter().Int32(1).Zeros(4).Float64(1.5));
    }

    [Fact]
    public void NotedList_FollowsItsCountWithoutPadding() {
        var log = Model.Type("BuoyLog");

        AssertBothWays("BuoyLog", new WireValueBuilder(log, null).Octets("Buoys[0].Flag", 1).Set("Buoys[0].Depth", 1.0), new OctetWriter().Int16(1).Octet(1).Float64(1));
        AssertBothWays("BuoyLog", new WireValueBuilder(log, null).Count("Buoys", 0), new OctetWriter().Int16(0));
    }

    /// <summary>A type that states the IEEE 1516 encoding keeps its padding, measured from where it starts.</summary>
    [Fact]
    public void StandardRecordAtAnOddOffset_KeepsItsOwnPadding() {
        var quay = Model.Type("Quay");

        // Berth starts at 1: a count and one character, 3 octets of padding, Code at 9 and Mark at 13.
        AssertBothWays(
            "Quay",
            new WireValueBuilder(quay, null).Octets("Flag", 7).Text("Berth.Name", "a").Set("Berth.Code", 5).Octets("Berth.Mark", 1),
            new OctetWriter().Octet(7).Int32(1).Latin1("a").Zeros(3).Int32(5).Octet(1));
        Assert.Equal(14, quay.EncodedSize(null, WireChoices.Empty.WithCount("Berth.Name", 1)));
        Assert.Equal(WireAssumptions.None, Model.Type("Berth").Assumptions & WireAssumptions.Hla13ExactPacking);
    }

    [Fact]
    public void PaddingField_IsMeasuredFromTheRecordThatHoldsIt() {
        var octets = new OctetWriter().Octet(7).Int32(1).Octet(2).Zeros(3).Int32(3);

        AssertBothWays("Slip", new WireValueBuilder(Model.Type("Slip"), null).Octets("Flag", 7).Set("Dock.Length", 1).Octets("Dock.Lamp", 2).Set("Dock.Width", 3), octets);
        Assert.Equal(13, Model.Type("Slip").EncodedSize(null, null));

        var spoilt = octets.ToArray();
        spoilt[7] = 9;
        Model.Type("Slip").Decode(spoilt, "S").Single(WireFindingKind.NonZeroPadding).AssertAt(6, 3, "S.Dock.AutoPaddingTo32");
    }

    /// <summary>The padding between two fields counts towards the minimum; at the end of the value it may be absent.</summary>
    [Fact]
    public void MinimumSize_CountsListedPaddingOnlyBeforeAnotherField() {
        var model = Hla13(
            ComplexType("RTIobjectId", Component("RTIobjectId", "string", "1")),
            ComplexType("Label", Component("Code", "long", "1"), Component("Id", "RTIobjectId", "1"), Component("AutoPaddingTo32", "octet", "0+")),
            ComplexType("Tag", Component("Id", "RTIobjectId", "1"), Component("AutoPaddingTo32", "octet", "0+"), Component("Code", "long", "1")));

        Assert.Equal(5, model.Type("Label").MinimumSize);
        Assert.Equal(8, model.Type("Tag").MinimumSize);
        model.Type("Label").Decode(new OctetWriter().Int32(1).Zeros(1).ToArray()).Single(WireFindingKind.PaddingAbsent);
        Assert.Empty(model.Type("Tag").Decode(new OctetWriter().Zeros(4).Int32(1).ToArray()).Findings);
    }

    // ------------------------------------------------------------- lists without a count

    [Fact]
    public void MemberList_HasElementsOfNineOctets() {
        var list = MemberList("Buoy");

        Assert.Equal("{x8,~f64be}[~*]", list.Signature);
        Assert.Empty(list.Decode(Array.Empty<byte>()).Findings);
        var result = list.Decode(new OctetWriter().Octet(1).Float64(1).Octet(2).Float64(2).ToArray(), "B");
        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
        Assert.Equal(2, result.Value.Number("B[1].Depth"));
        list.Decode(new byte[17], "B").Single(WireFindingKind.PartialElement).AssertAt(9, 8, "B[1]");
    }

    [Fact]
    public void MemberList_OfVariableElements_StartsEachWhereTheOneBeforeItEnds() {
        var octets = new OctetWriter().Int16(1).Octet(1).Float64(1).Int16(0).Int16(1).Octet(2).Float64(2).ToArray();

        var result = MemberList("BuoyLog").Decode(octets, "B");

        Assert.Empty(result.Findings);
        Assert.Equal(new[] { 0, 11, 13 }, result.Value.Children.Select(child => child.Offset));
        Assert.Equal(2, result.Value.Number("B[2].Buoys[0].Depth"));
    }

    // ------------------------------------------------------------- lengths that do not fit

    [Theory]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void CountThatDoesNotFit_StopsBeforeAnyElement(int count) {
        var octets = new OctetWriter().Int32(count).Zeros(4).Octet(1).Float64(1).Zeros(8).ToArray();

        Model.Type("BuoyList").Decode(octets, "L").Single(WireFindingKind.CountExceedsRemaining).AssertAt(0, 4, "L");
    }

    [Fact]
    public void NotedCountThatDoesNotFit_StopsBeforeAnyElement() {
        var octets = new OctetWriter().UInt16(ushort.MaxValue).Zeros(9).ToArray();

        Assert.Equal(2, Model.Type("BuoyLog").Decode(octets).Single(WireFindingKind.CountExceedsRemaining).Offset);
    }

    [Fact]
    public void CutOffField_IsTooShort() {
        Model.Type("Buoy").Decode(new byte[8], "B").Single(WireFindingKind.TooShort).AssertAt(1, 8, "B.Depth");
    }

    // ------------------------------------------------------------- signature marks

    [Fact]
    public void Signature_HasNoMarkWhereEveryValueKeepsTheBoundary() {
        var model = Hla13(
            Counted("Doubles", "double", 4),
            ComplexType("RTIobjectId", Component("RTIobjectId", "string", "1")),
            ComplexType("AfterList", Component("Values", "Doubles", "1"), Component("A", "octet", "1"), Component("Gap", "octet", "3"), Component("B", "long", "1")),
            ComplexType("AfterText", Component("Id", "RTIobjectId", "1"), Component("AutoPaddingTo32", "octet", "0+"), Component("B", "long", "1")),
            ComplexType("Unpadded", Component("Id", "RTIobjectId", "1"), Component("Gap", "octet", "3"), Component("B", "long", "1")),
            ComplexType("Unknown", Component("A", "long", "1"), Component("Text", "string", "1")),
            ComplexType("AfterUnknown", Component("Rows", "Unknown", "2"), Component("B", "long", "1")),
            ComplexType("Six", Component("A", "long", "1"), Component("B", "short", "1")),
            ComplexType("AtMostOne", Component("Rows", "Six", "[0..1]")),
            ComplexType("Many", Component("Rows", "Six", "0+")));

        Assert.Equal("{f64be[#],x8,x8[3],i32be}", model.Type("AfterList").Signature);
        Assert.Equal("{sz,x8[pad4],i32be}", model.Type("AfterText").Signature);
        Assert.Equal("{sz,x8[3],~i32be}", model.Type("Unpadded").Signature);
        Assert.Equal("{{i32be,?}[2],i32be}", model.Type("AfterUnknown").Signature);
        Assert.Equal("{{i32be,i16be}[*]}", model.Type("AtMostOne").Signature);
        Assert.Equal("{{i32be,i16be}[~*]}", model.Type("Many").Signature);
    }

    [Fact]
    public void DocumentOfUnknownStandard_KeepsAlignment() {
        var model = WireModel.Create(Document(FomStandard.Unknown, ComplexType("Buoy", Component("Flag", "octet", "1"), Component("Depth", "double", "1"))));

        Assert.Equal("{x8,f64be}", model.Type("Buoy").Signature);
        Assert.Equal(16, model.Type("Buoy").FixedSize);
        Assert.Equal(WireAssumptions.None, model.Type("Buoy").Assumptions & WireAssumptions.Hla13ExactPacking);
    }

    // ------------------------------------------------------------- antenna patterns

    /// <summary>RPR FOM 1.0 note 8: a pattern that has no field is its discriminant alone, and the list goes on.</summary>
    [Fact]
    public void AntennaPattern_WithoutAField_IsEmptyAndTheListGoesOn() {
        var list = AntennaPatterns("OmniDirectional=0", "Beam=1", "SphericalHarmonic=2");
        var octets = new OctetWriter().Int32(0)
            .Int32(1).Float32(1).Float32(2).Float32(3).Float32(4).Float32(5).Octet(1).Octet(0).Int16(0).Float32(6).Float32(7).Float32(8)
            .Int32(0)
            .ToArray();

        var result = list.Decode(octets, "P");

        Assert.Empty(result.Findings);
        Assert.Equal(new[] { 0, 4, 44 }, result.Value.Children.Select(child => child.Offset));
        Assert.Equal(new[] { "OmniDirectional", "BeamAntenna", "OmniDirectional" }, result.Value.Children.Select(child => child.Alternative!.Name));
        Assert.Equal(8, result.Value.Number("P[1].BeamPhaseAngle"));

        var choices = WireChoices.Empty.WithCount("P", 3).WithAlternative("P[0]", "OmniDirectional").WithAlternative("P[1]", "Beam").WithAlternative("P[2]", "OmniDirectional");
        Assert.Equal(48, list.EncodedSize("P", choices));
        Assert.Equal(new byte[4], new WireValueBuilder(list.ElementType, null).Choose("", "OmniDirectional").Clean());
    }

    [Fact]
    public void AntennaPattern_OfAnAddedEnumerator_IsNotGuessed() {
        var list = AntennaPatterns("Other=0", "Beam=1", "SphericalHarmonic=2", "Sector=3");

        list.Decode(new OctetWriter().Int32(0).Int32(3).Int32(0).ToArray(), "P").Single(WireFindingKind.NoMatchingAlternative).AssertAt(4, 4, "P[1].AntennaPatternType");
    }

    [Fact]
    public void AntennaPattern_WhoseValueAFieldClaims_KeepsTheField() {
        var element = Assert.IsType<WireVariantType>(AntennaPatterns("OmniDirectional=1", "Beam=1", "SphericalHarmonic=2").ElementType);

        Assert.Equal(new[] { "BeamAntenna", "SphericalHarmonicAntenna" }, element.Alternatives.Select(alternative => alternative.Name));
    }

    // ------------------------------------------------------------- hostile octets and allocation

    [Fact]
    public void RandomOctets_NeverThrow() {
        var random = new Random(20261226);
        foreach (var name in new[] { "Mooring", "BuoyList", "BuoyLog", "Quay", "Slip" }) {
            for (var trial = 0; trial < 200; trial++) {
                var octets = new byte[random.Next(0, 40)];
                random.NextBytes(octets);
                if (octets.Length > 3 && trial % 2 == 0) {
                    octets[0] = octets[1] = octets[2] = 0;
                    octets[3] %= 4;
                }

                Model.Type(name).Decode(octets);
            }
        }
    }

#if NET
    [Fact]
    public void Validate_AllocatesNothingOnWellFormedInput() {
        var type = Model.Type("BuoyList");
        var octets = new OctetWriter().Int32(2).Zeros(4).Octet(1).Float64(1).Octet(2).Float64(2).ToArray();
        var findings = new List<WireFinding>();
        for (var warmUp = 0; warmUp < 3; warmUp++) {
            Assert.True(WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings));
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Empty(findings);
    }
#endif

    /// <summary>The builder writes exactly <paramref name="expected"/>, and it decodes whole without a finding.</summary>
    private static void AssertBothWays(string typeName, WireValueBuilder builder, OctetWriter expected) {
        Model.Type(typeName).AssertBothWays(builder, expected);
    }

    /// <summary>The member type of a <c>0+</c> attribute of <paramref name="typeName"/>, among the packed types.</summary>
    private static WireArrayType MemberList(string typeName) {
        var builder = new FomDocumentBuilder(FomStandard.Hla13);
        builder.AddDataType(ComplexType("Buoy", Component("Flag", "octet", "1"), Component("Depth", "double", "1")));
        builder.AddDataType(ComplexType("BuoyLog", Component("Size", "unsigned short", "1"), Noted("Buoys", "Buoy", "0+", "52")));
        builder.AddNote(new FomNote("52", "52", "RPRlengthlessArrayLength=Size"));
        var attribute = Attribute("List", typeName, "0+");
        builder.AddObjectClass(new FomObjectClass("Ship", attributes: new[] { attribute }));
        return Assert.IsType<WireArrayType>(WireModel.Create(builder.Build()).MemberType(attribute));
    }

    /// <summary>A <c>0+</c> attribute of the RPR FOM 1.0 antenna pattern, with the given pattern types.</summary>
    private static WireArrayType AntennaPatterns(params string[] patternTypes) {
        var attribute = Attribute("AntennaPatternData", "AntennaPatternStruct", "0+");
        var document = ShipDocument(FomStandard.Hla13, new[] { attribute }, AntennaTypes(patternTypes));
        return Assert.IsType<WireArrayType>(WireModel.Create(document).MemberType(attribute));
    }

    /// <summary>The RPR FOM 1.0 antenna pattern and the types it uses, with the given pattern types.</summary>
    internal static FomDataType[] AntennaTypes(params string[] patternTypes) => new FomDataType[] {
        Enumerated("AntennaPatternTypeEnum32", null, patternTypes),
        Enumerated("ReferenceSystemEnum8", null, "WorldCoordinates=1", "EntityCoordinates=2"),
        ComplexType("OrientationStruct", Component("Psi", "float", "1"), Component("Theta", "float", "1"), Component("Phi", "float", "1")),
        ComplexType(
            "BeamAntennaStruct",
            Component("BeamOrientation", "OrientationStruct", "1"),
            Component("BeamAzimuthBeamwidth", "float", "1"),
            Component("BeamElevationBeamwidth", "float", "1"),
            Component("ReferenceSystem", "ReferenceSystemEnum8", "1"),
            Component("Padding1", "octet", "1"),
            Component("Padding2", "short", "1"),
            Component("Ez", "float", "1"),
            Component("Ex", "float", "1"),
            Component("BeamPhaseAngle", "float", "1")),
        ComplexType(
            "SphericalHarmonicAntennaStruct",
            Component("Order", "char", "1"),
            Component("Coefficients", "float", "1+"),
            Component("ReferenceSystem", "ReferenceSystemEnum8", "1")),
        ComplexType(
            "AntennaPatternStruct",
            Component("AntennaPatternType", "AntennaPatternTypeEnum32", "1"),
            Component("BeamAntenna", "BeamAntennaStruct", "0-1 (AntennaPatternType = Beam)"),
            Component("SphericalHarmonicAntenna", "SphericalHarmonicAntennaStruct", "0-1 (AntennaPatternType = SphericalHarmonic)")),
    };
}
