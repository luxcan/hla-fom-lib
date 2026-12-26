using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireValue: numbers, text, display text, children, counts, alternatives and TryFind over decoded values.</summary>
public class DecoderValueTests {
    private static readonly WireModel Model = DecodeModel();

    private static readonly FomDocument Ship = Hla13Ship();

    private static readonly WireModel ShipModel = WireModel.Create(Ship);

    // ------------------------------------------------------------- numbers

    [Fact]
    public void LittleEndianFields_UnverifiedRuleR2_AreReadInTheirOwnByteOrder() {
        var octets = new OctetWriter().Int32Le(-2).Zeros(4).Float64Le(6.25).ToArray();

        var root = Model.Type("Little").Decode(octets).Value;

        Assert.True(root.Find("A").TryGetInt64(out var a));
        Assert.Equal(-2, a);
        Assert.Equal(6.25, root.Number("B"));
        Assert.Equal(8, root.Find("B").Offset);
        Assert.Equal("-2", root.Find("A").GetDisplayText());
    }

    [Theory]
    [InlineData("HLAinteger16BE", new byte[] { 0xFF, 0xFE }, -2L)]
    [InlineData("HLAinteger64BE", new byte[] { 0x80, 0, 0, 0, 0, 0, 0, 0 }, long.MinValue)]
    [InlineData("HLAoctet", new byte[] { 0xFF }, 255L)]
    [InlineData("RPRunsignedInteger16BE", new byte[] { 0xFF, 0xFE }, 65534L)]
    public void Integers_UnverifiedRuleR2_ReadAsTwosComplementOrUnsigned(string typeName, byte[] octets, long expected) {
        var model = Ieee1516(Basic("RPRunsignedInteger16BE", "16", "Big"));
        var value = model.Type(typeName).Decode(octets).Value;

        Assert.True(value.TryGetInt64(out var number));
        Assert.Equal(expected, number);
        Assert.True(value.TryGetDouble(out var real));
        Assert.Equal(expected, real);
        Assert.Equal(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), value.GetDisplayText());
        Assert.Equal(expected >= 0, value.TryGetUInt64(out _));
    }

    [Fact]
    public void UnsignedSixtyFourBitValuesAboveLongMax_ReadOnlyAsUInt64() {
        var model = Ieee1516(Basic("RPRunsignedInteger64BE", "64", "Big"));
        var value = model.Type("RPRunsignedInteger64BE").Decode(Enumerable.Repeat((byte)0xFF, 8).ToArray()).Value;

        Assert.False(value.TryGetInt64(out _));
        Assert.True(value.TryGetUInt64(out var number));
        Assert.Equal(ulong.MaxValue, number);
        Assert.Equal("18446744073709551615", value.GetDisplayText());
        Assert.True(value.TryGetDouble(out var real));
        Assert.Equal(ulong.MaxValue, real);
    }

    [Fact]
    public void Floats_ReadOnlyAsDoublesAndDisplayRoundTrip() {
        var value = Model.Type("HLAfloat32BE").Decode(new OctetWriter().Float32(0.1f).ToArray()).Value;

        Assert.True(value.TryGetDouble(out var real));
        Assert.Equal(0.1f, (float)real);
        Assert.False(value.TryGetInt64(out _));
        Assert.False(value.TryGetText(out _));
        Assert.Equal(0.1f.ToString("R", System.Globalization.CultureInfo.InvariantCulture), value.GetDisplayText());
    }

    [Fact]
    public void ScalarsOfUnknownMeaning_KeepTheirOctetsOnly() {
        var model = Ieee1516(Basic("Blob3", "24", "Big"));
        var value = model.Type("Blob3").Decode(new byte[] { 1, 2, 0xAB }).Value;

        Assert.False(value.TryGetInt64(out _));
        Assert.False(value.TryGetDouble(out _));
        Assert.Equal("0102ab", value.GetDisplayText());
        Assert.Equal(new byte[] { 1, 2, 0xAB }, value.GetBytes());
    }

    [Theory]
    [InlineData(0, "false")]
    [InlineData(1, "true")]
    [InlineData(7, "true")]
    public void BooleanScalars_DisplayAsTrueOrFalse(int octet, string expected) {
        var alive = ShipModel.ShipMember(Ship, "Alive");

        var value = alive.Decode(new[] { (byte)octet }, "Alive").Value;

        Assert.Equal(expected, value.GetDisplayText());
        Assert.True(value.TryGetInt64(out var number));
        Assert.Equal(octet, number);
    }

    // ------------------------------------------------------------- text

    [Fact]
    public void HlaAsciiString_UnverifiedRuleR10_IsLatin1WithItsCount() {
        var octets = new OctetWriter().Int32(3).Octets(0x41, 0xE9, 0x00).ToArray();

        var value = Model.Type("HLAASCIIstring").Decode(octets).Value;

        Assert.Equal(3, value.CountAsWritten);
        Assert.True(value.TryGetText(out var text));
        Assert.Equal("A\u00E9\0", text);
        Assert.Equal("A\u00E9", value.GetDisplayText());
        Assert.Empty(value.Children);
        Assert.Equal(7, value.Length);
    }

    [Fact]
    public void HlaUnicodeString_UnverifiedRuleR11_IsUtf16BigEndianCountingCodeUnits() {
        var octets = new OctetWriter().Int32(2).Utf16('\u00C5', '\u4E2D').ToArray();

        var value = Model.Type("HLAunicodeString").Decode(octets).Value;

        Assert.Equal(2, value.CountAsWritten);
        Assert.Equal("\u00C5\u4E2D", value.GetDisplayText());
        Assert.Equal(8, value.Length);
    }

    [Fact]
    public void StringInARecord_TheNextFieldFollowsItsCharacters() {
        var octets = new OctetWriter().Int32(2).Latin1("ok").Zeros(2).Int32(42).ToArray();

        var root = Model.Type("Tagged").Decode(octets, "Tag").Value;

        Assert.Equal("ok", root.Find("Tag.Name").GetDisplayText());
        Assert.Equal(8, root.Find("Tag.Code").Offset);
        Assert.Equal(42, root.Number("Tag.Code"));
    }

    [Fact]
    public void FixedArrayOfCharacters_ReadsAsTextAndDisplaysWithoutTrailingNuls() {
        var octets = new OctetWriter().Latin1("HULL-7").Zeros(5).ToArray();

        var value = Model.Type("HullText").Decode(octets).Value;

        Assert.Equal(11, value.Children.Count);
        Assert.Null(value.CountAsWritten);
        Assert.True(value.TryGetText(out var text));
        Assert.Equal("HULL-7\0\0\0\0\0", text);
        Assert.Equal("HULL-7", value.GetDisplayText());
        Assert.Equal("H", value.Find("[0]").GetDisplayText());
        Assert.Equal("", value.Find("[10]").GetDisplayText());
    }

    [Fact]
    public void Hla13CharArray_ReadsAsText() {
        var callsign = ShipModel.ShipMember(Ship, "Callsign");

        var value = callsign.Decode(new OctetWriter().Latin1("SEA").ToArray(), "Callsign").Value;

        Assert.Equal(3, value.CountAsWritten);
        Assert.Equal("SEA", value.GetDisplayText());
    }

    [Fact]
    public void OtherArraysRecordsAndVariants_DisplayAsHex() {
        var octets = new OctetWriter().Int16(1).Int16(2).ToArray();

        var value = Model.Type("Lengthless").Decode(octets).Value;

        Assert.False(value.TryGetText(out _));
        Assert.Equal("00010002", value.GetDisplayText());
        Assert.Equal(2, value.CountAsWritten);
    }

    // ------------------------------------------------------------- structure

    [Fact]
    public void CountedArray_UnverifiedRuleR8_ElementsFollowTheCountAndItsPadding() {
        var octets = new OctetWriter().Int32(2).Zeros(4).Float64(1.5).Float64(-3).ToArray();

        var root = Model.Type("Samples").Decode(octets, "S").Value;

        Assert.Equal(2, root.CountAsWritten);
        Assert.Equal(new[] { "S[0]@8", "S[1]@16" }, root.Children.Select(child => $"{child.FieldPath}@{child.Offset}"));
        Assert.Equal(-3, root.Number("S[1]"));
        Assert.Equal(-3, root.Number("[1]"));
        Assert.False(root.TryFind("S[2]", out _));
    }

    [Fact]
    public void FixedArray_UnverifiedRuleR7_ElementsSitOnTheStride() {
        var octets = new OctetWriter().Int32(5).Octet(1).Zeros(3).Int32(6).Octet(0).ToArray();

        var root = Model.Type("Pairs").Decode(octets).Value;

        Assert.Equal(new[] { 0, 8 }, root.Children.Select(child => child.Offset));
        Assert.Equal(new[] { 5, 5 }, root.Children.Select(child => child.Length));
        Assert.Equal(6, root.Number("[1].Number"));
        Assert.Equal(13, root.Length);
    }

    [Fact]
    public void Variant_UnverifiedRuleR9_ANonRecordPayloadIsOneChildNamedByItsEnumerator() {
        var octets = new OctetWriter().Octet(2).Zeros(7).Float64(9.5).ToArray();

        var root = Model.Type("Setting").Decode(octets, "Setting").Value;

        Assert.Equal("Rate", root.Alternative!.Name);
        Assert.Equal(new[] { "Setting.Mode", "Setting.Rate" }, root.Children.Select(child => child.FieldPath));
        Assert.Equal(8, root.Children[1].Offset);
        Assert.Equal(9.5, root.Number("Setting.Rate"));
        Assert.Equal(9.5, root.Number("rate"));
        Assert.False(root.TryFind("Setting.Level", out _));
    }

    [Fact]
    public void Variant_ANoDataAlternativeHasOnlyTheDiscriminant() {
        var root = Model.Type("Setting").Decode(new byte[8]).Value;

        Assert.Equal("Off", root.Alternative!.Name);
        Assert.Single(root.Children);
        Assert.Equal(8, root.Length);
        Assert.Equal("0000000000000000", root.GetDisplayText());
    }

    [Fact]
    public void Variant_AnIntegerDiscriminantNamesItsPayloadByValue() {
        var octets = new OctetWriter().Int16(1).Zeros(2).Int16(-4).ToArray();

        var root = Model.Type("Coded").Decode(octets).Value;

        Assert.Equal("Short", root.Alternative!.Name);
        Assert.Equal(4, root.Children[1].Offset);
        Assert.Equal("1", root.Children[1].FieldPath);
        Assert.Equal(-4, root.Number("1"));
    }

    [Fact]
    public void Nodes_HaveTheirTypes() {
        var root = Model.Type("SpatialVariantStruct").Decode(SpatialSample().ToArray()).Value;

        Assert.Equal("WorldLocationStruct", root.Find("WorldLocation").Type.Name);
        Assert.Equal(WireTypeKind.Record, root.Find("WorldLocation").Type.Kind);
        Assert.Equal(3, root.Find("WorldLocation").Children.Count);
        Assert.Null(root.Find("WorldLocation").Alternative);
        Assert.Null(root.Find("WorldLocation").Enumerator);
        Assert.Null(root.Find("WorldLocation").CountAsWritten);
    }

    [Fact]
    public void TryFind_ANullPathThrows() {
        var root = Model.Type("Padded").Decode(new byte[8]).Value;

        Assert.Throws<System.ArgumentNullException>(() => root.TryFind(null!, out _));
    }
}
