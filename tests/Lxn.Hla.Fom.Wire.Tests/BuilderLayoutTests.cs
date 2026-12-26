using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.BuildFixtures;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireValueBuilder.ToBytes layouts: byte order, padding, counts, strings, variants and the findings
/// for unset, unresolved and unchosen parts. Every clean value is decoded back with no findings.
/// </summary>
public class BuilderLayoutTests {
    private static readonly WireModel Model = DecodeModel();

    private static readonly WireModel Paths = PathFixtures.PathModel();

    private static readonly WireModel Characters = Ieee1516(
        ArrayType("Name", "HLAASCIIchar", "Dynamic", "HLAvariableArray"),
        ArrayType("Wide", "HLAunicodeChar", "4", "HLAfixedArray"));

    [Fact]
    public void LittleEndianFields_UnverifiedRuleR2_AreWrittenInTheirOwnByteOrder() {
        var octets = new WireValueBuilder(Model.Type("Little"), null).Set("A", -2).Set("B", 1.5).Clean();

        Assert.Equal(new OctetWriter().Int32Le(-2).Zeros(4).Float64Le(1.5).ToArray(), octets);
        var value = Model.Type("Little").Decode(octets).Value;
        Assert.Equal(-2, value.Number("A"));
        Assert.Equal(1.5, value.Number("B"));
    }

    [Fact]
    public void LittleEndianEnumeration_OverATypeOfNoStatedSign_IsWrittenLittleEndian() {
        var model = Ieee1516(Basic("TideWord16", "16", "Little"), Enumerated("TideMark", "TideWord16", "High=43981"));

        var octets = new WireValueBuilder(model.Type("TideMark"), null).Set("", 0xABCD).Clean();

        Assert.Equal("cdab", Hex(octets));
    }

    [Fact]
    public void Record_UnverifiedRuleR6_PadsEachFieldToItsBoundaryWithZeros() {
        var octets = new WireValueBuilder(Model.Type("Padded"), null).Set("A", 1).Set("B", 2).Clean();

        Assert.Equal("0100000000000002", Hex(octets));
        Assert.Empty(Model.Type("Padded").Decode(octets).Findings);
    }

    [Fact]
    public void FixedArray_UnverifiedRuleR7_ElementsStartOnTheStrideWithNothingAfterTheLast() {
        var octets = new WireValueBuilder(Model.Type("Pairs"), null)
            .Set("[0].Number", 7).Set("[0].Flag", 1).Set("[1].Number", 8).Set("[1].Flag", 2)
            .Clean();

        Assert.Equal(new OctetWriter().Int32(7).Octet(1).Zeros(3).Int32(8).Octet(2).ToArray(), octets);
        Assert.Empty(Model.Type("Pairs").Decode(octets).Findings);
    }

    [Fact]
    public void CountedArray_UnverifiedRuleR8_WritesTheCountThenPaddingToTheElementBoundary() {
        var octets = new WireValueBuilder(Model.Type("Samples"), "Samples").Set("Samples[0]", 1.5).Set("Samples[1]", 2.5).Clean();

        Assert.Equal(new OctetWriter().Int32(2).Zeros(4).Float64(1.5).Float64(2.5).ToArray(), octets);
        var result = Model.Type("Samples").Decode(octets, "Samples");
        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
    }

    [Fact]
    public void CountedArray_UnverifiedRuleR8_ElementsOfTwoOctetsFollowTheCountDirectly() {
        var octets = new WireValueBuilder(Model.Type("Shorts"), null).Set("[0]", 5).Clean();

        Assert.Equal(new OctetWriter().Int32(1).Int16(5).ToArray(), octets);
    }

    [Fact]
    public void CountedArray_WithoutACount_TakesTheHighestIndexSetPlusOne() {
        var octets = new WireValueBuilder(Model.Type("Shorts"), null).Set("[2]", 7).Build(out var findings);

        Assert.Equal(new OctetWriter().Int32(3).Int16(0).Int16(0).Int16(7).ToArray(), octets);
        Assert.Equal(new[] { "[0]", "[1]" }, findings.UnsetPaths());
        Assert.Equal(new int?[] { 4, 6 }, findings.Select(finding => finding.Offset));
        Assert.Equal(new int?[] { 2, 2 }, findings.Select(finding => finding.Length));
    }

