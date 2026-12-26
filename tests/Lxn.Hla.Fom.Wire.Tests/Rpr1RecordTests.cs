using System;
#if NET
using System.Collections.Generic;
#endif
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Records of RPR FOM 1.0 in which one field gives the count or length of another (notes 5, 46 and 47),
/// cardinalities that name a count field, and optional members. Every expected octet is worked out by hand.
/// </summary>
public class Rpr1RecordTests {
    private const string ObjectIds = "RTIObjectIdArrayStruct";
    private const string Datum = "VariableDatumStruct";
    private const string DatumSet = "VariableDatumSetStruct";
    private const string Pair = "AttributePairStruct";
    private const string PairSet = "AttributeValueSetStruct";
    private const string EntityId = "Entity_Identification";
    private const string EntityType = "Entity_Type";

    private static readonly WireModel Model = WireModel.Create(Rpr1Document());

    /// <summary>
    /// The RPR FOM 1.0 records, <c>Tides</c>, a list of doubles counted after listed padding, and
    /// <c>Masthead</c>, a record that ends in a list of antenna patterns.
    /// </summary>
    public static FomDocument Rpr1Document() => Document(FomStandard.Hla13, Rpr1Types());

    // ------------------------------------------------------------- layout

    [Theory]
    [InlineData(ObjectIds, "{u16be,sz[=0z]}", 2)]
    [InlineData(Datum, "{e(u32be),u32be,x8[=1b],x8[pad8]}", 8)]
    [InlineData(DatumSet, "{u32be,{e(u32be),u32be,x8[=1b],x8[pad8]}[=0]}", 4)]
    [InlineData(Pair, "{u32be*2,x8[=1]}", 8)]
    [InlineData(PairSet, "{u32be,{u32be*2,x8[=1]}[~=0]}", 4)]
    [InlineData("Tides", "{u32be,x8[4],f64be[=0]}", 8)]
    public void Record_IsLaidOutByItsLengthField(string name, string signature, int minimumSize) {
        var record = Model.Type<WireRecordType>(name);

        Assert.Empty(Model.Findings);
        Assert.True(record.IsResolved);
        Assert.Equal(signature, record.Signature);
        Assert.Equal(minimumSize, record.MinimumSize);
        Assert.Null(record.FixedSize);
        Assert.Equal(WireAssumptions.RprEncoding | WireAssumptions.Hla13ExactPacking, record.Assumptions & (WireAssumptions.RprEncoding | WireAssumptions.Hla13ExactPacking));
    }

    [Fact]
    public void ObjectIdList_IsAnArrayOfStringsWithItsOwnLayout() {
        var list = Assert.IsType<WireArrayType>(Model.Type<WireRecordType>(ObjectIds).Fields[1].Type);

        Assert.Equal(WireArrayLayout.NullTerminatedList, list.Layout);
        Assert.Equal("RTIObjectIdStruct[]", list.Name);
        Assert.Equal("sz[z]", list.Signature);
        Assert.Same(Model.Type("RTIObjectIdStruct"), list.ElementType);
        Assert.Equal(1, list.GetEncodedSize(0));
        Assert.Null(list.GetEncodedSize(1));
    }

    // ------------------------------------------------------------- object ID lists (note 5)

    [Fact]
    public void ObjectIds_ArePackedAndClosedByOneMoreNull() {
        var type = Model.Type(ObjectIds);
        var expected = new OctetWriter().Int16(6).Latin1("A").Octet(0).Latin1("BC").Octet(0).Octet(0);

        type.AssertBothWays(Builder(ObjectIds).Text("ID[0]", "A").Text("ID[1]", "BC"), expected);

        var ids = type.Decode(expected.ToArray(), "L").Value.Find("L.ID");
        Assert.Equal(2, ids.CountAsWritten);
        Assert.Equal(6, ids.Length);
        Assert.Equal(new[] { 2, 4 }, ids.Children.Select(id => id.Offset));
        Assert.True(ids.Children[1].TryGetText(out var text));
        Assert.Equal("BC", text);
        Assert.Equal(8, type.EncodedSize("L", WireChoices.Empty.WithCount("L.ID", 2).WithCount("L.ID[0]", 1).WithCount("L.ID[1]", 2)));
        Assert.Equal(2, type.Resolve("L", "L.ID[0]").Offset);
    }

