using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.BuildFixtures;
using static Lxn.Hla.Fom.Wire.Tests.PathFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Enumerators numbered above the maximum of a signed representation, as FOMs from before the unsigned
/// types write them: the number is the bit pattern, for decoding, variants, choices and building alike,
/// and what the user sees is the FOM's own number.
/// </summary>
public class SignedEnumeratorTests {
    /// <summary>33660 is the octets 83 7c, which read as -31876; 40000 has no alternative; 70000 needs more than 16 bits.</summary>
    private static readonly WireModel Model = Ieee1516(
        Enumerated("BuoyEnum16", "HLAinteger16BE", "Unlit=0", "Flashing=1", "Drifting=33660", "Sunk=40000", "Adrift=65535", "Lost=70000"),
        Variant("Buoy", "Kind", "BuoyEnum16", "Lit=Flashing:HLAinteger16BE", "Loose=Drifting, Adrift:HLAoctet"),
        Variant("Coded", "Tag", "HLAinteger16BE", "Low=1:HLAinteger16BE", "High=33660:HLAinteger16BE"));

    private static WireType Kind => Model.Type("BuoyEnum16");

    [Fact]
    public void Decode_FindsTheEnumeratorAndShowsTheFomsNumber() {
        var result = Kind.Decode(new byte[] { 0x83, 0x7C });

        Assert.Empty(result.Findings);
        Assert.Equal("Drifting", result.Value.Enumerator!.Name);
        Assert.True(result.Value.TryGetInt64(out var signed));
        Assert.Equal(33660, signed);
        Assert.True(result.Value.TryGetUInt64(out var unsigned));
        Assert.Equal(33660UL, unsigned);
        Assert.Equal(33660, result.Value.Number(""));
        Assert.Equal("33660", result.Value.GetDisplayText());
    }

    [Fact]
    public void Decode_AValueNoEnumeratorHas_IsStillAFinding() {
        var finding = Kind.Decode(new byte[] { 0x83, 0x7D }).Single(WireFindingKind.EnumValueNotInFom);

        Assert.Equal("-31875", finding.Actual);
        Assert.Contains("Drifting=33660", finding.Expected);
    }

    [Theory]
    [InlineData(33660, "Drifting")]
    [InlineData(-31876, "Drifting")]
    [InlineData(-1, "Adrift")]
    [InlineData(70000, "Lost")]
    [InlineData(33661, null)]
    public void TryGetEnumerator_TakesTheFomsNumberAndTheNegativeValueOfTheSameOctets(long value, string? expected) {
        Model.Type<WireEnumType>("BuoyEnum16").TryGetEnumerator(value, out var enumerator);

        Assert.Equal(expected, enumerator?.Name);
    }

    [Fact]
    public void Build_ByNameOrByTheFomsNumber_WritesTheBitPattern() {
        Assert.Equal("837c", Hex(new WireValueBuilder(Kind, null).Enumerator("", "Drifting").Clean()));
        Assert.Equal("837c", Hex(new WireValueBuilder(Kind, null).Set("", 33660L).Clean()));
        Assert.Equal("837c", Hex(new WireValueBuilder(Kind, null).Set("", 33660.0).Clean()));
        Assert.Equal("837c", Hex(new WireValueBuilder(Kind, null).Set("", -31876L).Clean()));
        var builder = new WireValueBuilder(Kind, null);
        Assert.True(builder.TrySet("", 33660UL, out _));
        Assert.Equal("837c", Hex(builder.Clean()));
    }

    [Fact]
    public void Build_ANumberThatIsNoEnumeratorOrDoesNotFit_IsStillWire5001() {
        var builder = new WireValueBuilder(Kind, null);

        Fails(builder.TrySet("", 33661L, out var unknown), unknown, WireFindingKind.ValueOutOfRange);
        Fails(builder.TrySet("", ulong.MaxValue, out var huge), huge, WireFindingKind.ValueOutOfRange);
        Fails(builder.TrySet("", 70000L, out var wide), wide, WireFindingKind.ValueOutOfRange);
        Fails(builder.TrySetEnumerator("", "Lost", out var lost), lost, WireFindingKind.ValueOutOfRange);
    }

