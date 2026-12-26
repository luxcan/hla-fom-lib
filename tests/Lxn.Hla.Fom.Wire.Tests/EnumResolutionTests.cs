using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Enumerations: representations, the HLA 1.3 EnumNN width, enumerator values and lookups.</summary>
public class EnumResolutionTests {
    // ------------------------------------------------------------------ representations

    [Fact]
    public void Enumeration_UnverifiedRuleR4_TakesTheSizeBoundaryAndByteOrderOfItsRepresentation() {
        var model = Ieee1516(Enumerated("QuaySide", "HLAinteger16LE", "Port=0", "Starboard=1"));

        var side = model.Type<WireEnumType>("QuaySide");
        Assert.Equal(2, side.FixedSize);
        Assert.Equal(2, side.MinimumSize);
        Assert.Equal(2, side.Boundary);
        Assert.Same(model.Type("HLAinteger16LE"), side.Representation);
        Assert.Equal(Endianness.Little, side.Representation.Endianness);
        Assert.True(side.HasKnownValues);
        Assert.True(side.IsResolved);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData("HLAoctet")]
    [InlineData("HLAbyte")]
    [InlineData("HLAcount")]
    [InlineData("HLAinteger64BE")]
    public void Enumeration_OverAnIntegerLikeScalar_IsLaidOut(string representation) {
        var model = Ieee1516(Enumerated("Berth", representation, "Free=0"));

        Assert.Equal(WireTypeKind.Enumerated, model.Type("Berth").Kind);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Enumeration_OverABasicOfUnknownInterpretation_IsLaidOut() {
        var model = Ieee1516(Basic("Code16", "16", "Big"), Enumerated("Berth", "Code16", "Free=0"));

        Assert.Null(model.Type<WireEnumType>("Berth").Representation.PrimitiveKind);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Enumeration_OverAScalarWithAssumptions_CarriesThem() {
        var model = Ieee1516(Basic("Code16", "16", null), Enumerated("Berth", "Code16", "Free=0"));

        Assert.Equal(WireAssumptions.ByteOrderAssumed, model.Type("Berth").Assumptions);
    }

    [Theory]
    [InlineData("HLAfloat32BE")]
    [InlineData("HLAboolean")]
    [InlineData("HLAopaqueData")]
    [InlineData("Wide")]
    [InlineData("NA")]
    public void Enumeration_OverAnUnusableRepresentation_IsInvalidRepresentation(string representation) {
        var model = Ieee1516(Basic("Wide", "128", "Big"), Enumerated("Berth", representation, "Free=0"));

        model.SingleFinding(WireFindingKind.InvalidRepresentation, "Berth");
        Assert.Equal(WireFindingKind.InvalidRepresentation, model.Type<WireUnresolvedType>("Berth").Reason);
    }

    [Fact]
    public void Ieee1516Enumeration_WithoutARepresentation_IsInvalidRepresentation() {
        var model = Ieee1516(Enumerated("BerthEnum8", null, "Free=0"));

        model.SingleFinding(WireFindingKind.InvalidRepresentation, "BerthEnum8");
    }

    [Fact]
    public void Enumeration_OverAnUndefinedName_IsUndefinedDataType() {
        var model = Ieee1516(Enumerated("Berth", "Octet8", "Free=0"));

        model.SingleFinding(WireFindingKind.UndefinedDataType, "Octet8");
        Assert.Equal(WireFindingKind.UndefinedDataType, model.Type<WireUnresolvedType>("Berth").Reason);
    }

    // ------------------------------------------------------------- HLA 1.3 EnumNN width

    [Theory]
    [InlineData("SignalEnum8", "unsigned char", 1, Endianness.Unspecified, WireAssumptions.EnumWidthFromName)]
    [InlineData("RPRboolean", "unsigned char", 1, Endianness.Unspecified, WireAssumptions.EnumWidthFromName)]
    [InlineData("SignalEnum16", "unsigned short", 2, Endianness.Big, WireAssumptions.EnumWidthFromName | WireAssumptions.ByteOrderAssumed)]
    [InlineData("SignalEnum32", "unsigned long", 4, Endianness.Big, WireAssumptions.EnumWidthFromName | WireAssumptions.ByteOrderAssumed)]
    [InlineData("signalenum64", "unsigned long long", 8, Endianness.Big, WireAssumptions.EnumWidthFromName | WireAssumptions.ByteOrderAssumed)]
    [InlineData("Signal", "unsigned long", 4, Endianness.Big, WireAssumptions.EnumWidthFromName | WireAssumptions.ByteOrderAssumed)]
    [InlineData("SignalEnum12", "unsigned long", 4, Endianness.Big, WireAssumptions.EnumWidthFromName | WireAssumptions.ByteOrderAssumed)]
    public void Hla13Enumeration_WithoutARepresentation_IsAnUnsignedIntegerOfItsEnumNNWidth(
        string name, string primitive, int octets, Endianness endianness, WireAssumptions assumptions) {
        var model = Hla13(Enumerated(name, null, "Off=0", "On=1"));

        var signal = model.Type<WireEnumType>(name);
        Assert.Equal(primitive, signal.Representation.Name);
        Assert.Same(model.Type(primitive), signal.Representation);
        Assert.Equal(PrimitiveKind.UnsignedInteger, signal.Representation.PrimitiveKind);
        Assert.Equal(octets, signal.FixedSize);
        Assert.Equal(octets, signal.Boundary);
        Assert.Equal(endianness, signal.Representation.Endianness);
        Assert.Equal(assumptions, signal.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void UnknownStandardEnumeration_WithoutARepresentation_UsesTheEnumNNWidth() {
        var model = WireModel.Create(Document(FomStandard.Unknown, Enumerated("SignalEnum16", null, "Off=0")));

        Assert.Equal(2, model.Type("SignalEnum16").FixedSize);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Hla13Enumeration_WithARepresentation_UsesIt() {
        var model = Hla13(Enumerated("SignalEnum32", "octet", "Off=0"));

        var signal = model.Type<WireEnumType>("SignalEnum32");
        Assert.Equal(1, signal.FixedSize);
        Assert.Equal(WireAssumptions.None, signal.Assumptions);
    }

    [Fact]
    public void Hla13Enumeration_WhenTheDocumentRedefinesThePrimitiveName_StillUsesTheHla13Primitive() {
        var model = Hla13(Basic("unsigned short", "32", "Little"), Enumerated("SignalEnum16", null, "Off=0"));

        var signal = model.Type<WireEnumType>("SignalEnum16");
        Assert.Equal(2, signal.FixedSize);
        Assert.Equal(FomDataTypeOrigin.Hla13Primitive, signal.Representation.DataType!.Origin);
    }

    // -------------------------------------------------------- enumerator values (WIRE1008)

    [Theory]
    [InlineData("Free=zero", "Taken=1")]
    [InlineData("Free", "Taken=1")]
    [InlineData("Free=0x00", "Taken=1")]
    public void Enumeration_WithAValueThatIsNotDecimal_HasUnknownValuesAndAWarningButIsLaidOut(string first, string second) {
        var model = Ieee1516(Enumerated("Berth", "HLAoctet", first, second));

        var berth = model.Type<WireEnumType>("Berth");
        Assert.False(berth.HasKnownValues);
        Assert.Equal(1, berth.FixedSize);
        var finding = model.SingleFinding(WireFindingKind.EnumeratorValuesUnknown, "Berth");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Contains("Free", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Taken", finding.Message, StringComparison.Ordinal);
        Assert.False(model.HasErrors);
        Assert.True(berth.TryGetEnumerator(1, out var taken));
        Assert.Equal("Taken", taken!.Name);
    }

    [Fact]
    public void Enumeration_WithoutEnumerators_HasKnownValues() {
        var model = Ieee1516(Enumerated("Berth", "HLAoctet"));

        Assert.True(model.Type<WireEnumType>("Berth").HasKnownValues);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Hla13Omt_AutoSequencedEnumerations_HaveKnownValuesAndNoEnumeratorValuesUnknown() {
        var result = FomLoader.Load(Path("Wire", "signals-autosequence.omt"));
        Assert.False(result.HasErrors);

        var model = WireModel.Create(result.Document);

        var light = model.Type<WireEnumType>("SignalLightEnum8");
        Assert.True(light.HasKnownValues);
        Assert.Equal(1, light.FixedSize);
        Assert.Equal(new[] { "Off", "Red", "Green" }, Enumerators(light, 0, 1, 2));
        Assert.Equal(new[] { "Ebb", "Slack", "Flood" }, Enumerators(model.Type<WireEnumType>("TideStateEnum16"), 1, 2, 3));
        var berth = model.Type<WireEnumType>("BerthState");
        Assert.Equal(new[] { "Free", "Taken" }, Enumerators(berth, 0, 1));
        Assert.Equal(4, berth.FixedSize);
        Assert.Equal(
            new[] { "CurrentEnum8", "MooringEnum32" },
            model.Findings.Where(f => f.Kind == WireFindingKind.EnumeratorValuesUnknown).Select(f => f.TypeName));
    }

    [Fact]
    public void Hla13Omt_EnumeratorWithoutARepresentationOrAutoSequence_IsEnumeratorValuesUnknown() {
        var model = WireModel.Create(FomLoader.Load(Path("Wire", "signals-autosequence.omt")).Document);

        var finding = Assert.Single(model.Findings, f => f.TypeName == "MooringEnum32");
        Assert.Equal(WireFindingKind.EnumeratorValuesUnknown, finding.Kind);
        Assert.False(model.Type<WireEnumType>("MooringEnum32").HasKnownValues);
    }

    [Fact]
    public void Hla13Omt_AutoSequenceWithARepresentationAPositionWouldRepeat_IsEnumeratorValuesUnknownNotACollision() {
        var model = WireModel.Create(FomLoader.Load(Path("Wire", "signals-autosequence.omt")).Document);

        var finding = Assert.Single(model.Findings, f => f.TypeName == "CurrentEnum8");
        Assert.Equal(WireFindingKind.EnumeratorValuesUnknown, finding.Kind);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Contains("Still, Running", finding.Message, StringComparison.Ordinal);
        var current = model.Type<WireEnumType>("CurrentEnum8");
        Assert.False(current.HasKnownValues);
        Assert.Equal(1, current.FixedSize);
        Assert.True(current.TryGetEnumerator(2, out var setting));
        Assert.Equal("Setting", setting!.Name);
        Assert.False(model.HasErrors);
    }

    // ------------------------------------------------------------------ lookups

    [Fact]
    public void TryGetEnumerator_ByValue_FindsEveryValueOfAnEnumeratorAndTheFirstOfARepeatedValue() {
        var model = Ieee1516(Enumerated("Tide", "HLAinteger32BE", "Ebb=-1", "Turning=0, 2", "Flood=2"));
        var tide = model.Type<WireEnumType>("Tide");

        Assert.True(tide.TryGetEnumerator(-1, out var ebb));
        Assert.Equal("Ebb", ebb!.Name);
        Assert.True(tide.TryGetEnumerator(0, out var turning));
        Assert.True(tide.TryGetEnumerator(2, out var repeated));
        Assert.Same(turning, repeated);
        Assert.False(tide.TryGetEnumerator(3, out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void TryGetEnumerator_ByName_IgnoresCaseAndFindsTheFirstOfARepeatedName() {
        var model = Ieee1516(Enumerated("Tide", "HLAoctet", "Ebb=0", "Flood=1", "flood=2"));
        var tide = model.Type<WireEnumType>("Tide");

        Assert.True(tide.TryGetEnumerator("FLOOD", out var flood));
        Assert.Equal(new long[] { 1 }, flood!.NumericValues);
        Assert.False(tide.TryGetEnumerator("Slack", out var missing));
        Assert.Null(missing);
        Assert.False(tide.TryGetEnumerator("", out _));
    }

    [Fact]
    public void TryGetEnumerator_NullName_Throws() {
        var tide = Ieee1516().Type<WireEnumType>("HLAboolean");

        var exception = Assert.Throws<ArgumentNullException>(() => tide.TryGetEnumerator(null!, out _));

        Assert.Equal("name", exception.ParamName);
    }

    /// <summary>The names of the enumerators <paramref name="values"/> select, in order.</summary>
    private static string[] Enumerators(WireEnumType type, params long[] values) =>
        values.Select(value => type.TryGetEnumerator(value, out var enumerator) ? enumerator.Name : "?").ToArray();
}
