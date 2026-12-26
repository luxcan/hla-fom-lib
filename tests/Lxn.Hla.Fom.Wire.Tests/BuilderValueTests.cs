using System;
using System.Collections.ObjectModel;
using System.Linq;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.BuildFixtures;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireValueBuilder setters: values range-checked and never truncated (WIRE5001 to WIRE5005), path
/// errors (WIRE4xxx), and the argument checks that throw.
/// </summary>
public class BuilderValueTests {
    private static readonly WireModel Model = Ieee1516(DecodeFixtures.Types()
        .Concat(new Lxn.Hla.Fom.Model.FomDataType[] {
            Basic("RPRunsignedInteger64BE", "64", "Big"),
            Basic("TideWord32", "32", "Little"),
            Enumerated("TideMark", "TideWord32", "Low=1", "High=4294967295"),
            Basic("Half", "16", "Big"),
            Enumerated("Signed8", "HLAinteger16BE", "Low=-129", "High=1"),
        }).ToArray());

    private static WireValueBuilder For(string typeName) => new(Model.Type(typeName), null);

    [Fact]
    public void ChoicesGivenUpFront_AreCopied_SoTheBuildersOwnChoicesNeverChangeThem() {
        var given = WireChoices.Empty.WithAlternative("", "Off");
        var builder = new WireValueBuilder(Model.Type("Setting"), null, given).Choose("", "Level").Set("Level", 5);

        Assert.Equal(new OctetWriter().Octet(1).Zeros(7).Int16(5).ToArray(), builder.Clean());
        Assert.True(given.TryGetAlternative("", out var name));
        Assert.Equal("Off", name);
        Assert.Equal(new byte[8], new WireValueBuilder(Model.Type("Setting"), null, given).Clean());
    }

    [Fact]
    public void ManyChoices_AreEachKeptAsSet() {
        const int count = 5_000;
        var model = Ieee1516(Variant("Setting", "Mode", "Mode", "Off=Off:", "Level=Level:HLAinteger16BE"),
            Enumerated("Mode", "HLAoctet", "Off=0", "Level=1"),
            ArrayType("Settings", "Setting", "Dynamic", "HLAvariableArray"));
        var builder = new WireValueBuilder(model.Type("Settings"), null).Count("", count);
        for (var index = 0; index < count; index++) {
            var path = "[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
            builder.Choose(path, index % 2 == 0 ? "Level" : "Off");
        }

        var octets = builder.Build(out var findings);

        // The count, then Level elements of 4 octets (payload unset: one WIRE5006 each) and Off elements of 2.
        Assert.Equal(count / 2, findings.Count);
        Assert.Equal(4 + (count / 2 * 4) + (count / 2 * 2), octets.Length);
        Assert.Empty(model.Type("Settings").Decode(octets).Findings);
    }

    [Theory]
    [InlineData("HLAoctet", 255L, "ff")]
    [InlineData("HLAoctet", 0L, "00")]
    [InlineData("HLAinteger16BE", -32768L, "8000")]
    [InlineData("HLAinteger16BE", 32767L, "7fff")]
    [InlineData("HLAinteger64BE", long.MinValue, "8000000000000000")]
    [InlineData("TideMark", 4294967295L, "ffffffff")]
    [InlineData("TideMark", 1L, "01000000")]
    [InlineData("Mode", 9L, "09")]
    public void TrySetLong_ValuesThatFit_AreWrittenExactly(string typeName, long value, string hex) {
        Assert.Equal(hex, Hex(For(typeName).Set("", value).Clean()));
    }

