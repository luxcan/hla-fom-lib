using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Basic and simple types a document defines: sizes, byte order, interpretation and their findings.</summary>
public class ScalarResolutionTests {
    // ------------------------------------------------------------------ sizes (WIRE1004)

    [Theory]
    [InlineData("8", 1)]
    [InlineData("16", 2)]
    [InlineData("64", 8)]
    [InlineData("128", 16)]
    public void BasicType_WholePowerOfTwoOctets_IsLaidOutWithoutAssumptions(string size, int octets) {
        var model = Ieee1516(Basic("Gauge", size, "Big"));

        var gauge = model.Type<WireScalarType>("Gauge");
        Assert.Equal(octets, gauge.FixedSize);
        Assert.Equal(octets, gauge.Boundary);
        Assert.Equal(WireAssumptions.None, gauge.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData("24", 3, 4)]
    [InlineData("48", 6, 8)]
    [InlineData("40", 5, 8)]
    public void BasicType_UnverifiedRuleR2a_SizeNotAPowerOfTwo_HasItsBoundaryRoundedUp(string size, int octets, int boundary) {
        var model = Ieee1516(Basic("Odd", size, "Little"));

        var odd = model.Type<WireScalarType>("Odd");
        Assert.Equal(octets, odd.FixedSize);
        Assert.Equal(boundary, odd.Boundary);
        Assert.Equal(WireAssumptions.UnverifiedLayoutRule, odd.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("12")]
    [InlineData("thirty-two")]
    [InlineData("-8")]
    public void BasicType_SizeMissingZeroOrNotWholeOctets_IsUnresolvedWithUnsupportedConstruct(string? size) {
        var model = Ieee1516(Basic("Gauge", size, "Big"));

        var gauge = model.Type<WireUnresolvedType>("Gauge");
        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Gauge");
        Assert.Equal(WireFindingKind.UnsupportedConstruct, gauge.Reason);
        Assert.Equal(finding.Message, gauge.Message);
        Assert.Null(gauge.FixedSize);
        Assert.Equal(0, gauge.MinimumSize);
        Assert.Equal(1, gauge.Boundary);
        Assert.False(gauge.IsResolved);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.True(model.HasErrors);
    }

    // ------------------------------------------------------------- byte order (WIRE1009)

    [Theory]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void Ieee1516BasicType_WiderThanAnOctetWithoutEndian_IsAssumedBigEndianWithByteOrderNotStated(FomStandard standard) {
        var model = WireModel.Create(Document(standard, Basic("Gauge", "32", null)));

        var gauge = model.Type<WireScalarType>("Gauge");
        Assert.Equal(Endianness.Big, gauge.Endianness);
        Assert.Equal(WireAssumptions.ByteOrderAssumed, gauge.Assumptions);
        var finding = model.SingleFinding(WireFindingKind.ByteOrderNotStated, "Gauge");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.False(model.HasErrors);
    }

    [Theory]
    [InlineData("Big", Endianness.Big)]
    [InlineData("little", Endianness.Little)]
    public void Ieee1516BasicType_WithEndian_KeepsItWithoutFindings(string endian, Endianness expected) {
        var model = Ieee1516(Basic("Gauge", "32", endian));

        var gauge = model.Type<WireScalarType>("Gauge");
        Assert.Equal(expected, gauge.Endianness);
        Assert.Equal(WireAssumptions.None, gauge.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void BasicType_OneOctetWithoutEndian_HasNoByteOrderAndNoFinding() {
        var model = Ieee1516(Basic("Flag", "8", null));

        var flag = model.Type<WireScalarType>("Flag");
        Assert.Equal(Endianness.Unspecified, flag.Endianness);
        Assert.Equal(WireAssumptions.None, flag.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData(FomStandard.Hla13)]
    [InlineData(FomStandard.Unknown)]
    public void Hla13OrUnknownStandardBasicType_WiderThanAnOctetWithoutEndian_IsAssumedBigEndianWithoutAFinding(FomStandard standard) {
        var model = WireModel.Create(Document(standard, Basic("Gauge", "16", null)));

        var gauge = model.Type<WireScalarType>("Gauge");
        Assert.Equal(Endianness.Big, gauge.Endianness);
        Assert.Equal(WireAssumptions.ByteOrderAssumed, gauge.Assumptions);
        Assert.Empty(model.Findings);
    }

    // ------------------------------------------------------------------ interpretation

    [Fact]
    public void DocumentBasicType_RedeclaringTheMim_KeepsTheStandardMeaningAndItsOwnLayout() {
        var redeclared = Basic("hlainteger32be", "32", "Little");
        var model = Ieee1516(redeclared);

        var type = model.Type<WireScalarType>("HLAinteger32BE");
        Assert.Same(redeclared, type.DataType);
        Assert.Equal("hlainteger32be", type.Name);
        Assert.Equal(PrimitiveKind.SignedInteger, type.PrimitiveKind);
        Assert.Equal(Endianness.Little, type.Endianness);
        Assert.Equal(WireAssumptions.None, type.Assumptions);
    }

    [Fact]
    public void MimTypes_ReferringToARedeclaredName_FollowTheDocumentsDefinition() {
        var model = Ieee1516(Basic("HLAinteger32BE", "32", "Little"));

        Assert.Equal(Endianness.Little, model.Type<WireScalarType>("HLAcount").Endianness);
        Assert.Equal(Endianness.Little, model.Type<WireEnumType>("HLAboolean").Representation.Endianness);
    }

    [Fact]
    public void DocumentEnumeration_RedeclaringHlaBoolean_HidesTheMimOne() {
        var boolean = Enumerated("HLAboolean", "HLAoctet", "HLAfalse=0", "HLAtrue=1");
        var model = Ieee1516(boolean);

        var type = model.Type<WireEnumType>("hlaBoolean");
        Assert.Same(boolean, type.DataType);
        Assert.Equal(1, type.FixedSize);
        Assert.Single(model.Types, t => NameIs(t, "HLAboolean"));
    }

    [Theory]
    [InlineData("RPRunsignedInteger8BE", "8", 1)]
    [InlineData("RPRunsignedInteger16BE", "16", 2)]
    [InlineData("RPRunsignedInteger32BE", "32", 4)]
    [InlineData("rprUnsignedInteger64be", "64", 8)]
    public void RprUnsignedBasicType_IsUnsignedByName(string name, string size, int octets) {
        var model = Ieee1516(Basic(name, size, "Big"));

        var type = model.Type<WireScalarType>(name);
        Assert.Equal(PrimitiveKind.UnsignedInteger, type.PrimitiveKind);
        Assert.Equal(octets, type.FixedSize);
        Assert.Equal(WireAssumptions.InterpretationFromName, type.Assumptions);
    }

    [Fact]
    public void SimpleType_OverAnRprUnsignedBasic_TakesItsInterpretationAndAssumption() {
        var model = Ieee1516(Basic("RPRunsignedInteger16BE", "16", "Big"), Simple("BerthIndex", "RPRunsignedInteger16BE"));

        var index = model.Type<WireScalarType>("BerthIndex");
        Assert.Equal(PrimitiveKind.UnsignedInteger, index.PrimitiveKind);
        Assert.Equal(WireAssumptions.InterpretationFromName, index.Assumptions);
    }

    [Fact]
    public void BasicType_NamedLikeAnHla13Primitive_TakesThePrimitivesMeaningWithoutAnAssumption() {
        var model = Ieee1516(Basic("unsigned short", "16", "Big"));

        var type = model.Type<WireScalarType>("unsigned short");
        Assert.Equal(PrimitiveKind.UnsignedInteger, type.PrimitiveKind);
        Assert.Equal(WireAssumptions.None, type.Assumptions);
    }

    [Fact]
    public void BasicType_WithAnUnknownName_HasNoInterpretationWhateverItsInterpretationText() {
        var gauge = new BasicDataType("TideGauge32", "32", "Integer in the range [0, 2^32-1]", "Big", null);
        var model = Ieee1516(gauge);

        var type = model.Type<WireScalarType>("TideGauge32");
        Assert.Null(type.PrimitiveKind);
        Assert.Equal(4, type.FixedSize);
        Assert.Equal(WireAssumptions.None, type.Assumptions);
    }

    [Fact]
    public void SimpleType_NamedLikeACharacter_IsACharacterWhateverItsRepresentation() {
        var model = Ieee1516(Basic("Octet8", "8", "Big"), Simple("HLAASCIIchar", "Octet8"));

        var character = model.Type<WireScalarType>("HLAASCIIchar");
        Assert.Equal(PrimitiveKind.Character, character.PrimitiveKind);
        Assert.Equal(WireAssumptions.InterpretationFromName, character.Assumptions);
    }

    // ------------------------------------------------------------------ simple types

    [Fact]
    public void SimpleType_UnverifiedRuleR4_ChainOfSimpleTypesEndsInTheBasicLayout() {
        var model = Ieee1516(Basic("Raw16", "16", "Little"), Simple("Metres", "Raw16"), Simple("QuayMetres", "metres"));

        var quay = model.Type<WireScalarType>("QuayMetres");
        Assert.Equal("QuayMetres", quay.Name);
        Assert.Equal(2, quay.FixedSize);
        Assert.Equal(2, quay.Boundary);
        Assert.Equal(Endianness.Little, quay.Endianness);
        Assert.Null(quay.PrimitiveKind);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void SimpleType_OverAMimBasic_TakesItsInterpretation() {
        var model = Ieee1516(Simple("Knots", "HLAfloat32BE"));

        var knots = model.Type<WireScalarType>("Knots");
        Assert.Equal(PrimitiveKind.FloatingPoint, knots.PrimitiveKind);
        Assert.Equal(4, knots.FixedSize);
    }

    [Fact]
    public void SimpleType_OverAnUnresolvedBasic_IsUnresolvedForTheSameReasonWithoutAFindingOfItsOwn() {
        var model = Ieee1516(Basic("Raw12", "12", "Big"), Simple("Gauge", "Raw12"));

        var gauge = model.Type<WireUnresolvedType>("Gauge");
        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Raw12");
        Assert.Equal(WireFindingKind.UnsupportedConstruct, gauge.Reason);
        Assert.Equal(finding.Message, gauge.Message);
        Assert.Equal("Gauge", gauge.Name);
    }

    // -------------------------------------------------------- representations (WIRE1005)

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("NA")]
    public void SimpleType_WithoutARepresentation_IsInvalidRepresentation(string? representation) {
        var model = Ieee1516(Simple("Gauge", representation));

        Assert.Equal(WireFindingKind.InvalidRepresentation, model.Type<WireUnresolvedType>("Gauge").Reason);
        model.SingleFinding(WireFindingKind.InvalidRepresentation, "Gauge");
    }

    [Fact]
    public void SimpleType_OverAnEnumeration_IsInvalidRepresentation() {
        var model = Ieee1516(Simple("Flag", "HLAboolean"));

        model.SingleFinding(WireFindingKind.InvalidRepresentation, "Flag");
        Assert.Equal(WireFindingKind.InvalidRepresentation, model.Type<WireUnresolvedType>("Flag").Reason);
    }

    [Fact]
    public void SimpleType_OverAnArray_IsInvalidRepresentation() {
        var model = Ieee1516(Simple("Name", "HLAASCIIstring"));

        model.SingleFinding(WireFindingKind.InvalidRepresentation, "Name");
    }

    // ------------------------------------------------------------- undefined (WIRE1001)

    [Fact]
    public void SimpleType_OverAnUndefinedName_IsUnresolvedWithOneUndefinedDataTypeFindingPerName() {
        var model = Ieee1516(Simple("Depth", "Fathoms"), Simple("Draught", "fathoms"), Simple("Height", "Cubits"));

        Assert.Collection(
            model.Findings,
            finding => {
                Assert.Equal(WireFindingKind.UndefinedDataType, finding.Kind);
                Assert.Equal("Fathoms", finding.TypeName);
                Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
            },
            finding => Assert.Equal("Cubits", finding.TypeName));
        Assert.Equal(WireFindingKind.UndefinedDataType, model.Type<WireUnresolvedType>("Depth").Reason);
        Assert.Equal(WireFindingKind.UndefinedDataType, model.Type<WireUnresolvedType>("Draught").Reason);
        Assert.False(model.TryGetType("Fathoms", out _));
    }

    [Fact]
    public void SimpleType_OverADefinedName_HasNoFinding() {
        var model = Ieee1516(Basic("Fathoms", "32", "Big"), Simple("Depth", "Fathoms"));

        Assert.True(model.Type("Depth").IsResolved);
        Assert.Empty(model.Findings);
    }

    // ------------------------------------------------------------- recursion (WIRE1003)

    [Fact]
    public void SimpleType_ReferringToItself_IsRecursive() {
        var model = Ieee1516(Simple("Loop", "loop"));

        var finding = model.SingleFinding(WireFindingKind.RecursiveType, "Loop");
        Assert.Equal(WireFindingKind.RecursiveType, model.Type<WireUnresolvedType>("Loop").Reason);
        Assert.Contains("Loop -> Loop", finding.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void SimpleTypes_InACycle_AreAllUnresolvedWithOneFindingAndTypesOutsideTakeTheirReason() {
        var model = Ieee1516(Simple("Before", "Ebb"), Simple("Ebb", "Flood"), Simple("Flood", "Ebb"));

        var finding = model.SingleFinding(WireFindingKind.RecursiveType, "Ebb");
        Assert.Contains("Ebb -> Flood -> Ebb", finding.Message, System.StringComparison.Ordinal);
        Assert.All(new[] { "Before", "Ebb", "Flood" }, name => Assert.Equal(WireFindingKind.RecursiveType, model.Type<WireUnresolvedType>(name).Reason));
    }

    // ------------------------------------------------------------- nesting (WIRE1004)

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SimpleTypeChain_ThirtyTwoLevelsDeep_IsLaidOutButOneLevelMoreIsNot(bool declaredBottomUp) {
        // Level k (1-based) is a simple type over level k + 1; level 33 is the basic type.
        var dataTypes = new FomDataType[33];
        dataTypes[0] = Basic("Level33", "16", "Big");
        for (var level = 1; level <= 32; level++) {
            dataTypes[declaredBottomUp ? 33 - level : level] = Simple("Level" + level, "Level" + (level + 1));
        }

        var model = Ieee1516(dataTypes);

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Level1");
        Assert.Contains("32", finding.Message, System.StringComparison.Ordinal);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Level1").Reason);
        for (var level = 2; level <= 33; level++) {
            Assert.Equal(2, model.Type<WireScalarType>("Level" + level).FixedSize);
        }
    }

    [Fact]
    public void SimpleTypeChain_ThousandsOfLevelsDeep_IsReportedWithoutOverflowingTheStack() {
        var dataTypes = new FomDataType[5001];
        dataTypes[0] = Basic("Level5001", "8", null);
        for (var level = 1; level <= 5000; level++) {
            dataTypes[level] = Simple("Level" + level, "Level" + (level + 1));
        }

        var model = Ieee1516(dataTypes);

        Assert.Equal(5000 - 31, model.Findings.Count);
        Assert.All(model.Findings, finding => Assert.Equal(WireFindingKind.UnsupportedConstruct, finding.Kind));
        Assert.True(model.Type("Level4970").IsResolved);
        Assert.False(model.Type("Level4969").IsResolved);
    }

    private static bool NameIs(WireType type, string name) => string.Equals(type.Name, name, System.StringComparison.OrdinalIgnoreCase);
}
