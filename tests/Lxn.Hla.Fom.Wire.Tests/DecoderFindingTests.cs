using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WIRE2001 to WIRE2010 and WIRE3001 to WIRE3004: for each, a failing and a passing input.</summary>
public class DecoderFindingTests {
    private static readonly WireModel Model = DecodeModel();

    private static readonly FomDocument Ship = Hla13Ship();

    private static readonly WireModel ShipModel = WireModel.Create(Ship);

    /// <summary>Lengthless arrays: of 5-octet elements with a stride of 8, alone and as a last field, and of strings.</summary>
    private static readonly WireModel Holds = Ieee1516(
        Record("Hold", "Tonnes:HLAinteger32BE", "Bay:HLAoctet"),
        ArrayType("Holds", "Hold", "Dynamic", "RPRlengthlessArray"),
        Record("Manifest", "Number:HLAinteger32BE", "List:Holds"),
        ArrayType("Labels", "HLAASCIIstring", "Dynamic", "RPRlengthlessArray"));

    private static WireType Member(string name) => ShipModel.ShipMember(Ship, name);

    // ------------------------------------------------------------- WIRE2001 TooShort

    [Fact]
    public void TooShort_AValueEndingInsideThePaddingBeforeAField_IsTooShortForTheField() {
        var result = Model.Type("Padded").Decode(new byte[] { 1, 0 });

        // The finding covers the absent padding and the field, from where the value ends.
        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(2, 6, "B");
        Assert.Equal("4 octets", finding.Expected);
        Assert.Equal("0 octets", finding.Actual);
        var opaque = result.Value.Find("B");
        Assert.True(opaque.IsOpaque);
        Assert.Equal(2, opaque.Offset);
        Assert.Equal(0, opaque.Length);
    }

    [Fact]
    public void TooShort_ACutOffCount_IsTooShortForTheArray() {
        var result = Model.Type("Samples").Decode(new byte[] { 0, 0 }, "Samples");

        result.Single(WireFindingKind.TooShort).AssertAt(0, 4, "Samples");
        Assert.True(result.Value.IsOpaque);
        Assert.Equal(2, result.Value.Length);
    }

    [Fact]
    public void TooShort_UnverifiedRuleR7_ACutOffFixedArray_IsTooShortForTheWholeArray() {
        var octets = new OctetWriter().Int32(1).Octet(1).Zeros(3).Octet(0).ToArray();

        var result = Model.Type("Pairs").Decode(octets, "Pairs");

        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(0, 13, "Pairs");
        Assert.Equal("13 octets", finding.Expected);
        Assert.Equal("9 octets", finding.Actual);
        Assert.True(result.Value.IsOpaque);
        Assert.Equal(9, result.Value.Length);
    }

    [Theory]
    [InlineData("0000000300000003F76C460000000002624B", "HLAhandleList", 18, 6, "[2]")]
    [InlineData("00000001BE", "HLAinteractionSubscription", 5, 7, "HLAactive")]
    public void TooShort_AValueEndingInsideThePadding_IsReportedWithinTheRange(string hex, string typeName, int offset, int length, string fieldPath) {
        var octets = Enumerable.Range(0, hex.Length / 2).Select(index => System.Convert.ToByte(hex.Substring(2 * index, 2), 16)).ToArray();

        var result = Model.Type(typeName).Decode(octets);

        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(offset, length, fieldPath);
        Assert.InRange(finding.Offset!.Value, 0, octets.Length);
    }

    [Fact]
    public void TooShort_ALargeFixedArray_IsCheckedAgainstTheRemainingOctetsFirst() {
        var model = TestFoms.Ieee1516(TestFoms.ArrayType("Huge", "HLAinteger32BE", "1000000", "HLAfixedArray"));
        var octets = new byte[10];

        var result = model.Type("Huge").Decode(octets);

        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(0, 4_000_000, "");
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal("4000000 octets", finding.Expected);
        Assert.Equal("10 octets", finding.Actual);
        Assert.True(result.HasErrors);
        Assert.False(WireDecoder.Validate(model.Type("Huge"), octets, 0, octets.Length, null, new List<WireFinding>()));
    }

    [Fact]
    public void TooShort_UnverifiedRuleR6_TheWholeRecordPasses() {
        var result = Model.Type("Padded").Decode(new OctetWriter().Octet(1).Zeros(3).Int32(7).ToArray());

        Assert.Empty(result.Findings);
        Assert.Equal(4, result.Value.Find("B").Offset);
        Assert.True(result.Value.Find("B").TryGetInt64(out var b));
        Assert.Equal(7, b);
    }

    // ------------------------------------------------------------- WIRE2002 TrailingBytes