    [Fact]
    public void CountedArray_WithACount_WritesThatManyElements() {
        var octets = new WireValueBuilder(Model.Type("Samples"), null).Count("", 3).Set("[1]", 4.0).Build(out var findings);

        Assert.Equal(new OctetWriter().Int32(3).Zeros(4).Float64(0).Float64(4.0).Float64(0).ToArray(), octets);
        Assert.Equal(new[] { "[0]", "[2]" }, findings.UnsetPaths());
        Assert.Empty(Model.Type("Samples").Decode(octets).Findings);
    }

    [Fact]
    public void CountedArray_CountFromTheChoices_IsUsedLikeTrySetCount() {
        var octets = new WireValueBuilder(Model.Type("Samples"), "S", WireChoices.Empty.WithCount("s", 1)).Set("S[0]", 1.0).Clean();

        Assert.Equal(new OctetWriter().Int32(1).Zeros(4).Float64(1.0).ToArray(), octets);
    }

    [Fact]
    public void CountedArray_UnverifiedRuleR8_EmptyArrayHasItsCountPaddingWritten() {
        var octets = new WireValueBuilder(Model.Type("Samples"), null).Build(out var findings);

        Assert.Equal(new byte[8], octets);
        Assert.Equal(new[] { "" }, findings.UnsetPaths());
        Assert.Contains("empty array", findings[0].Message, System.StringComparison.Ordinal);
        Assert.Empty(Model.Type("Samples").Decode(octets).Findings);
    }

    [Fact]
    public void CountedArray_CountOutsideTheCardinality_IsWrittenForNegativeTests() {
        var octets = new WireValueBuilder(Model.Type("FewSamples"), null).Count("", 0).Clean();

        Assert.Equal(new byte[8], octets);
        Model.Type("FewSamples").Decode(octets).Single(WireFindingKind.CountOutsideCardinality);
    }

    [Fact]
    public void CountedArrayOfTokens_WritesOnlyTheCount() {
        var octets = new WireValueBuilder(Model.Type("Tokens"), null).Count("", 3).Clean();

        Assert.Equal(new OctetWriter().Int32(3).ToArray(), octets);
        Assert.Equal(3, Model.Type("Tokens").Decode(octets).Value.CountAsWritten);
    }

    [Fact]
    public void LengthFromBufferArray_HasNoCount() {
        var octets = new WireValueBuilder(Model.Type("Lengthless"), null).Set("[0]", 1).Set("[1]", -1).Clean();

        Assert.Equal("0001ffff", Hex(octets));
        Assert.Equal(2, Model.Type("Lengthless").Decode(octets).Value.CountAsWritten);
    }

    [Fact]
    public void Hla13ZeroOrMoreMember_IsALengthFromBufferArrayOfItsRecords() {
        var document = Hla13Ship();
        var parts = WireModel.Create(document).ShipMember(document, "Parts");

        var octets = new WireValueBuilder(parts, "Parts").Set("Parts[0].Kind", 3).Set("Parts[0].Value", 0.5).Set("Parts[1].Kind", 4).Build(out var findings);

        Assert.Equal(new OctetWriter().UInt32(3).Float32(0.5f).UInt32(4).Float32(0).ToArray(), octets);
        Assert.Equal(new[] { "Parts[1].Value" }, findings.UnsetPaths());
        Assert.Empty(parts.Decode(octets, "Parts").Findings);
    }

    [Fact]
    public void AsciiString_UnverifiedRuleR10_IsTheCountThenLatin1Octets() {
        var octets = new WireValueBuilder(Model.Type("Tagged"), null).Text("Name", "Hé").Set("Code", 5).Clean();

        Assert.Equal(new OctetWriter().Int32(2).Octet('H').Octet(0xE9).Zeros(2).Int32(5).ToArray(), octets);
        var value = Model.Type("Tagged").Decode(octets).Value;
        Assert.Equal("Hé", value.Find("Name").GetDisplayText());
        Assert.Equal(5, value.Number("Code"));
    }