    [Theory]
    [InlineData("HLAoctet", 256L)]
    [InlineData("HLAoctet", -1L)]
    [InlineData("HLAinteger16BE", 32768L)]
    [InlineData("HLAinteger16BE", -32769L)]
    [InlineData("TideMark", 4294967296L)]
    [InlineData("RPRunsignedInteger64BE", -1L)]
    [InlineData("Mode", 256L)]
    public void TrySetLong_ValuesThatDoNotFit_AreWire5001NotTruncated(string typeName, long value) {
        var builder = For(typeName);

        var error = Fails(builder.TrySet("", value, out var finding), finding, WireFindingKind.ValueOutOfRange);

        Assert.Equal(typeName, error.TypeName);
        Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Actual);
        Assert.False(string.IsNullOrEmpty(error.Expected));
        builder.Build(out var findings);
        Assert.Equal(new[] { "" }, findings.UnsetPaths());
    }

    [Fact]
    public void TrySetULong_TheFullUnsignedRange_FitsA64BitUnsignedLocation() {
        Assert.Equal("ffffffffffffffff", Hex(Succeeds(For("RPRunsignedInteger64BE"), ulong.MaxValue)));
    }

    [Fact]
    public void TrySetULong_AboveTheSignedMaximum_IsWire5001ForASignedLocation() {
        var builder = For("HLAinteger64BE");

        Fails(builder.TrySet("", (ulong)long.MaxValue + 1, out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Fact]
    public void TrySetBool_WritesOneOrZero_HlaBooleanIncluded() {
        Assert.Equal("00000001", Hex(For("HLAboolean").Set("", true).Clean()));
        Assert.Equal("00", Hex(For("HLAoctet").Set("", false).Clean()));
    }

    [Theory]
    [InlineData("HLAfloat32BE", 3.4028234663852886E+38)]
    [InlineData("HLAfloat32BE", double.PositiveInfinity)]
    [InlineData("HLAfloat32BE", double.NaN)]
    [InlineData("HLAfloat64BE", double.MaxValue)]
    public void TrySetDouble_FloatValues_AreAccepted(string typeName, double value) {
        var octets = For(typeName).Set("", value).Clean();

        Assert.True(Model.Type(typeName).Decode(octets).Value.TryGetDouble(out var read));
        Assert.Equal(value, read);
    }

    [Fact]
    public void TrySetDouble_UnverifiedRuleR2_Float32IsRoundedToTheNearestFloat() {
        Assert.Equal("3dcccccd", Hex(For("HLAfloat32BE").Set("", 0.1).Clean()));
    }

    [Theory]
    [InlineData(1e39)]
    [InlineData(-1e39)]
    public void TrySetDouble_OutsideTheBinary32Range_IsWire5001(double value) {
        var builder = For("HLAfloat32BE");

        Fails(builder.TrySet("", value, out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Theory]
    [InlineData("HLAinteger32BE", 2.0, "00000002")]
    [InlineData("HLAinteger64BE", -9.2233720368547758E+18, "8000000000000000")]
    [InlineData("RPRunsignedInteger64BE", 1.8446744073709550E+19, "fffffffffffff800")]
    public void TrySetDouble_IntegralValues_GoIntoIntegerLocations(string typeName, double value, string hex) {
        Assert.Equal(hex, Hex(For(typeName).Set("", value).Clean()));
    }

    [Theory]
    [InlineData("HLAinteger32BE", 1.5)]
    [InlineData("HLAinteger32BE", double.NaN)]
    [InlineData("HLAinteger32BE", double.NegativeInfinity)]
    [InlineData("HLAinteger32BE", 3e9)]
    [InlineData("HLAinteger64BE", 1e19)]
    [InlineData("RPRunsignedInteger64BE", 1e20)]
    [InlineData("HLAoctet", -1.0)]
    public void TrySetDouble_NonIntegralOrTooLargeForAnIntegerLocation_IsWire5001(string typeName, double value) {
        var builder = For(typeName);

        Fails(builder.TrySet("", value, out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Fact]
    public void WrongValueKinds_AreWire5002() {
        Fails(For("Pair").TrySet("", 1L, out var number), number, WireFindingKind.WrongValueKind);
        Fails(For("HLAfloat64BE").TrySetText("", "1.5", out var text), text, WireFindingKind.WrongValueKind);
        Fails(For("HLAfloat64BE").TrySet("", 1L, out var integer), integer, WireFindingKind.WrongValueKind);
        Fails(For("HLAfloat64BE").TrySet("", true, out var flag), flag, WireFindingKind.WrongValueKind);
        Fails(For("HLAinteger32BE").TrySetEnumerator("", "Off", out var enumerator), enumerator, WireFindingKind.WrongValueKind);
        Fails(For("Half").TrySet("", 1.0, out var unknown), unknown, WireFindingKind.WrongValueKind);
        Fails(For("HullText").TrySet("[0]", 65L, out var character), character, WireFindingKind.WrongValueKind);
        Fails(For("Pair").TrySetCount("", 1, out var count), count, WireFindingKind.WrongValueKind);
        Fails(For("Pair").TryChooseAlternative("", "Off", out var choice), choice, WireFindingKind.WrongValueKind);
    }

    [Fact]
    public void TrySetEnumerator_WritesTheEnumeratorsValueIgnoringCase() {
        Assert.Equal("02", Hex(For("Mode").Enumerator("", "rate").Clean()));
        Assert.Equal("00000001", Hex(For("HLAboolean").Enumerator("", "HLAtrue").Clean()));
    }

    [Fact]
    public void TrySetEnumerator_UnknownName_IsWire5003WithTheEnumerators() {
        var error = Fails(For("Mode").TrySetEnumerator("", "Fast", out var finding), finding, WireFindingKind.UnknownEnumerator);

        Assert.Equal("Off, Level, Rate, Spare", error.Expected);
        Assert.Equal("Fast", error.Actual);
    }

    [Fact]
    public void TrySetEnumerator_ValueThatDoesNotFitTheRepresentation_IsWire5001() {
        var model = Ieee1516(Enumerated("Wide", "HLAoctet", "Small=1", "Huge=300"));
        var builder = new WireValueBuilder(model.Type("Wide"), null);

        Fails(builder.TrySetEnumerator("", "Huge", out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Fact]
    public void TrySetEnumerator_ANegativeValueOfASignedRepresentation_IsWritten() {
        Assert.Equal("ff7f", Hex(For("Signed8").Enumerator("", "Low").Clean()));
    }

    [Fact]
    public void TryChooseAlternative_UnknownEnumerator_IsWire5003() {
        Fails(For("Setting").TryChooseAlternative("", "Fast", out var error), error, WireFindingKind.UnknownEnumerator);
    }

    [Fact]
    public void TryChooseAlternative_EnumeratorNoAlternativeClaims_IsWire4007WithTheChoices() {
        var signal = PathFixtures.PathModel().Type("Signal");

        var error = Fails(new WireValueBuilder(signal, null).TryChooseAlternative("", "Bell", out var finding), finding, WireFindingKind.UnknownAlternative);

        Assert.DoesNotContain("Bell", error.Choices);
        Assert.Contains("Lamp", error.Choices);
    }

    [Fact]
    public void TrySetText_UnverifiedRuleR10_CharacterAboveLatin1_IsWire5004() {
        var error = Fails(For("HLAASCIIstring").TrySetText("", "a\u0100", out var finding), finding, WireFindingKind.TextNotEncodable);

        Assert.Equal("U+0100", error.Actual);
    }

    [Fact]
    public void TrySetText_UnverifiedRuleR11_LoneSurrogate_IsWire5004() {
        // Not theory data: xUnit passes strings through UTF-8, which replaces a lone surrogate.
        foreach (var text in new[] { "\uD800", "a\uDC00b", "\uD800a", "\uDE00\uD83D" }) {
            Fails(For("HLAunicodeString").TrySetText("", text, out var error), error, WireFindingKind.TextNotEncodable);
        }
    }

    [Fact]
    public void TrySetText_TooLongForAFixedArray_IsWire5001() {
        Fails(For("HullText").TrySetText("", "ABCDEFGHIJKL", out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Fact]
    public void TrySetText_CharacterAboveLatin1InAnOctetCharacterArray_IsWire5004() {
        Fails(For("HullText").TrySetText("", "\u20AC", out var error), error, WireFindingKind.TextNotEncodable);
    }

    [Fact]
    public void TrySetBytes_WrongLengthForAFixedSizeLocation_IsWire5005() {
        var error = Fails(For("HLAinteger32BE").TrySetBytes("", new byte[3], out var finding), finding, WireFindingKind.WrongByteCount);

        Assert.Equal("4 octets", error.Expected);
        Assert.Equal("3 octets", error.Actual);
    }

    [Fact]
    public void TrySetCount_OtherThanAFixedArraysCount_IsWire5001() {
        Fails(For("Pairs").TrySetCount("", 3, out var error), error, WireFindingKind.ValueOutOfRange);
        For("Pairs").Count("", 2);
    }

    [Fact]
    public void TrySetCount_BelowAnElementAlreadySet_IsWire5001() {
        var builder = For("Samples").Set("[2]", 1.0);

        Fails(builder.TrySetCount("", 2, out var error), error, WireFindingKind.ValueOutOfRange);
    }

    [Fact]
    public void IndexBeyondTheCountSet_IsWire4005() {
        var builder = For("Samples").Count("", 2);

        Fails(builder.TrySet("[2]", 1.0, out var error), error, WireFindingKind.IndexOutOfRange);
    }

    [Fact]
    public void IndexBeyondTheCardinality_IsWire4005() {
        Fails(For("FewSamples").TrySet("[3]", 1.0, out var error), error, WireFindingKind.IndexOutOfRange);
    }

    [Fact]
    public void PathErrors_AreTheResolversFindings() {
        Fails(For("Pair").TrySet("Nope", 1L, out var unknown), unknown, WireFindingKind.UnknownField);
        Fails(For("Pair").TrySet("Number..", 1L, out var syntax), syntax, WireFindingKind.PathSyntax);
        Fails(new WireValueBuilder(Model.Type("Pair"), "P").TrySet("Q.Number", 1L, out var root), root, WireFindingKind.RootNameMismatch);
        Fails(For("Pair").TrySet("Number[0]", 1L, out var indexed), indexed, WireFindingKind.NotIndexable);
        Fails(For("Pairs").TrySet("[2].Number", 1L, out var range), range, WireFindingKind.IndexOutOfRange);
        Fails(For("Broken").TrySet("C", 1L, out var unresolved), unresolved, WireFindingKind.UnresolvedPath);
    }

    [Fact]
    public void PayloadFieldWithoutAChoice_IsWire4006WithTheChoices() {
        var error = Fails(
            new WireValueBuilder(Model.Type("SpatialVariantStruct"), "Spatial").TrySet("Spatial.WorldLocation.X", X, out var finding),
            finding,
            WireFindingKind.VariantChoiceRequired);

        Assert.Equal("Spatial", error.FieldPath);
        Assert.Contains("DRM_FPW", error.Choices);
    }

    [Fact]
    public void PayloadFieldOfAnotherAlternative_IsWire4003() {
        var builder = For("Setting").Choose("", "Level");

        Fails(builder.TrySet("Rate", 1.0, out var error), error, WireFindingKind.UnknownField);
    }

    [Fact]
    public void ValueLongerThanAnArrayCanBe_IsWire5001AndNoOctets() {
        var builder = For("Samples").Count("", int.MaxValue);

        var octets = builder.Build(out var findings);

        Assert.Empty(octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal("", finding.FieldPath);
    }

    [Fact]
    public void ChosenEnumeratorWhoseValueDoesNotFitTheDiscriminant_IsWire5001AndZeros() {
        var model = Ieee1516(
            Enumerated("Wide", "HLAoctet", "Small=1", "Huge=300"),
            Variant("Picked", "Kind", "Wide", "A=Small:", "B=Huge:HLAoctet"));
        var builder = new WireValueBuilder(model.Type("Picked"), null).Choose("", "Huge").Set("Huge", 4);

        var octets = builder.Build(out var findings);

        Assert.Equal(new byte[] { 0, 4 }, octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal("Kind", finding.FieldPath);
        Assert.Equal(0, finding.Offset);
        Assert.Equal(1, finding.Length);
        Assert.Equal("300", finding.Actual);
    }

    [Fact]
    public void FailedSet_LeavesWhatWasSetBefore() {
        var builder = For("Pair").Set("Number", 7);

        Assert.False(builder.TrySet("Number", 1L << 40, out _));

        Assert.Equal("00000007", Hex(builder.Build(out _)).Substring(0, 8));
    }

    [Fact]
    public void ArgumentChecks_Throw() {
        var builder = For("Samples");

        Assert.Throws<ArgumentNullException>(() => new WireValueBuilder(null!, null));
        Assert.Throws<ArgumentNullException>(() => new WireValueBuilder(null!, null, WireChoices.Empty));
        Assert.Throws<ArgumentNullException>(() => builder.TrySet(null!, 1L, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySet(null!, 1UL, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySet(null!, 1.0, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySet(null!, true, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetEnumerator("", null!, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetEnumerator(null!, "A", out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetText("", null!, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetText(null!, "", out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetBytes("", null!, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetBytes(null!, Array.Empty<byte>(), out _));
        Assert.Throws<ArgumentNullException>(() => builder.TrySetCount(null!, 1, out _));
        Assert.Throws<ArgumentNullException>(() => builder.TryChooseAlternative(null!, "A", out _));
        Assert.Throws<ArgumentNullException>(() => builder.TryChooseAlternative("", null!, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.TrySetCount("", -1, out _));
        Assert.Throws<ArgumentException>(() => builder.ToBytes(new ReadOnlyCollection<WireFinding>(Array.Empty<WireFinding>())));
    }

    private static byte[] Succeeds(WireValueBuilder builder, ulong value) {
        Assert.True(builder.TrySet("", value, out var error), error?.ToString());
        return builder.Clean();
    }
}