    [Fact]
    public void TrailingBytes_OctetsAfterTheRootValue_AreAWarningAndTheValueIsKept() {
        var result = Model.Type("Padded").Decode(new OctetWriter().Octet(1).Zeros(3).Int32(7).Octet(9).ToArray(), "P");

        var finding = result.Single(WireFindingKind.TrailingBytes);
        finding.AssertAt(8, 1, "P");
        Assert.Equal("Padded", finding.TypeName);
        Assert.Equal(8, result.ConsumedLength);
        Assert.Equal(7, result.Value.Number("P.B"));
    }

    [Fact]
    public void TrailingBytes_NoneWhenTheValueFillsTheRange() {
        Assert.Empty(Model.Type("Padded").Decode(new OctetWriter().Octet(1).Zeros(3).Int32(7).ToArray()).Findings);
    }

    // ------------------------------------------------------------- WIRE2003 NonZeroPadding

    [Fact]
    public void NonZeroPadding_UnverifiedRuleR6_BeforeAField_BelongsToThatField() {
        var result = Model.Type("Padded").Decode(new OctetWriter().Octet(1).Octets(0, 5, 0).Int32(7).ToArray());

        var finding = result.Single(WireFindingKind.NonZeroPadding);
        finding.AssertAt(1, 3, "B");
        Assert.Equal("000000", finding.Expected);
        Assert.Equal("000500", finding.Actual);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal(7, result.Value.Number("B"));
    }

    [Fact]
    public void NonZeroPadding_UnverifiedRuleR8_AfterTheCount_BelongsToElementZero() {
        var octets = new OctetWriter().Int32(1).Octets(0, 0, 0, 0xFF).Float64(1.5).ToArray();

        var result = Model.Type("Samples").Decode(octets, "Samples");

        result.Single(WireFindingKind.NonZeroPadding).AssertAt(4, 4, "Samples[0]");
        Assert.Equal(1.5, result.Value.Number("Samples[0]"));
    }

    [Fact]
    public void NonZeroPadding_UnverifiedRuleR7_BetweenElements_BelongsToTheNextElement() {
        var octets = new OctetWriter().Int32(1).Octet(1).Octets(0, 0, 1).Int32(2).Octet(0).ToArray();

        var result = Model.Type("Pairs").Decode(octets);

        var finding = result.Single(WireFindingKind.NonZeroPadding);
        finding.AssertAt(5, 3, "[1]");
        Assert.Equal("Pair", finding.TypeName);
        Assert.Equal(2, result.Value.Number("[1].Number"));
        Assert.Equal(8, result.Value.Find("[1]").Offset);
    }

    [Fact]
    public void NonZeroPadding_NoneWhenEveryPaddingOctetIsZero() {
        var octets = new OctetWriter().Int32(1).Octet(1).Zeros(3).Int32(2).Octet(0).ToArray();

        Assert.Empty(Model.Type("Pairs").Decode(octets).Findings);
    }

    // ------------------------------------------------------------- WIRE2004 CountExceedsRemaining

    [Fact]
    public void CountExceedsRemaining_ACountTooLargeForTheOctets_StopsBeforeAnyElement() {
        var octets = new OctetWriter().Int32(3).Zeros(4).Float64(1.0).ToArray();

        var result = Model.Type("Samples").Decode(octets, "Samples");

        var finding = result.Single(WireFindingKind.CountExceedsRemaining);
        finding.AssertAt(0, 4, "Samples");
        Assert.Equal("32 octets", finding.Expected);
        Assert.Equal("16 octets", finding.Actual);
        Assert.True(result.Value.IsOpaque);
        Assert.Equal(16, result.Value.Length);
    }