    [Fact]
    public void UnicodeString_UnverifiedRuleR11_IsTheCodeUnitCountThenUtf16BigEndianWithoutAByteOrderMark() {
        var type = Model.Type("HLAunicodeString");
        var written = "A\U0001F600";

        var octets = new WireValueBuilder(type, null).Text("", written).Clean();

        Assert.Equal(new OctetWriter().Int32(3).Utf16('A', '\uD83D', '\uDE00').ToArray(), octets);
        var result = type.Decode(octets);
        Assert.Empty(result.Findings);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal(written, text);
    }

    [Fact]
    public void EmptyString_IsACountOfZero() {
        var octets = new WireValueBuilder(Model.Type("HLAASCIIstring"), null).Text("", "").Clean();

        Assert.Equal(new byte[4], octets);
    }

    [Fact]
    public void TextIntoACountedCharacterArray_TakesItsLengthAsTheCount() {
        var type = Characters.Type("Name");

        var octets = new WireValueBuilder(type, null).Text("", "Hello").Text("", "Yo").Clean();

        Assert.Equal(new OctetWriter().Int32(2).Latin1("Yo").ToArray(), octets);
        var result = type.Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal("Yo", text);
    }

    [Fact]
    public void TextIntoAnHla13CharacterMember_IsALengthFromBufferArrayOfItsCharacters() {
        var document = Hla13Ship();
        var callsign = WireModel.Create(document).ShipMember(document, "Callsign");

        var octets = new WireValueBuilder(callsign, "Callsign").Text("Callsign", "SEA").Clean();

        Assert.Equal(new OctetWriter().Latin1("SEA").ToArray(), octets);
        var result = callsign.Decode(octets, "Callsign");
        Assert.Empty(result.Findings);
        Assert.Equal(3, result.Value.CountAsWritten);
        Assert.Equal("SEA", result.Value.GetDisplayText());
    }

    [Fact]
    public void TextIntoAFixedArrayOfTwoOctetCharacters_IsUtf16BigEndianPaddedWithNuls() {
        var type = Characters.Type("Wide");

        var octets = new WireValueBuilder(type, null).Text("", "A\U0001F600").Clean();

        Assert.Equal(new OctetWriter().Utf16('A', '\uD83D', '\uDE00', '\0').ToArray(), octets);
        Assert.Empty(type.Decode(octets).Findings);
    }

    [Fact]
    public void LoneSurrogateIntoAFixedArrayOfTwoOctetCharacters_IsWire5004() {
        // Not theory data: xUnit passes strings through UTF-8, which replaces a lone surrogate.
        foreach (var text in new[] { "\uD83D", "A\uDE00", "\uDE00\uD83D" }) {
            var builder = new WireValueBuilder(Characters.Type("Wide"), null);

            var error = Fails(builder.TrySetText("", text, out var finding), finding, WireFindingKind.TextNotEncodable);

            Assert.Equal("", error.FieldPath);
        }
    }

    [Fact]
    public void NoDataAlternative_UnverifiedRuleR9_HasThePaddingAfterTheDiscriminantWritten() {
        var octets = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Off").Clean();

        Assert.Equal(new OctetWriter().Octet(0).Zeros(7).ToArray(), octets);
        var result = Model.Type("Setting").Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal("Off", result.Value.Alternative!.Name);
    }

    [Fact]
    public void NoDataOtherAlternative_UnverifiedRuleR9_IsChosenByAnUnclaimedEnumerator() {
        var movement = Model.Type("Movement");

        var octets = new WireValueBuilder(movement, "Ferry").Choose("Ferry", "Unknown").Clean();

        Assert.Equal(new byte[8], octets);
        Assert.True(movement.Decode(octets, "Ferry").Value.Alternative!.IsOther);
    }

    [Fact]
    public void NoDataAlternative_FollowedByAField_KeepsTheFieldAfterThePadding() {
        var octets = new WireValueBuilder(Model.Type("SettingThenOctet"), null).Choose("S", "Off").Set("Tail", 9).Clean();

        Assert.Equal(new OctetWriter().Octet(0).Zeros(7).Octet(9).ToArray(), octets);
        Assert.Empty(Model.Type("SettingThenOctet").Decode(octets).Findings);
    }