    [Theory]
    [InlineData("Drifting", "837c07")]
    [InlineData("Adrift", "ffff07")]
    public void Variant_IsChosenBuiltAndDecodedByTheEnumerator(string enumerator, string hex) {
        var buoy = Model.Type("Buoy");

        var octets = new WireValueBuilder(buoy, "B").Choose("B", enumerator).Set("B." + enumerator, 7).Clean();

        // The payloads' largest boundary is 2, so there is no padding after the discriminant.
        Assert.Equal(hex, Hex(octets));
        var result = buoy.Decode(octets, "B");
        Assert.Empty(result.Findings);
        Assert.Equal("Loose", result.Value.Alternative!.Name);
        Assert.Equal(7, result.Value.Number("B." + enumerator));
        Assert.Equal(2, buoy.Resolve("B", "B." + enumerator, Choose("B=" + enumerator)).Offset);
    }

    [Fact]
    public void Variant_KeepsTheFomsNumbersAndFindsTheAlternativeByEitherValue() {
        var buoy = Model.Type<WireVariantType>("Buoy");

        Assert.Equal(new long[] { 33660, 65535 }, buoy.Alternatives[1].DiscriminantValues);
        Assert.True(buoy.TryGetAlternative(33660, out var byNumber));
        Assert.True(buoy.TryGetAlternative(-31876, out var byReadValue));
        Assert.Same(byNumber, byReadValue);
        Assert.Equal("<e(i16be)|-31876/-1:x8;1:i16be>", buoy.Signature);
    }

    [Fact]
    public void Variant_ADeclaredEnumeratorWithoutAnAlternative_IsReportedByTheFomsNumber() {
        var finding = Model.Type("Buoy").Decode(new byte[] { 0x9C, 0x40, 1 }).Single(WireFindingKind.NoMatchingAlternative);

        Assert.Equal("40000", finding.Actual);
    }

    [Fact]
    public void Variant_ADiscriminantSetToAnotherAlternative_IsReportedByTheFomsNumber() {
        new WireValueBuilder(Model.Type("Buoy"), null).Choose("", "Flashing").Set("Flashing", 5).Enumerator("Kind", "Drifting").Build(out var findings);

        Assert.Equal("33660", Assert.Single(findings).Actual);
    }

    [Fact]
    public void Variant_WithAnIntegerDiscriminant_ReadsItsNumbersTheSameWay() {
        var coded = Model.Type("Coded");

        var octets = new WireValueBuilder(coded, null).Choose("", "33660").Set("33660", 7).Clean();

        Assert.Equal("837c0007", Hex(octets));
        var result = coded.Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal("High", result.Value.Alternative!.Name);
        Assert.Equal("33660", result.Value.Children[1].FieldPath);
    }

    /// <summary>-1 and 65535 are the same 16 bits, so the earlier alternative keeps them.</summary>
    [Fact]
    public void TwoNumbersOfTheSameOctets_AreOneValue() {
        var model = Ieee1516(
            Enumerated("TideEnum16", "HLAinteger16BE", "Ebb=-1", "Flood=65535"),
            Variant("Apart", "Tide", "TideEnum16", "First=Ebb:HLAoctet", "Second=Flood:HLAinteger16BE"),
            Variant("Together", "Tide", "TideEnum16", "Both=Ebb, Flood:HLAoctet"));

        var finding = model.SingleFinding(WireFindingKind.InconsistentDefinition, "Apart");
        Assert.Contains("65535", finding.Message);
        Assert.Equal("<e(i16be)|-1:x8;:i16be>", model.Type("Apart").Signature);
        Assert.Equal("<e(i16be)|-1:x8>", model.Type("Together").Signature);
        Assert.Equal("Ebb", model.Type("TideEnum16").Decode(new byte[] { 0xFF, 0xFF }).Value.Enumerator!.Name);
    }

    [Theory]
    [InlineData("HLAoctet", 200, "c8")]
    [InlineData("HLAinteger32BE", 4294967295, "ffffffff")]
    [InlineData("HLAinteger32LE", 2147483649, "01000080")]
    public void OtherRepresentations_TakeEveryNumberOfTheirWidth(string representation, long number, string hex) {
        var type = Ieee1516(Enumerated("Mark", representation, "Top=" + number)).Type("Mark");

        var octets = new WireValueBuilder(type, null).Enumerator("", "Top").Clean();

        Assert.Equal(hex, Hex(octets));
        var result = type.Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal(number, result.Value.Number(""));
    }
}