    [Fact]
    public void CountExceedsRemaining_NoneWhenTheElementsAreThere() {
        var result = Model.Type("Samples").Decode(new OctetWriter().Int32(1).Zeros(4).Float64(1.0).ToArray(), "Samples");

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Value.CountAsWritten);
        Assert.Equal(1.0, result.Value.Number("Samples[0]"));
    }

    [Theory]
    [InlineData("Samples")]
    [InlineData("Shorts")]
    [InlineData("HLAASCIIstring")]
    [InlineData("HLAunicodeString")]
    public void CountExceedsRemaining_AHostileCount_IsCheckedAgainstTheRemainingOctetsFirst(string typeName) {
        var octets = new OctetWriter().Int32(int.MaxValue).Zeros(12).ToArray();

        var result = Model.Type(typeName).Decode(octets);

        result.Single(WireFindingKind.CountExceedsRemaining).AssertAt(0, 4, "");
        Assert.True(result.Value.IsOpaque);
        Assert.Empty(result.Value.Children);
    }

    // ------------------------------------------------------------- WIRE2005 NegativeCount

    [Fact]
    public void NegativeCount_ACountBelowZero_IsAnErrorAndStops() {
        var result = Model.Type("Shorts").Decode(new OctetWriter().Int32(-1).Int16(5).ToArray());

        var finding = result.Single(WireFindingKind.NegativeCount);
        finding.AssertAt(0, 4, "");
        Assert.Equal("-1", finding.Actual);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.True(result.Value.IsOpaque);
    }

    [Fact]
    public void NegativeCount_NoneForAZeroCount() {
        var result = Model.Type("Shorts").Decode(new OctetWriter().Int32(0).ToArray());

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Value.CountAsWritten);
        Assert.Empty(result.Value.Children);
    }

    // ------------------------------------------------------------- WIRE2006 CountOutsideCardinality

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void CountOutsideCardinality_ACountedArray_IsAWarningAndDecodingGoesOn(int count) {
        var writer = new OctetWriter().Int32(count).Zeros(4);
        for (var index = 0; index < count; index++) {
            writer.Float64(index);
        }

        var result = Model.Type("FewSamples").Decode(writer.ToArray());

        var finding = result.Single(WireFindingKind.CountOutsideCardinality);
        finding.AssertAt(0, 4, "");
        Assert.Equal("[1..3]", finding.Expected);
        Assert.Equal(count.ToString(System.Globalization.CultureInfo.InvariantCulture), finding.Actual);
        Assert.Equal(count, result.Value.Children.Count);
    }

    [Fact]
    public void CountOutsideCardinality_NoneInsideTheRange() {
        var result = Model.Type("FewSamples").Decode(new OctetWriter().Int32(2).Zeros(4).Float64(1).Float64(2).ToArray());

        Assert.Empty(result.Findings);
    }

    [Fact]
    public void CountOutsideCardinality_AnHla13OneOrMoreArrayWithNoElements() {
        var crew = Member("Crew");

        Assert.Equal(WireArrayLayout.LengthFromBuffer, Assert.IsType<WireArrayType>(crew).Layout);
        crew.Decode(System.Array.Empty<byte>(), "Crew").Single(WireFindingKind.CountOutsideCardinality).AssertAt(0, 0, "Crew");
        Assert.Empty(crew.Decode(new OctetWriter().UInt32(1).Float32(2).ToArray(), "Crew").Findings);
    }

    [Fact]
    public void CountOutsideCardinality_VariableSizeElementsPastTheMaximum_IsReportedAtTheFirstExcessElement() {
        var octets = new OctetWriter().Int32(1).Latin1("a").Int32(1).Latin1("b").Int32(1).Latin1("c").ToArray();

        var result = Member("Labels").Decode(octets, "Labels");

        var finding = result.Single(WireFindingKind.CountOutsideCardinality);
        finding.AssertAt(10, 5, "Labels");
        Assert.Equal("more than 2", finding.Actual);
        Assert.Equal(3, result.Value.CountAsWritten);
    }

    [Fact]
    public void CountOutsideCardinality_VariableSizeElementsShortOfTheMinimum_IsReportedWhereTheArrayEnds() {
        Member("Labels").Decode(System.Array.Empty<byte>(), "Labels").Single(WireFindingKind.CountOutsideCardinality).AssertAt(0, 0, "Labels");
        Assert.Empty(Member("Labels").Decode(new OctetWriter().Int32(1).Latin1("a").ToArray(), "Labels").Findings);
    }

    // ------------------------------------------------------------- WIRE2007 PartialElement

    [Fact]
    public void PartialElement_ALengthFromBufferArrayEndingInsideAnElement_IsAnErrorOnThatElement() {
        var octets = new OctetWriter().UInt32(7).Float32(1.5f).UInt32(8).ToArray();

        var result = Member("Parts").Decode(octets, "Parts");

        var finding = result.Single(WireFindingKind.PartialElement);
        finding.AssertAt(8, 4, "Parts[1]");
        Assert.Equal("PartRecord", finding.TypeName);
        Assert.Equal("8 octets", finding.Expected);
        Assert.Equal("4 octets", finding.Actual);
        Assert.Equal(1.5, result.Value.Number("Parts[0].Value"));
        Assert.True(result.Value.Find("Parts[1]").IsOpaque);
        Assert.Equal(12, result.ConsumedLength);
    }

    [Fact]
    public void PartialElement_NoneWhenTheOctetsHoldWholeElements() {
        var result = Member("Parts").Decode(new OctetWriter().UInt32(7).Float32(1.5f).UInt32(8).Float32(2.5f).ToArray(), "Parts");

        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
        Assert.Equal(2.5, result.Value.Number("Parts[1].Value"));
    }

    [Fact]
    public void PartialElement_OfAnRprLengthlessArray() {
        var result = Model.Type("Lengthless").Decode(new OctetWriter().Int16(1).Int16(2).Octet(3).ToArray());

        result.Single(WireFindingKind.PartialElement).AssertAt(4, 1, "[2]");
        Assert.Equal(2, result.Value.Number("[1]"));
    }

    /// <summary>GRIM 6.8.5.1 counts the padding of the last element in the array; R7 has none there. Either is accepted.</summary>
    [Fact]
    public void LengthlessArray_MayEndWithThePaddingOfItsLastElement() {
        var holds = Holds.Type("Holds");
        var octets = new OctetWriter().Int32(1).Octet(1).Zeros(3).Int32(2).Octet(2).ToArray();

        foreach (var value in new[] { octets, octets.Concat(new byte[3]).ToArray() }) {
            var result = holds.Decode(value, "H");

            Assert.Empty(result.Findings);
            Assert.Equal(2, result.Value.CountAsWritten);
            Assert.Equal(2, result.Value.Number("H[1].Tonnes"));
            Assert.Equal(value.Length, result.ConsumedLength);
            Assert.Equal(value.Length, result.Value.Length);
        }

        Assert.Empty(Holds.Type("Manifest").Decode(new OctetWriter().Int32(9).Octets(octets).Zeros(3).ToArray(), "M").Findings);
    }

    [Fact]
    public void LengthlessArray_NonZeroPaddingAfterItsLastElement_IsNonZeroPaddingOnTheArray() {
        var octets = new OctetWriter().Int32(1).Octet(1).Octets(0, 7, 0).ToArray();

        var finding = Holds.Type("Holds").Decode(octets, "H").Single(WireFindingKind.NonZeroPadding);

        finding.AssertAt(5, 3, "H");
        Assert.Equal("000700", finding.Actual);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void LengthlessArray_AnyOtherNumberOfOctetsLeft_IsAPartialElement(int left) {
        var octets = new OctetWriter().Int32(1).Octet(1).Zeros(left).ToArray();

        Holds.Type("Holds").Decode(octets, "H").Single(WireFindingKind.PartialElement).AssertAt(5, left, "H[1]");
    }

    [Fact]
    public void LengthlessArray_OfVariableSizeElements_MayEndWithThePaddingOfItsLastElement() {
        var octets = new OctetWriter().Int32(2).Latin1("ab").Zeros(2).ToArray();

        var result = Holds.Type("Labels").Decode(octets, "L");
        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Value.CountAsWritten);
        Assert.Equal(8, result.ConsumedLength);

        octets[7] = 1;
        Holds.Type("Labels").Decode(octets, "L").Single(WireFindingKind.NonZeroPadding).AssertAt(6, 2, "L");
    }

    [Fact]
    public void PartialElement_OfVariableSizeElementsEndingInThePadding() {
        var octets = new OctetWriter().Int32(2).Latin1("ab").Zeros(2).ToArray();

        var result = Member("Names").Decode(octets, "Names");

        result.Single(WireFindingKind.PartialElement).AssertAt(6, 2, "Names[1]");
        Assert.True(result.Value.Find("Names[0]").TryGetText(out var text));
        Assert.Equal("ab", text);
    }

    [Fact]
    public void PartialElement_NoneForVariableSizeElementsThatFillTheValue() {
        var octets = new OctetWriter().Int32(2).Latin1("ab").Int32(1).Latin1("c").ToArray();

        var result = Member("Names").Decode(octets, "Names");

        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
        Assert.Equal("c", result.Value.Find("Names[1]").GetDisplayText());
        Assert.Equal(6, result.Value.Find("Names[1]").Offset);
    }

    // ------------------------------------------------------------- WIRE2008 PaddingAbsent

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR9_ANoDataAlternativeAtTheEnd_IsInfo() {
        var result = Model.Type("Setting").Decode(new byte[] { 0 }, "Setting");

        var finding = result.Single(WireFindingKind.PaddingAbsent);
        finding.AssertAt(1, 7, "Setting");
        Assert.Equal(DiagnosticSeverity.Info, finding.Severity);
        Assert.Equal("7 octets", finding.Expected);
        Assert.Equal("0 octets", finding.Actual);
        Assert.False(result.HasErrors);
        Assert.Equal("Off", result.Value.Alternative!.Name);
        Assert.Equal(1, result.Value.Length);
    }

    [Fact]
    public void PaddingAbsent_PartOfThePaddingPresent() {
        var result = Model.Type("Setting").Decode(new byte[] { 0, 0, 0 });

        var finding = result.Single(WireFindingKind.PaddingAbsent);
        finding.AssertAt(3, 5, "");
        Assert.Equal("2 octets", finding.Actual);
        Assert.Equal(3, result.ConsumedLength);
    }

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR8_AnEmptyCountedArrayWithoutItsCountPadding() {
        var result = Model.Type("Samples").Decode(new OctetWriter().Int32(0).ToArray());

        result.Single(WireFindingKind.PaddingAbsent).AssertAt(4, 4, "");
        Assert.Equal(0, result.Value.CountAsWritten);
    }

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR9_ANoDataAlternativeAsTheLastField_IsInfo() {
        var result = Model.Type("OctetThenSetting").Decode(new OctetWriter().Octet(1).Zeros(7).Octet(0).ToArray(), "R");

        result.Single(WireFindingKind.PaddingAbsent).AssertAt(9, 7, "R.S");
        Assert.Equal(9, result.ConsumedLength);
    }

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR7_ANoDataAlternativeAsTheLastElement_IsInfo() {
        var result = Model.Type("TwoSettings").Decode(new byte[9]);

        result.Single(WireFindingKind.PaddingAbsent).AssertAt(9, 7, "[1]");
        Assert.Equal(9, result.ConsumedLength);
    }

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR9_BeforeALaterField_TheFieldIsTooShortInstead() {
        var result = Model.Type("SettingThenOctet").Decode(new byte[3], "R");

        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(3, 6, "R.Tail");
        Assert.Equal("1 octet", finding.Expected);
        Assert.Equal("0 octets", finding.Actual);
        var setting = result.Value.Find("R.S");
        Assert.Equal("Off", setting.Alternative!.Name);
        Assert.Equal(3, setting.Length);
        Assert.True(result.Value.Find("R.Tail").IsOpaque);
        Assert.Equal(3, result.Value.Find("R.Tail").Offset);
    }

    [Fact]
    public void PaddingAbsent_UnverifiedRuleR8_AnEmptyCountedArrayBeforeALaterField_TheFieldIsTooShortInstead() {
        var result = Model.Type("SamplesThenOctet").Decode(new OctetWriter().Int32(0).ToArray());

        result.Single(WireFindingKind.TooShort).AssertAt(4, 5, "Tail");
        Assert.Equal(0, result.Value.Find("Arr").CountAsWritten);
        Assert.Equal(4, result.Value.Find("Arr").Length);
    }

    [Fact]
    public void PaddingAbsent_NoneWhenThePaddingIsWritten() {
        Assert.Empty(Model.Type("Setting").Decode(new byte[8]).Findings);
        Assert.Empty(Model.Type("Samples").Decode(new byte[8]).Findings);
    }

    // ------------------------------------------------------------- WIRE2009 UnresolvedType

    [Fact]
    public void UnresolvedType_AFieldThatCannotBeLaidOut_IsAWarningAndTheRestIsOpaque() {
        var result = Model.Type("Broken").Decode(new byte[] { 1, 2, 3 });

        var finding = result.Single(WireFindingKind.UnresolvedType);
        finding.AssertAt(1, 2, "B");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal("Missing", finding.TypeName);
        Assert.False(result.HasErrors);
        var opaque = result.Value.Find("B");
        Assert.True(opaque.IsOpaque);
        Assert.Equal("0203", opaque.GetDisplayText());
        Assert.False(result.Value.TryFind("C", out _));
    }

    [Theory]
    [InlineData("Flag", "NA")]
    [InlineData("Ghost", "")]
    public void UnresolvedType_AMemberWithNoTypeInformation_IsInfo(string member, string typeName) {
        var result = Member(member).Decode(new byte[] { 0xAB, 0xCD }, member);

        var finding = result.Single(WireFindingKind.UnresolvedType);
        finding.AssertAt(0, 2, member);
        Assert.Equal(DiagnosticSeverity.Info, finding.Severity);
        Assert.Equal(typeName, finding.TypeName);
        Assert.True(result.Value.IsOpaque);
        Assert.Equal("abcd", result.Value.GetDisplayText());
    }

    [Fact]
    public void UnresolvedType_NoneForAResolvedMember() {
        Assert.Empty(Member("Alive").Decode(new byte[] { 1 }, "Alive").Findings);
    }

    // ------------------------------------------------------------- WIRE2010 LimitExceeded

    [Fact]
    public void LimitExceeded_MoreThanTheItemLimit_StopsBeforeWalkingAny() {
        var model = TestFoms.Ieee1516(TestFoms.ArrayType("Octets", "HLAoctet", "Dynamic", "HLAvariableArray"));
        var octets = new OctetWriter().Int32(1_048_577).Zeros(1_048_577).ToArray();

        var result = model.Type("Octets").Decode(octets);

        var finding = result.Single(WireFindingKind.LimitExceeded);
        finding.AssertAt(0, octets.Length, "");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal("at most 1048576 items", finding.Expected);
        Assert.Equal("1048577 items", finding.Actual);
        Assert.True(result.Value.IsOpaque);
    }

    [Fact]
    public void LimitExceeded_AFixedArrayOfMoreItemsThanTheLimit_IsUnresolvedInTheModel() {
        var finding = Assert.Single(Model.Findings, item => item.TypeName == "TooManyOctets");

        Assert.Equal(WireFindingKind.UnsupportedConstruct, finding.Kind);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, Model.Type<WireUnresolvedType>("TooManyOctets").Reason);
        Assert.Equal(WireFindingKind.UnresolvedType, Model.Type("TooManyOctets").Decode(new byte[1_048_577]).Single(WireFindingKind.UnresolvedType).Kind);
    }

    [Fact]
    public void LimitExceeded_FieldsOfEachElementCountAsItems() {
        var model = TestFoms.Ieee1516(
            TestFoms.Record("TokenPair", "A:HLAtoken", "B:HLAtoken"),
            TestFoms.ArrayType("TokenPairs", "TokenPair", "Dynamic", "HLAvariableArray"));
        var atLimit = new OctetWriter().Int32(349_525).ToArray();
        var hostile = new OctetWriter().Int32(349_526).ToArray();
        var findings = new List<WireFinding>();

        Assert.True(WireDecoder.Validate(model.Type("TokenPairs"), atLimit, 0, atLimit.Length, null, findings));
        Assert.Empty(findings);
        var finding = model.Type("TokenPairs").Decode(hostile).Single(WireFindingKind.LimitExceeded);
        finding.AssertAt(0, 4, "");
        Assert.Equal("1048578 items", finding.Actual);
    }

    [Fact]
    public void LimitExceeded_ReachedWhileWalking_StopsAtTheItemPastTheLimit() {
        // Elements of variable size, counted only as they are walked: 1,048,577 empty strings.
        var model = TestFoms.Ieee1516(TestFoms.ArrayType("Names", "HLAASCIIstring", "Dynamic", "RPRlengthlessArray"));
        var octets = new byte[4 * 1_048_577];

        var result = model.Type("Names").Decode(octets);

        var finding = result.Single(WireFindingKind.LimitExceeded);
        finding.AssertAt(4 * 1_048_576, 4, "[1048576]");
        Assert.Equal("more than 1048576 items", finding.Actual);
    }

    [Fact]
    public void LimitExceeded_ALengthFromBufferArrayOfVariableSizeElementsOfNoOctets_IsUnbounded() {
        var model = TestFoms.Ieee1516(
            TestFoms.ArrayType("NoStrings", "HLAunicodeString", "0", "HLAfixedArray"),
            TestFoms.ArrayType("NoStringRun", "NoStrings", "Dynamic", "RPRlengthlessArray"));

        var result = model.Type("NoStringRun").Decode(new byte[] { 0 });

        var finding = result.Single(WireFindingKind.LimitExceeded);
        finding.AssertAt(0, 1, "");
        Assert.Equal("unbounded", finding.Actual);
        Assert.True(result.Value.IsOpaque);
        Assert.Empty(model.Type("NoStringRun").Decode(System.Array.Empty<byte>()).Findings);
    }

    [Fact]
    public void LimitExceeded_RecordsThatEachHoldTheOneBelowTwice_AreUnresolvedPastTheLimit() {
        // R(i) holds 2^(i+1) - 2 items: R19 is 1,048,574, within the limit, and R20 is past it.
        var dataTypes = new List<FomDataType> { TestFoms.Record("R0") };
        for (var level = 1; level <= 31; level++) {
            var below = "R" + (level - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            dataTypes.Add(TestFoms.Record("R" + level.ToString(System.Globalization.CultureInfo.InvariantCulture), "A:" + below, "B:" + below));
        }

        var model = TestFoms.Ieee1516(dataTypes.ToArray());
        var findings = new List<WireFinding>();

        Assert.True(model.Type("R19").IsResolved);
        Assert.True(WireDecoder.Validate(model.Type("R19"), System.Array.Empty<byte>(), 0, 0, null, findings));
        Assert.Empty(findings);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("R20").Reason);
        Assert.False(model.Type("R31").IsResolved);
        Assert.Equal(WireFindingKind.UnresolvedType, model.Type("R31").Decode(System.Array.Empty<byte>()).Single(WireFindingKind.UnresolvedType).Kind);
        Assert.False(model.Type("R31").TryGetEncodedSize(null, null, out _, out var error));
        Assert.Equal(WireFindingKind.UnresolvedPath, error.Kind);
    }

    [Fact]
    public void LimitExceeded_NoneAtTheLimit() {
        var octets = new byte[1_048_576];
        var findings = new List<WireFinding>();

        Assert.True(WireDecoder.Validate(Model.Type("MaxOctets"), octets, 0, octets.Length, null, findings));

        Assert.Empty(findings);
    }

    [Fact]
    public void LimitExceeded_ElementsOfNoOctetsCount() {
        var hostile = new OctetWriter().Int32(1_048_577).ToArray();
        var atLimit = new OctetWriter().Int32(1_048_576).ToArray();
        var findings = new List<WireFinding>();

        Model.Type("Tokens").Decode(hostile).Single(WireFindingKind.LimitExceeded).AssertAt(0, 4, "");
        Assert.True(WireDecoder.Validate(Model.Type("Tokens"), atLimit, 0, atLimit.Length, null, findings));
        Assert.Empty(findings);
    }

    [Fact]
    public void LimitExceeded_ALengthFromBufferArrayOfElementsOfNoOctets_IsUnbounded() {
        var result = Model.Type("TokenRun").Decode(new byte[] { 0 });

        Assert.Equal("unbounded", result.Single(WireFindingKind.LimitExceeded).Actual);
        Assert.Empty(Model.Type("TokenRun").Decode(System.Array.Empty<byte>()).Findings);
    }

    [Fact]
    public void LimitExceeded_CountsItemsAcrossTheWholeCall() {
        var model = TestFoms.Ieee1516(
            TestFoms.ArrayType("Octets", "HLAoctet", "Dynamic", "HLAvariableArray"),
            TestFoms.Record("Two", "A:Octets", "B:Octets"));
        var octets = new OctetWriter().Int32(600_000).Zeros(600_000).Int32(600_000).Zeros(600_000).ToArray();
        var findings = new List<WireFinding>();

        Assert.True(WireDecoder.Validate(model.Type("Two"), octets, 0, octets.Length, null, findings));

        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.LimitExceeded, finding.Kind);
        finding.AssertAt(600_004, 600_004, "B");
        Assert.Equal("1200002 items", finding.Actual);
    }

    // ------------------------------------------------------------- WIRE3001 EnumValueNotInFom

    [Fact]
    public void EnumValueNotInFom_HlaBooleanOtherThanZeroOrOne_IsAWarningAndTheValueIsKept() {
        var result = Model.Type("HLAboolean").Decode(new OctetWriter().Int32(2).ToArray());

        var finding = result.Single(WireFindingKind.EnumValueNotInFom);
        finding.AssertAt(0, 4, "");
        Assert.Equal("2", finding.Actual);
        Assert.Null(result.Value.Enumerator);
        Assert.True(result.Value.TryGetInt64(out var value));
        Assert.Equal(2, value);
    }

    [Fact]
    public void EnumValueNotInFom_EveryFindingSharesOneExpectedText_WhateverTheNumberOfEnumerators() {
        var enumerators = Enumerable.Range(1, 300).Select(value => "Code" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var model = TestFoms.Ieee1516(
            TestFoms.Enumerated("Country", "HLAinteger16BE", enumerators),
            TestFoms.ArrayType("Countries", "Country", "Dynamic", "HLAvariableArray"));
        var octets = new OctetWriter().Int32(3).Zeros(6).ToArray();

        var findings = model.Type("Countries").Decode(octets).Findings;

        Assert.Equal(3, findings.Count);
        Assert.All(findings, finding => Assert.Equal(WireFindingKind.EnumValueNotInFom, finding.Kind));
        Assert.StartsWith("Code1=1, Code2=2, ", findings[0].Expected);
        Assert.Same(findings[0].Expected, findings[1].Expected);
        Assert.Same(findings[0].Expected, findings[2].Expected);
    }

    [Fact]
    public void EnumValueNotInFom_NoneForAnEnumerator() {
        var result = Model.Type("HLAboolean").Decode(new OctetWriter().Int32(1).ToArray());

        Assert.Empty(result.Findings);
        Assert.Equal("HLAtrue", result.Value.Enumerator!.Name);
    }

    [Fact]
    public void EnumValueNotInFom_SkippedWhenTheEnumeratorValuesAreUnknown() {
        var model = TestFoms.Ieee1516(TestFoms.Enumerated("Vague", "HLAoctet", "A=1", "B"));

        var result = model.Type("Vague").Decode(new byte[] { 9 });

        Assert.Empty(result.Findings);
        Assert.Null(result.Value.Enumerator);
        Assert.Equal("9", result.Value.GetDisplayText());
    }

    // ------------------------------------------------------------- WIRE3002 NoMatchingAlternative

    [Fact]
    public void NoMatchingAlternative_AnEnumeratorNoAlternativeClaims_WithoutHlaOther() {
        var model = TestFoms.Ieee1516(
            TestFoms.Enumerated("Mode", "HLAoctet", "A=1", "B=2"),
            TestFoms.Variant("OnlyA", "Mode", "Mode", "First=A:HLAinteger16BE"));

        var result = model.Type("OnlyA").Decode(new byte[] { 2, 0, 0, 5 }, "V");

        var finding = result.Single(WireFindingKind.NoMatchingAlternative);
        finding.AssertAt(0, 1, "V.Mode");
        Assert.Equal("A", finding.Expected);
        Assert.Equal("2", finding.Actual);
        Assert.Empty(model.Type("OnlyA").Decode(new byte[] { 1, 0, 0, 5 }, "V").Findings);
    }

    [Fact]
    public void NoMatchingAlternative_NoneWhenHlaOtherTakesTheValue() {
        var result = Model.Type("Coded").Decode(new OctetWriter().Int16(7).Zeros(2).Float32(1.5f).ToArray(), "Coded");

        Assert.Empty(result.Findings);
        Assert.True(result.Value.Alternative!.IsOther);
        Assert.Equal(1.5, result.Value.Number("Coded.7"));
    }

    // ------------------------------------------------------------- WIRE3003 InvalidString

    [Fact]
    public void InvalidString_ALoneSurrogate_IsAWarningAndReadsAsReplacementCharacter() {
        var octets = new OctetWriter().Int32(2).Utf16('\uD800', 'A').ToArray();

        var result = Model.Type("HLAunicodeString").Decode(octets);

        var finding = result.Single(WireFindingKind.InvalidString);
        finding.AssertAt(4, 2, "");
        Assert.Equal("d800", finding.Actual);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal("\uFFFDA", text);
    }

    [Fact]
    public void InvalidString_ALoneLowSurrogateAtTheEnd() {
        var octets = new OctetWriter().Int32(2).Utf16('A', '\uDC00').ToArray();

        Model.Type("HLAunicodeString").Decode(octets).Single(WireFindingKind.InvalidString).AssertAt(6, 2, "");
    }

    [Fact]
    public void InvalidString_NoneForASurrogatePair() {
        var octets = new OctetWriter().Int32(3).Utf16('\uD83D', '\uDE00', 'x').ToArray();

        var result = Model.Type("HLAunicodeString").Decode(octets);

        Assert.Empty(result.Findings);
        Assert.Equal("\uD83D\uDE00x", result.Value.GetDisplayText());
    }

    // ------------------------------------------------------------- WIRE3004 ByteOrderMarkPresent

    [Fact]
    public void ByteOrderMarkPresent_ALeadingFeff_IsAWarningLeftOutOfTheTextAndCounted() {
        var octets = new OctetWriter().Int32(2).Utf16('\uFEFF', 'A').ToArray();

        var result = Model.Type("HLAunicodeString").Decode(octets);

        var finding = result.Single(WireFindingKind.ByteOrderMarkPresent);
        finding.AssertAt(4, 2, "");
        Assert.Equal(2, result.Value.CountAsWritten);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal("A", text);
    }

    [Fact]
    public void ByteOrderMarkPresent_NoneWithoutIt() {
        var result = Model.Type("HLAunicodeString").Decode(new OctetWriter().Int32(2).Utf16('A', 'B').ToArray());

        Assert.Empty(result.Findings);
        Assert.Equal("AB", result.Value.GetDisplayText());
    }

    [Fact]
    public void EveryDecodeFindingKind_IsCoveredHereOrByTheRprEncodings() {
        var decodeKinds = System.Enum.GetValues(typeof(WireFindingKind)).Cast<WireFindingKind>()
            .Where(kind => (int)kind is >= 2000 and < 4000)
            .Select(kind => kind.ToString());
        var testNames = typeof(DecoderFindingTests).GetMethods().Concat(typeof(RprEncodingTests).GetMethods()).Select(method => method.Name).ToList();

        Assert.All(decodeKinds, kind => Assert.Contains(testNames, name => name.StartsWith(kind + "_", System.StringComparison.Ordinal)));
    }
}