    /// <summary>One alternative has no layout; elements of the other are set one after another all the same.</summary>
    [Fact]
    public void ListOfVariantsWithAnUnresolvedAlternative_TakesEveryElementByPath() {
        var moorings = Ieee1516(PathFixtures.MooringTypes()).Type("Moorings");

        var octets = new WireValueBuilder(moorings, "M")
            .Choose("M[0]", "Rope").Set("M[0].Rope", 1.5)
            .Choose("M[1]", "Rope").Set("M[1].Rope", 2.5)
            .Clean();

        Assert.Equal(new OctetWriter().Octet(1).Zeros(3).Float32(1.5f).Octet(1).Zeros(3).Float32(2.5f).ToArray(), octets);
        var result = moorings.Decode(octets, "M");
        Assert.Empty(result.Findings);
        Assert.Equal(2.5, result.Value.Number("M[1].Rope"));
    }

    [Fact]
    public void ItemAfterAnUnresolvedPayload_IsSetAndTheVariantIsWrittenFromItsOctetsOrReported() {
        var berth = Ieee1516(PathFixtures.MooringTypes()).Type("Berth");

        var octets = new WireValueBuilder(berth, null).Octets("Line", 2, 0, 0, 0, 7, 8).Set("After", 9).Clean();
        new WireValueBuilder(berth, null).Choose("Line", "Chain").Set("After", 9).Build(out var findings);

        Assert.Equal("02000000070809", Hex(octets));
        Assert.Equal(WireFindingKind.TypeNotEncodable, Assert.Single(findings).Kind);
    }

    [Fact]
    public void ScalarPayload_UnverifiedRuleR9_IsSetByTheChosenEnumeratorName() {
        var octets = new WireValueBuilder(Model.Type("Setting"), "Setting").Choose("Setting", "Level").Set("Setting.Level", 300).Clean();

        Assert.Equal(new OctetWriter().Octet(1).Zeros(7).Int16(300).ToArray(), octets);
        Assert.Equal(300, Model.Type("Setting").Decode(octets, "Setting").Value.Number("Setting.Level"));
    }

    [Fact]
    public void IntegerDiscriminant_UnverifiedRuleR9_IsWrittenFromTheChosenValue() {
        var octets = new WireValueBuilder(Model.Type("Coded"), null).Choose("", "1").Set("1", -5).Clean();

        Assert.Equal(new OctetWriter().Int16(1).Zeros(2).Int16(-5).ToArray(), octets);
        Assert.Empty(Model.Type("Coded").Decode(octets).Findings);
    }

    [Fact]
    public void IntegerDiscriminant_OtherAlternative_IsChosenByAnUnclaimedValue() {
        var octets = new WireValueBuilder(Model.Type("Coded"), null).Choose("", "40").Set("40", 2.5).Clean();

        Assert.Equal(new OctetWriter().Int16(40).Zeros(2).Float32(2.5f).ToArray(), octets);
        Assert.True(Model.Type("Coded").Decode(octets).Value.Alternative!.IsOther);
    }

    [Fact]
    public void ArrayOfVariants_EachElementTakesItsOwnChoice() {
        var octets = new WireValueBuilder(Model.Type("TwoSettings"), null)
            .Choose("[0]", "Rate").Set("[0].Rate", 1.0)
            .Choose("[1]", "Off")
            .Clean();

        Assert.Equal(new OctetWriter().Octet(2).Zeros(7).Float64(1.0).Octet(0).Zeros(7).ToArray(), octets);
        Assert.Empty(Model.Type("TwoSettings").Decode(octets).Findings);
    }

    [Fact]
    public void ChoosingAnotherAlternative_DropsThePayloadSetForThePreviousOne() {
        var builder = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Level").Set("Level", 5).Choose("", "Rate");

        var octets = builder.Build(out var findings);

        Assert.Equal(new OctetWriter().Octet(2).Zeros(15).ToArray(), octets);
        Assert.Equal(new[] { "Rate" }, findings.UnsetPaths());
    }