    [Fact]
    public void ObjectIds_NoneIsOneNull() {
        Model.Type(ObjectIds).AssertBothWays(Builder(ObjectIds).Count("ID", 0), new OctetWriter().Int16(1).Octet(0));
        Assert.Equal(3, Model.Type(ObjectIds).EncodedSize(null, WireChoices.Empty.WithCount("ID", 0)));

        Assert.Equal(new byte[] { 0, 1, 0 }, Builder(ObjectIds).Build(out var findings));
        Assert.Equal(new[] { "ID" }, findings.UnsetPaths());
    }

    [Theory]
    [InlineData("FFFF 41 00 00", WireFindingKind.TooShort, 2, 65535)]
    [InlineData("0002 41", WireFindingKind.TooShort, 2, 2)]
    [InlineData("0001", WireFindingKind.TooShort, 2, 1)]
    [InlineData("0000", WireFindingKind.StringNotTerminated, 2, 0)]
    [InlineData("0002 41 00", WireFindingKind.StringNotTerminated, 4, 0)]
    [InlineData("0002 41 42", WireFindingKind.PayloadSizeMismatch, 3, 1)]
    [InlineData("0001 41", WireFindingKind.PayloadSizeMismatch, 2, 1)]
    [InlineData("0002 00 00", WireFindingKind.PayloadSizeMismatch, 2, 1)]
    [InlineData("0005 41 00 00 42 00", WireFindingKind.PayloadSizeMismatch, 4, 1)]
    public void ObjectIds_WhoseLengthDoesNotFit(string octets, WireFindingKind kind, int offset, int length) {
        Model.Type(ObjectIds).Decode(Octets(octets), "L").Single(kind).AssertAt(offset, length, "L.ID");
    }

    [Fact]
    public void ObjectIds_BeforeABadNull_AreKept() {
        var ids = Model.Type(ObjectIds).Decode(Octets("0005 41 00 00 42 00"), "L").Value.Find("L.ID");

        Assert.Equal(1, ids.CountAsWritten);
        Assert.Equal(2, ids.Children.Count);
        Assert.True(ids.Children[1].IsOpaque);
        Assert.Equal(3, ids.Children[1].Length);
    }

    /// <summary>A missing closing NULL has a known end, so what follows the list is still read.</summary>
    [Theory]
    [InlineData("0000 0007", 0)]
    [InlineData("0002 41 00 0007", 1)]
    [InlineData("0003 41 00 00 0007", 1)]
    public void AfterObjectIds_TheRecordGoesOn(string octets, int count) {
        var model = Hla13(Rpr1Types(ComplexType("TowOrder", Component("Tugs", ObjectIds, "1"), Component("Lines", "short", "1"))));

        var result = model.Type("TowOrder").Decode(Octets(octets), "O");

        Assert.DoesNotContain(result.Findings, finding => finding.Severity == DiagnosticSeverity.Error);
        Assert.Equal(count, result.Value.Find("O.Tugs.ID").CountAsWritten);
        Assert.Equal(7, result.Value.Number("O.Lines"));
    }

