using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>HLA 1.3 complex components with a cardinality: synthesised array fields, the tail rule and nesting.</summary>
public class ComponentCardinalityTests {
    private static readonly WireModel MembersModel = WireModel.Create(FomLoader.Load(Path("Wire", "members.omt")).Document);

    [Fact]
    public void ComplexType_FixedZeroOrMoreAndSingleComponents_UnverifiedRuleR6_AreLaidOutInOrder() {
        var gauges = MembersModel.Type<WireRecordType>("GaugeSet");

        Assert.Equal(new[] { "Tension", "Bollard", "Samples" }, gauges.Fields.Select(f => f.Name));
        Assert.Equal(new[] { "float[3]", "short", "unsigned short[]" }, gauges.Fields.Select(f => f.Type.Name));
        Assert.Equal(new int?[] { 0, 12, 14 }, gauges.Fields.Select(f => f.Offset));
        Assert.Null(gauges.FixedSize);
        Assert.Equal(14, gauges.MinimumSize);
        Assert.Equal(4, gauges.Boundary);
        Assert.Equal("{f32be[3],i16be,u16be[*]}", gauges.Signature);
        Assert.Equal(
            WireAssumptions.ByteOrderAssumed | WireAssumptions.LengthFromBuffer | WireAssumptions.Hla13Cardinality | WireAssumptions.Hla13ExactPacking,
            gauges.Assumptions);
        Assert.True(gauges.IsResolved);
    }

    [Fact]
    public void Component_FixedCount_IsAFixedArrayOfItsDatatype() {
        var tension = Assert.IsType<WireArrayType>(MembersModel.Type<WireRecordType>("GaugeSet").Fields[0].Type);

        Assert.Same(MembersModel.Type("float"), tension.ElementType);
        Assert.Equal(WireArrayLayout.Fixed, tension.Layout);
        Assert.Equal(3, tension.FixedCount);
        Assert.Equal(12, tension.FixedSize);
        Assert.Null(tension.DataType);
        Assert.Equal(WireAssumptions.Hla13Cardinality | WireAssumptions.ByteOrderAssumed, tension.Assumptions);
    }

    [Fact]
    public void Component_OneOrMore_AsTheOnlyComponent_TakesTheWholeValue() {
        var plates = MembersModel.Type<WireRecordType>("HullPlates");

        var plate = Assert.IsType<WireArrayType>(Assert.Single(plates.Fields).Type);
        Assert.Equal("octet[]", plate.Name);
        Assert.Equal(WireArrayLayout.LengthFromBuffer, plate.Layout);
        Assert.Equal(1, plate.Cardinality.Minimum);
        Assert.Equal(0, plates.MinimumSize);
        Assert.Equal("{x8[*]}", plates.Signature);
    }

    [Fact]
    public void Component_LengthFromBufferNotLast_MakesTheComplexTypeUnresolved() {
        var log = MembersModel.Type<WireUnresolvedType>("TideLog");

        Assert.Equal(WireFindingKind.UnsupportedConstruct, log.Reason);
        var finding = Assert.Single(MembersModel.Findings, f => f.TypeName == "TideLog");
        Assert.Equal("Readings", finding.FieldPath);
    }

    [Theory]
    [InlineData("Dynamic")]
    [InlineData("1+")]
    [InlineData("[0..8]")]
    public void Component_OpenOrRangeCount_IsALengthFromBufferArray(string cardinality) {
        var model = Hla13(ComplexType("Track", Component("Points", "short", cardinality)));

        var points = Assert.IsType<WireArrayType>(model.Type<WireRecordType>("Track").Fields[0].Type);
        Assert.Equal("short[]", points.Name);
        Assert.Equal(WireArrayLayout.LengthFromBuffer, points.Layout);
        Assert.Equal(cardinality, points.Cardinality.Text);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData("1")]
    [InlineData(null)]
    public void Component_ExactlyOneOrNoCardinality_IsItsDatatype(string? cardinality) {
        var model = Hla13(ComplexType("Fix", Component("Depth", "double", cardinality)));

        Assert.Same(model.Type("double"), model.Type<WireRecordType>("Fix").Fields[0].Type);
    }

    [Fact]
    public void Component_MultiDimensionalCardinality_MakesTheComplexTypeUnresolved() {
        var model = Hla13(ComplexType("Chart", Component("Soundings", "short", "4,4")));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Chart").Reason);
        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Chart");
        Assert.Equal("Soundings", finding.FieldPath);
        Assert.Contains("'4,4'", finding.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Component_FixedCountOverATypeThatTakesTheRemainder_MakesTheComplexTypeUnresolved() {
        var model = Hla13(
            ComplexType("Rest", Component("Tail", "octet", "0+")),
            ComplexType("Pair", Component("Halves", "Rest", "2")));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Pair").Reason);
        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Pair");
        Assert.Equal("Halves", finding.FieldPath);
        Assert.Contains("takes every remaining octet; Wire does not support that", finding.Message, System.StringComparison.Ordinal);
        Assert.True(model.Type("Rest").IsResolved);
    }

    [Theory]
    [InlineData("double", "300000000", "octets")]
    [InlineData("octet", "1048577", "items")]
    public void Component_OfTooLargeACount_SaysWireDoesNotSupportIt(string dataType, string cardinality, string limit) {
        var model = Hla13(ComplexType("Chart", Component("Soundings", dataType, cardinality)));

        var message = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Chart").Message;
        Assert.Contains(limit, message, System.StringComparison.Ordinal);
        Assert.Contains("Wire does not support that", message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Component_OfAnUnresolvedType_KeepsTheComplexTypeLaidOut() {
        var model = Hla13(ComplexType("Label", Component("Text", "string", "2"), Component("Size", "short", "1")));

        var label = model.Type<WireRecordType>("Label");
        Assert.Equal("string[2]", label.Fields[0].Type.Name);
        Assert.False(label.IsResolved);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "string");
    }

    [Fact]
    public void Ieee1516Document_IgnoresAFieldCardinality() {
        var model = Ieee1516(ComplexType("Fix", Component("Depth", "HLAfloat64BE", "3")));

        Assert.Same(model.Type("HLAfloat64BE"), model.Type<WireRecordType>("Fix").Fields[0].Type);
    }

    [Fact]
    public void Component_ArrayAddsANestingLevel() {
        // Level k (1-based) is a simple type over level k + 1; level 30 is the basic type, so Level1 nests 30 deep.
        // A complex type with a component array over Level1 nests 32 deep; over a type one level deeper, 33.
        var dataTypes = new FomDataType[33];
        dataTypes[0] = Basic("Level30", "16", "Big");
        for (var level = 1; level <= 29; level++) {
            dataTypes[level] = Simple("Level" + level, "Level" + (level + 1));
        }

        dataTypes[30] = Simple("Level0", "Level1");
        dataTypes[31] = ComplexType("Fits", Component("Values", "Level1", "2"));
        dataTypes[32] = ComplexType("TooDeep", Component("Values", "Level0", "2"));

        var model = Hla13(dataTypes);

        Assert.True(model.Type("Fits").IsResolved);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("TooDeep").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "TooDeep");
    }
}