    [Fact]
    public void ChoosingTheSameAlternativeAgain_ReplacesItsPayload() {
        var octets = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Level").Set("Level", 5).Choose("", "Level").Build(out var findings);

        Assert.Equal(new OctetWriter().Octet(1).Zeros(7).Int16(0).ToArray(), octets);
        Assert.Equal(new[] { "Level" }, findings.UnsetPaths());
    }

    [Fact]
    public void DiscriminantSetByPath_IsWrittenInsteadOfTheChoice_ForNegativeTests() {
        var builder = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Level").Set("Level", 5).Enumerator("Mode", "Spare");

        var octets = builder.Build(out var findings);

        Assert.Equal(new OctetWriter().Octet(3).Zeros(7).Int16(5).ToArray(), octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal("Mode", finding.FieldPath);
        Assert.Equal("3", finding.Actual);
        Assert.Contains(Model.Type("Setting").Decode(octets).Findings, decoded => decoded.Kind == WireFindingKind.NoMatchingAlternative);
    }

    [Fact]
    public void DiscriminantSetByPathToAnotherAlternative_IsWire5001_SoTheRoundTripGuaranteeHolds() {
        var builder = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Level").Set("Level", 5).Enumerator("Mode", "Rate");

        var octets = builder.Build(out var findings);

        Assert.Equal(new OctetWriter().Octet(2).Zeros(7).Int16(5).ToArray(), octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal("Mode", finding.FieldPath);
        Assert.Equal(0, finding.Offset);
        Assert.Equal(1, finding.Length);
        Assert.NotEmpty(Model.Type("Setting").Decode(octets).Findings);
    }

    [Fact]
    public void DiscriminantSetByPathToAnEnumeratorOfTheChosenAlternative_IsNoFinding() {
        var octets = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Level").Set("Level", 5).Enumerator("Mode", "Level").Clean();

        Assert.Equal(new OctetWriter().Octet(1).Zeros(7).Int16(5).ToArray(), octets);
        Assert.Empty(Model.Type("Setting").Decode(octets).Findings);
    }

    [Fact]
    public void ChoosingAgain_WritesTheChoiceInsteadOfADiscriminantSetByPath() {
        var octets = new WireValueBuilder(Model.Type("Setting"), null).Choose("", "Off").Set("Mode", 3).Choose("", "Off").Clean();

        Assert.Equal(new byte[8], octets);
    }

    [Fact]
    public void VariantWithoutAChoice_IsWire4006AndLeftOut() {
        var octets = new WireValueBuilder(Model.Type("OctetThenSetting"), null).Set("Head", 1).Build(out var findings);

        Assert.Equal(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }, octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.VariantChoiceRequired, finding.Kind);
        Assert.Equal("S", finding.FieldPath);
        Assert.Equal(new[] { "Off", "Level", "Rate" }, finding.Choices);
    }

    [Fact]
    public void ChoiceSelectingNoAlternative_IsWire4007AndLeftOut() {
        var octets = new WireValueBuilder(Paths.Type("Signal"), "M", PathFixtures.Choose("M=Bell")).Build(out var findings);

        Assert.Empty(octets);
        Assert.Equal(WireFindingKind.UnknownAlternative, Assert.Single(findings).Kind);
    }

    [Fact]
    public void UnsetLeaves_AreZerosWithOneValueNotSetEach() {
        var octets = new WireValueBuilder(Model.Type("Pair"), null).Build(out var findings);

        Assert.Equal(new byte[5], octets);
        Assert.Equal(new[] { "Number", "Flag" }, findings.UnsetPaths());
        Assert.Equal(new int?[] { 0, 4 }, findings.Select(finding => finding.Offset));
        Assert.Equal(new int?[] { 4, 1 }, findings.Select(finding => finding.Length));
    }

    [Fact]
    public void UnsetFixedArray_IsOneValueNotSetPerElement() {
        var octets = new WireValueBuilder(Model.Type("HullText"), "HullText").Build(out var findings);

        Assert.Equal(new byte[11], octets);
        Assert.Equal(Enumerable.Range(0, 11).Select(index => $"HullText[{index}]"), findings.UnsetPaths());
        Assert.Equal(Enumerable.Range(0, 11).Select(index => (int?)index), findings.Select(finding => finding.Offset));
    }

    [Fact]
    public void UnsetTokens_HaveNothingWrittenAndNoFinding() {
        var octets = new WireValueBuilder(Model.Type("Tokens"), null).Count("", 2).Clean();

        Assert.Equal(new OctetWriter().Int32(2).ToArray(), octets);
    }

    [Fact]
    public void UnresolvedPart_WithoutOctets_IsWire5007AndLeftOut() {
        var octets = new WireValueBuilder(Model.Type("Broken"), null).Set("A", 1).Build(out var findings);

        Assert.Equal(new byte[] { 1, 0 }, octets);
        Assert.Equal(new[] { WireFindingKind.TypeNotEncodable, WireFindingKind.ValueNotSet }, findings.Select(finding => finding.Kind));
        var notEncodable = findings[0];
        Assert.Equal(DiagnosticSeverity.Error, notEncodable.Severity);
        Assert.Equal("B", notEncodable.FieldPath);
        Assert.Equal(1, notEncodable.Offset);
        Assert.Equal(0, notEncodable.Length);
    }

    [Fact]
    public void UnresolvedPart_WithOctetsSet_TakesAnyLength() {
        var octets = new WireValueBuilder(Model.Type("Broken"), null).Set("A", 1).Octets("B", 7, 8, 9).Build(out var findings);

        Assert.Equal(new byte[] { 1, 7, 8, 9, 0 }, octets);
        Assert.Equal(new[] { "C" }, findings.UnsetPaths());
    }

    [Fact]
    public void RawOctets_ForAWholeRecord_AreWrittenAsTheyAre() {
        var octets = new WireValueBuilder(Model.Type("Pair"), null).Set("Number", 4).Octets("", 1, 2, 3, 4, 5).Clean();

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, octets);
    }