    [Fact]
    public void ObjectIdListOnItsOwn_TakesTheRestOfTheValue() {
        var list = Model.Type<WireRecordType>(ObjectIds).Fields[1].Type;

        var result = list.Decode(Octets("41 00 42 00 00"), "L");

        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Value.CountAsWritten);
        list.Decode(Array.Empty<byte>(), "L").Single(WireFindingKind.StringNotTerminated).AssertAt(0, 0, "L");
    }

    [Fact]
    public void AnEmptyObjectId_CannotBeWrittenIntoAList() {
        var octets = Builder(ObjectIds).Text("ID[0]", "A").Text("ID[1]", "").Build(out var findings);

        Assert.Equal(Octets("0004 41 00 00 00"), octets);
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.TextNotEncodable, finding.Kind);
        finding.AssertAt(4, 1, "ID[1]");

        Builder(ObjectIds).Count("ID", 1).Build(out findings);
        Assert.Equal(new[] { WireFindingKind.ValueNotSet, WireFindingKind.TextNotEncodable }, findings.Select(item => item.Kind));
    }

    [Fact]
    public void ObjectIdLength_IsWrittenUpToItsLargestValue() {
        // The text, its NULL and the closing NULL.
        var octets = Builder(ObjectIds).Text("ID[0]", new string('A', 65533)).Clean();
        Assert.Equal(new byte[] { 0xFF, 0xFF }, octets.Take(2));
        Assert.Empty(Model.Type(ObjectIds).Decode(octets).Findings);

        octets = Builder(ObjectIds).Text("ID[0]", new string('A', 65534)).Build(out var findings);
        Assert.Equal(new byte[] { 0, 0 }, octets.Take(2));
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        finding.AssertAt(0, 2, "Length");
    }

    [Fact]
    public void ObjectIdLength_ComesFromRawOctetsOrMustAgree() {
        Assert.Equal(Octets("0003 41 00 00"), Builder(ObjectIds).Octets("ID", 0x41, 0, 0).Clean());
        Assert.Equal(Octets("0003 41 00 00"), Builder(ObjectIds).Text("ID[0]", "A").Set("Length", 3).Clean());

        Assert.Equal(Octets("0001 41 00 00"), Builder(ObjectIds).Text("ID[0]", "A").Set("Length", 1).Build(out var findings));
        var finding = Assert.Single(findings);
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal("3", finding.Expected);
    }

    [Fact]
    public void AHugeChosenCountOfObjectIds_IsRefusedAtOnce() {
        var octets = Builder(ObjectIds).Count("ID", int.MaxValue).Build(out var findings);

        Assert.Empty(octets);
        Assert.All(findings, finding => Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind));
    }

    // ------------------------------------------------------------- variable datums (notes 46 and 47)

    [Theory]
    [InlineData(24, "010203", 5)]
    [InlineData(13, "0102", 6)]
    [InlineData(1, "80", 7)]
    [InlineData(64, "0102030405060708", 0)]
    [InlineData(65, "010203040506070880", 7)]
    [InlineData(0, "", 0)]
    public void Datum_LengthIsInBitsAndPaddingFillsSixtyFour(int bits, string value, int padding) {
        var expected = new OctetWriter().Int32(10000).Int32(bits).Octets(Octets(value)).Zeros(padding);

        Model.Type(Datum).AssertBothWays(Builder(Datum).Enumerator("DatumID", EntityId).Octets("DatumValue", Octets(value)).Set("DatumLength", bits), expected);

        var result = Model.Type(Datum).Decode(expected.ToArray(), "D");
        Assert.Equal(Octets(value), result.Value.Find("D.DatumValue").GetBytes());
        Assert.Equal(padding, result.Value.Find("D.Padding").Length);
        Assert.Equal(expected.ToArray().Length, Model.Type(Datum).EncodedSize("D", WireChoices.Empty.WithCount("D.DatumValue", Octets(value).Length)));
    }

    [Fact]
    public void DatumLength_IsWrittenInBitsFromTheValue() {
        var expected = new OctetWriter().Int32(10000).Int32(24).Octets(1, 2, 3).Zeros(5).ToArray();

        Assert.Equal(expected, Builder(Datum).Enumerator("DatumID", EntityId).Octets("DatumValue", 1, 2, 3).Clean());
        Assert.Equal(expected, Builder(Datum).Enumerator("DatumID", EntityId).Set("DatumValue[0]", 1).Set("DatumValue[1]", 2).Set("DatumValue[2]", 3).Clean());
    }

    [Theory]
    [InlineData(16, false)]
    [InlineData(17, true)]
    [InlineData(24, true)]
    [InlineData(25, false)]
    public void DatumLength_SetByPath_MustTakeTheOctetsOfTheValue(int bits, bool agrees) {
        Builder(Datum).Enumerator("DatumID", EntityId).Octets("DatumValue", 1, 2, 3).Set("DatumLength", bits).Build(out var findings);

        Assert.Equal(agrees, findings.Count == 0);
        Assert.All(findings, finding => Assert.Equal((WireFindingKind.ValueOutOfRange, "DatumLength", "24"), (finding.Kind, finding.FieldPath, finding.Expected)));
    }

    /// <summary>The second datum starts at 20, no multiple of 8: its padding counts from its own value.</summary>
    [Fact]
    public void DatumSet_PadsEachDatumFromItsOwnValue() {
        var type = Model.Type(DatumSet);
        var expected = new OctetWriter().Int32(2).Int32(10000).Int32(24).Octets(1, 2, 3).Zeros(5).Int32(11000).Int32(8).Octet(9).Zeros(7);

        type.AssertBothWays(
            Builder(DatumSet)
                .Enumerator("VariableDatums[0].DatumID", EntityId).Octets("VariableDatums[0].DatumValue", 1, 2, 3)
                .Enumerator("VariableDatums[1].DatumID", EntityType).Octets("VariableDatums[1].DatumValue", 9),
            expected);

        var value = type.Decode(expected.ToArray(), "S").Value;
        Assert.Equal(12, value.Find("S.VariableDatums[0].DatumValue").Offset);
        Assert.Equal(20, value.Find("S.VariableDatums[1]").Offset);
        Assert.Equal(new byte[] { 9 }, value.Find("S.VariableDatums[1].DatumValue").GetBytes());
        var choices = WireChoices.Empty.WithCount("S.VariableDatums", 2).WithCount("S.VariableDatums[0].DatumValue", 3).WithCount("S.VariableDatums[1].DatumValue", 1);
        Assert.Equal(36, type.EncodedSize("S", choices));
    }

    [Theory]
    [InlineData("00002710 FFFFFFFF 01", WireFindingKind.CountExceedsRemaining, 8, 1, "D.DatumValue")]
    [InlineData("00002710 00000009 01", WireFindingKind.CountExceedsRemaining, 8, 1, "D.DatumValue")]
    [InlineData("00002710 0000", WireFindingKind.TooShort, 4, 4, "D.DatumLength")]
    [InlineData("00002710 00000008 01 0000", WireFindingKind.PaddingAbsent, 11, 5, "D.Padding")]
    [InlineData("00002710 00000008 01 00000000000009", WireFindingKind.NonZeroPadding, 9, 7, "D.Padding")]
    public void Datum_ThatIsCutOffOrBadlyPadded(string octets, WireFindingKind kind, int offset, int length, string path) {
        Model.Type(Datum).Decode(Octets(octets), "D").Single(kind).AssertAt(offset, length, path);
    }

    [Fact]
    public void DatumSet_WithAPaddingCutOffBeforeAnotherDatum_IsTooShort() {
        Model.Type(DatumSet).Decode(Octets("00000002 00002710 00000048 010203040506070809"), "S")
            .Single(WireFindingKind.TooShort).AssertAt(21, 15, "S.VariableDatums[1]");
    }

    [Theory]
    [InlineData("00000000", WireFindingKind.CountOutsideCardinality, 0)]
    [InlineData("FFFFFFFF 00002710 00000000", WireFindingKind.CountExceedsRemaining, 8)]
    public void DatumSet_WhoseCountIsOff(string octets, WireFindingKind kind, int length) {
        Model.Type(DatumSet).Decode(Octets(octets), "S").Single(kind).AssertAt(4, length, "S.VariableDatums");
    }

    // ------------------------------------------------------------- attribute pairs

    [Fact]
    public void AttributePairs_FollowOneAnotherAtOddOffsets() {
        var type = Model.Type(PairSet);
        var expected = new OctetWriter().Int32(2).Int32(7).Int32(1).Octet(0xAA).Int32(8).Int32(2).Octets(0xBB, 0xCC);

        type.AssertBothWays(
            Builder(PairSet)
                .Set("AttributePairs[0].AttributeHandle", 7).Octets("AttributePairs[0].Value", 0xAA)
                .Set("AttributePairs[1].AttributeHandle", 8).Octets("AttributePairs[1].Value", 0xBB, 0xCC),
            expected);

        var value = type.Decode(expected.ToArray(), "A").Value;
        Assert.Equal(13, value.Find("A.AttributePairs[1]").Offset);
        Assert.Equal(new byte[] { 0xBB, 0xCC }, value.Find("A.AttributePairs[1].Value").GetBytes());
        var choices = WireChoices.Empty.WithCount("AttributePairs", 2).WithCount("AttributePairs[0].Value", 1).WithCount("AttributePairs[1].Value", 2);
        Assert.Equal(23, type.EncodedSize(null, choices));
        Model.Type(Pair).AssertBothWays(Builder(Pair).Set("AttributeHandle", 1).Count("Value", 0), new OctetWriter().Int32(1).Int32(0));
    }

    [Theory]
    [InlineData("00000001 FFFFFFFF 01")]
    [InlineData("00000001 00000002 01")]
    public void AttributeValue_LongerThanRemains_StopsBeforeIt(string octets) {
        Model.Type(Pair).Decode(Octets(octets), "P").Single(WireFindingKind.CountExceedsRemaining).AssertAt(8, 1, "P.Value");
    }

    [Fact]
    public void AttributeValue_OfMoreItemsThanAWalkVisits_IsNotDecoded() {
        const int Length = 1_048_577;

        Model.Type(Pair).Decode(new OctetWriter().Int32(1).Int32(Length).Zeros(Length).ToArray(), "P").Single(WireFindingKind.LimitExceeded).AssertAt(8, Length, "P.Value");
    }

    // ------------------------------------------------------------- cardinalities that name their count

    [Fact]
    public void NamedCount_GivesTheElementsAfterListedPadding() {
        Model.Type("Tides").AssertBothWays(Builder("Tides").Octets("Padding", 0, 0, 0, 0).Set("Levels[0]", 1.5).Set("Levels[1]", 2.5), new OctetWriter().Int32(2).Zeros(4).Float64(1.5).Float64(2.5));
        Model.Type("Tides").AssertBothWays(Builder("Tides").Octets("Padding", 0, 0, 0, 0).Count("Levels", 0), new OctetWriter().Int32(0).Zeros(4));
        Model.Type("Tides").Decode(new OctetWriter().Int32(2).Zeros(4).Float64(1).ToArray(), "T").Single(WireFindingKind.CountExceedsRemaining).AssertAt(8, 8, "T.Levels");
    }

    [Theory]
    [InlineData("0+(Size)", "[=0]")]
    [InlineData(" 1+  ( size ) ", "[=0]")]
    public void NamedCount_IsReadWithAnySpacing(string cardinality, string brackets) {
        var model = Hla13(ComplexType("Tides", Component("Size", "unsigned short", "1"), Component("Levels", "short", cardinality), Component("Mark", "octet", "1")));

        Assert.Empty(model.Findings);
        Assert.Equal("{u16be,i16be" + brackets + ",x8}", model.Type("Tides").Signature);
    }

    [Theory]
    [InlineData("1+ (Later)")]
    [InlineData("1+ (Signed)")]
    [InlineData("0+ (Missing)")]
    [InlineData("0+ (Used)")]
    [InlineData("0+ (Levels)")]
    [InlineData("0+ (Shifted)")]
    [InlineData("2+ (Size)")]
    [InlineData("0+ (Size, Used)")]
    [InlineData("0+ ()")]
    public void NamedCount_ThatIsNoEarlierUnsignedCount_LeavesTheRecordUnresolved(string cardinality) {
        var model = Hla13(ComplexType(
            "Tides",
            Component("Size", "unsigned short", "1"),
            Component("Signed", "short", "1"),
            Component("Used", "unsigned short", "1"),
            Component("Heights", "short", "0+ (Used)"),
            Component("Shifted", "unsigned short", "1"),
            Component("Levels", "short", cardinality),
            Component("Later", "unsigned short", "1")));

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Tides");
        Assert.Equal("Levels", finding.FieldPath);
        Assert.Contains("Wire does not support", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0+ (Used)")]
    [InlineData("0+ (Shifted)")]
    public void NamedCount_ThatWireCannotUse_SaysWhatACountMustBe(string cardinality) {
        var model = Hla13(ComplexType(
            "Tides",
            Component("Used", "unsigned short", "1"),
            Component("Heights", "short", "0+ (Used)"),
            Component("Shifted", "unsigned short", "1"),
            Component("Levels", "short", cardinality)));

        Assert.Contains(
            "which is not an earlier unsigned field of at most 4 octets, at a fixed offset and counting no other list; Wire does not support that",
            model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Tides").Message,
            StringComparison.Ordinal);
    }

    /// <summary>Even as the last field, a list whose named count cannot be used is not read to the end of the value.</summary>
    [Fact]
    public void NamedCount_InAnotherRecord_IsNotReplacedByTheTailRule() {
        var model = Hla13(ComplexType("Tides", Component("Levels", "short", "1+ (NumberOfLevels)")));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Tides");
    }

    // ------------------------------------------------------------- optional members

    [Fact]
    public void OptionalMember_IsAbsentOrOneValue() {
        var set = OptionalMember(DatumSet);

        Assert.Equal(WireArrayLayout.LengthFromBuffer, set.Layout);
        Assert.Equal((0, 1), (set.Cardinality.Minimum, set.Cardinality.Maximum));
        var absent = set.Decode(Array.Empty<byte>(), "V");
        Assert.Empty(absent.Findings);
        Assert.Equal(0, absent.Value.CountAsWritten);
        Assert.Equal(0, set.EncodedSize("V", WireChoices.Empty.WithCount("V", 0)));

        set.AssertBothWays(new WireValueBuilder(set, "V").Count("V", 0), new OctetWriter());
        set.AssertBothWays(
            new WireValueBuilder(set, "V").Enumerator("V[0].VariableDatums[0].DatumID", EntityType).Octets("V[0].VariableDatums[0].DatumValue"),
            new OctetWriter().Int32(1).Int32(11000).Int32(0));
        Assert.False(set.TryResolvePath("V", "V[1]", null, out _, out var error));
        Assert.Equal(WireFindingKind.IndexOutOfRange, error!.Kind);
    }

    /// <summary>Octets after the one value of 8 that do not fill a second.</summary>
    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    public void OptionalMember_WithPartOfASecondValue_IsAPartialElement(int length) {
        OptionalMember("Berth").Decode(new byte[length], "V").Single(WireFindingKind.PartialElement).AssertAt(8, length - 8, "V[1]");
    }

    [Fact]
    public void OptionalMember_WithASecondValue_IsAWarning() {
        var finding = OptionalMember("Berth").Decode(new byte[16], "V").Single(WireFindingKind.CountOutsideCardinality);

        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    [Fact]
    public void OptionalComponent_IsLaidOutOnlyAsTheLastField() {
        var model = Hla13(
            ComplexType("Last", Component("Code", "short", "1"), Component("Depth", "float", "0-1")),
            ComplexType("Inside", Component("Depth", "float", "0-1"), Component("Code", "short", "1")));

        Assert.Equal("{i16be,~f32be[*]}", model.Type("Last").Signature);
        Assert.Empty(model.Type("Last").Decode(new byte[2]).Findings);
        Assert.Empty(model.Type("Last").Decode(new byte[6]).Findings);
        model.Type("Last").Decode(new byte[4]).Single(WireFindingKind.PartialElement);
        Assert.Equal("Depth", model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Inside").FieldPath);
    }

    // ------------------------------------------------------------- near misses

    [Fact]
    public void Any_HasNoKnownEncodingAnywhereElse() {
        var model = Hla13(ComplexType("Note", Component("Code", "long", "1"), Component("Data", "any", "1")));

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "any");
        Assert.Contains("Wire does not support it", finding.Message, StringComparison.Ordinal);
        Assert.False(model.Type("Note").IsResolved);
        Ieee1516(Record("Note", "Data:any")).SingleFinding(WireFindingKind.UndefinedDataType, "any");
    }

    [Fact]
    public void Any_DefinedByTheDocument_IsThatType() {
        var model = Hla13(
            Basic("any", "16", "Big"),
            ComplexType(Pair, Component("AttributeHandle", "unsigned long", "1"), Component("ValueLength", "unsigned long", "1"), Component("Value", "any", "1")));

        Assert.Equal(10, model.Type(Pair).FixedSize);
    }

    [Theory]
    [InlineData("DatumLength", "short", "1")]
    [InlineData("DatumLength", "unsigned long", "2")]
    [InlineData("DatumID", "double", "1")]
    [InlineData("Padding", "octet", "4")]
    [InlineData("Padding", "short", "0+")]
    public void Datum_OfAnotherShape_IsNotGuessed(string field, string dataType, string cardinality) {
        var original = Rpr1Types().OfType<FixedRecordDataType>().Single(type => type.Name == Datum);
        var changed = original.Fields.Select(item => Component(item.Name, item.Name == field ? dataType : item.DataType!, item.Name == field ? cardinality : item.Cardinality.Text));
        var model = Hla13(Enumerated("DatumIdentifierEnum32", null, EntityId + "=10000", EntityType + "=11000"), ComplexType(Datum, changed.ToArray()));

        Assert.False(model.Type(Datum).IsResolved);
    }

    [Theory]
    [InlineData("Length", "unsigned long")]
    [InlineData("Size", "unsigned short")]
    public void ObjectIdList_OfAnotherShape_IsNotGuessed(string lengthName, string lengthType) {
        var model = Hla13(
            ComplexType("RTIObjectIdStruct", Component("ID", "string", "1")),
            ComplexType(ObjectIds, Component(lengthName, lengthType, "1"), Component("ID", "RTIObjectIdStruct", "1+ (Length)")));

        Assert.False(model.Type(ObjectIds).IsResolved);
        Assert.False(model.Type("RTIObjectIdStruct").IsResolved);
    }

    [Fact]
    public void ObjectIdList_OfRecordsThatAreNoStrings_IsNotReadAsACountedList() {
        var model = Hla13(
            ComplexType("RTIObjectIdStruct", Component("Site", "short", "1"), Component("Number", "short", "1")),
            ComplexType(ObjectIds, Component("Length", "unsigned short", "1"), Component("ID", "RTIObjectIdStruct", "1+ (Length)")));

        Assert.Equal("ID", model.SingleFinding(WireFindingKind.UnsupportedConstruct, ObjectIds).FieldPath);
    }

    [Theory]
    [InlineData(Datum, 3)]
    [InlineData(ObjectIds, 4)]
    public void Record_CountsTowardsTheNestingLimit(string name, int nesting) {
        var chain = Enumerable.Range(1, 31).Select(level => (FomDataType)ComplexType(
            "N" + level.ToString(CultureInfo.InvariantCulture),
            Component("Inner", level == 1 ? name : "N" + (level - 1).ToString(CultureInfo.InvariantCulture), "1")));
        var model = Hla13(Rpr1Types(chain.ToArray()));

        Assert.True(model.Type("N" + (32 - nesting).ToString(CultureInfo.InvariantCulture)).IsResolved);
        Assert.False(model.Type("N" + (33 - nesting).ToString(CultureInfo.InvariantCulture)).IsResolved);
    }

    // ------------------------------------------------------------- hostile octets and allocation

    [Fact]
    public void RandomOctets_NeverThrow() {
        var random = new Random(20261227);
        foreach (var name in new[] { ObjectIds, Datum, DatumSet, Pair, PairSet, "Tides" }) {
            for (var trial = 0; trial < 300; trial++) {
                var octets = new byte[random.Next(0, 40)];
                for (var index = 0; index < octets.Length; index++) {
                    // Mostly zeros and small numbers, so that lengths often fit.
                    octets[index] = (byte)(random.Next(3) == 0 ? random.Next(256) : random.Next(4) / 3 * random.Next(24));
                }

                Model.Type(name).Decode(octets);
            }
        }
    }

#if NET
    [Theory]
    [InlineData(ObjectIds, "0006 4100 424300 00")]
    [InlineData(DatumSet, "00000002 00002710 00000018 0102030000000000 00002AF8 00000000")]
    [InlineData(PairSet, "00000002 00000007 00000001 AA 00000008 00000002 BBCC")]
    public void Validate_AllocatesNothingOnWellFormedInput(string name, string text) {
        var type = Model.Type(name);
        var octets = Octets(text);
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

    private static WireValueBuilder Builder(string typeName) => new(Model.Type(typeName), null);

    /// <summary>The member type of a <c>0-1</c> parameter of <paramref name="typeName"/>; <c>Berth</c> is 8 octets.</summary>
    private static WireArrayType OptionalMember(string typeName) {
        var attribute = Attribute("V", typeName, "0-1");
        var document = ShipDocument(FomStandard.Hla13, new[] { attribute }, Rpr1Types(ComplexType("Berth", Component("Depth", "double", "1"))));
        return Assert.IsType<WireArrayType>(WireModel.Create(document).MemberType(attribute));
    }

    internal static FomDataType[] Rpr1Types(params FomDataType[] more) => new FomDataType[] {
        ComplexType("RTIObjectIdStruct", Component("ID", "string", "1")),
        ComplexType(ObjectIds, Component("Length", "unsigned short", "1"), Component("ID", "RTIObjectIdStruct", "1+ (Length)")),
        Enumerated("DatumIdentifierEnum32", null, EntityId + "=10000", EntityType + "=11000"),
        ComplexType(
            Datum,
            Component("DatumID", "DatumIdentifierEnum32", "1"),
            Component("DatumLength", "unsigned long", "1"),
            Component("DatumValue", "any", "1"),
            Component("Padding", "octet", "0+")),
        ComplexType(DatumSet, Component("NumberOfVariableDatums", "unsigned long", "1"), Component("VariableDatums", Datum, "1+ (NumberOfVariableDatums)")),
        ComplexType(Pair, Component("AttributeHandle", "unsigned long", "1"), Component("ValueLength", "unsigned long", "1"), Component("Value", "any", "1")),
        ComplexType(PairSet, Component("AttributeSetCount", "unsigned long", "1"), Component("AttributePairs", Pair, "1+ (AttributeSetCount)")),
        ComplexType("Tides", Component("NumberOfLevels", "unsigned long", "1"), Component("Padding", "octet", "4"), Component("Levels", "double", "0+ (NumberOfLevels)")),
        Enumerated("StartMessageEnum8", null, "NotStartOfMessage=0", "StartOfMessage=1"),
        ComplexType(
            "SINCGARSModulationStruct",
            Component("FHNetID", "short", "1"),
            Component("HopSetID", "short", "1"),
            Component("LockoutSetID", "short", "1"),
            Component("StartOfMessage", "StartMessageEnum8", "1"),
            Component("Padding", "octet", "1"),
            Component("FHSynchronizationTimeOffset", "long", "1"),
            Component("TransmissionSecurityKey", "short", "1"),
            Component("ClearChannel", "octet", "1")),
        ComplexType("ModulationStruct", Component("SINCGARModulation", "SINCGARSModulationStruct", "0-1")),
        ComplexType("Masthead", Component("Code", "short", "1"), Component("Patterns", "AntennaPatternStruct", "0+")),
    }.Concat(ExactPackingTests.AntennaTypes("OmniDirectional=0", "Beam=1", "SphericalHarmonic=2")).Concat(more).ToArray();

    /// <summary>Octets from hexadecimal digits; spaces are ignored.</summary>
    internal static byte[] Octets(string text) {
        var digits = text.Replace(" ", "");
        return Enumerable.Range(0, digits.Length / 2).Select(index => Convert.ToByte(digits.Substring(2 * index, 2), 16)).ToArray();
    }
}