    [Fact]
    public void FieldSetAfterRawOctets_ReplacesThem() {
        var octets = new WireValueBuilder(Model.Type("Pair"), null).Octets("", 1, 2, 3, 4, 5).Set("Flag", 9).Build(out var findings);

        Assert.Equal(new byte[] { 0, 0, 0, 0, 9 }, octets);
        Assert.Equal(new[] { "Number" }, findings.UnsetPaths());
    }

    [Fact]
    public void RawOctets_ForAVariableSizeLocation_TakeAnyLength() {
        var octets = new WireValueBuilder(Model.Type("Tagged"), null).Octets("Name", 0, 0, 0, 1, 0x41).Set("Code", 2).Clean();

        Assert.Equal(new OctetWriter().Int32(1).Octet(0x41).Zeros(3).Int32(2).ToArray(), octets);
        Assert.Empty(Model.Type("Tagged").Decode(octets).Findings);
    }

    [Fact]
    public void TrySetBytes_CopiesTheArray() {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var builder = new WireValueBuilder(Model.Type("HLAinteger32BE"), null).Octets("", bytes);

        bytes[0] = 9;

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, builder.Clean());
    }

    [Fact]
    public void ToBytes_MayBeCalledAgainAndGivesAFreshEqualArray() {
        var builder = new WireValueBuilder(Model.Type("Padded"), null).Set("A", 1).Set("B", 2);

        var first = builder.ToBytes(null);
        var second = builder.ToBytes(null);

        Assert.Equal(first, second);
        Assert.NotSame(first, second);
    }

    [Fact]
    public void ToBytes_KeepsFindingsAlreadyInTheCollection() {
        var findings = new System.Collections.Generic.List<WireFinding>();
        var builder = new WireValueBuilder(Model.Type("Pair"), null);

        builder.ToBytes(findings);
        builder.ToBytes(findings);

        Assert.Equal(4, findings.Count);
    }

    [Fact]
    public void FieldsAfterAVariableSizeField_AreSetEvenThoughTheirOffsetDependsOnTheData() {
        var octets = new WireValueBuilder(Model.Type("SamplesThenOctet"), null).Set("Arr[0]", 1.0).Set("Tail", 3).Clean();

        Assert.Equal(new OctetWriter().Int32(1).Zeros(4).Float64(1.0).Octet(3).ToArray(), octets);
        Assert.Empty(Model.Type("SamplesThenOctet").Decode(octets).Findings);
    }
}
