using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.RprEncodingFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The RPR FOM encodings (docs/wire-design.md, "HLA 1.3 and RPR conventions"): null-terminated strings,
/// padding to a boundary, lengthless ranges and count notes, in IEEE 1516 form.
/// </summary>
public class RprEncodingTests {
    private static readonly WireModel Model = WireModel.Create(Ieee1516Document());

    // ------------------------------------------------------------- null-terminated strings

    [Fact]
    public void NullTerminated_IsAStringOfNoCountWithATerminator() {
        var id = Model.Type<WireStringType>("RTIobjectId");

        Assert.Empty(Model.Findings);
        Assert.Equal(WireArrayLayout.NullTerminated, id.Layout);
        Assert.Equal(WireTextEncoding.Latin1, id.TextEncoding);
        Assert.Null(id.FixedSize);
        Assert.Equal(1, id.MinimumSize);
        Assert.Equal(1, id.Boundary);
        Assert.Equal(0, id.FirstElementOffset);
        Assert.Equal("sz", id.Signature);
        Assert.Equal(WireAssumptions.InterpretationFromName | WireAssumptions.RprEncoding, id.Assumptions);
        Assert.Equal(1, id.GetEncodedSize(0));
        Assert.Equal(4, id.GetEncodedSize(3));
    }

    [Theory]
    [InlineData(new byte[] { 0x41, 0x42, 0x43, 0 }, "ABC")]
    [InlineData(new byte[] { 0 }, "")]
    public void NullTerminated_EndsAtTheFirstZeroOctet(byte[] octets, string expected) {
        var result = Model.Type("RTIobjectId").Decode(octets, "Id");

        Assert.Empty(result.Findings);
        Assert.Equal(octets.Length, result.ConsumedLength);
        Assert.Equal(expected.Length, result.Value.CountAsWritten);
        Assert.Equal(octets.Length, result.Value.Length);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal(expected, text);
    }

    [Fact]
    public void NullTerminated_OctetsAfterTheTerminatorAreTrailing() {
        Model.Type("RTIobjectId").Decode(new byte[] { 0x41, 0, 0x42 }, "Id").Single(WireFindingKind.TrailingBytes).AssertAt(2, 1, "Id");
    }

    [Theory]
    [InlineData(new byte[] { 0x41, 0x42 }, "AB")]
    [InlineData(new byte[0], "")]
    public void StringNotTerminated_AtTheEndOfTheValue_IsAWarningAndKeepsTheText(byte[] octets, string expected) {
        var result = Model.Type("RTIobjectId").Decode(octets, "Id");

        var finding = result.Single(WireFindingKind.StringNotTerminated);
        finding.AssertAt(octets.Length, 1, "Id");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal("00", finding.Expected);
        Assert.False(result.HasErrors);
        Assert.True(result.Value.TryGetText(out var text));
        Assert.Equal(expected, text);
    }

    [Fact]
    public void NullTerminated_TheNextFieldFollowsTheTerminator() {
        var result = Model.Type("TowOrder").Decode(new OctetWriter().Latin1("AB").Octets(0, 0).Int32(7).ToArray(), "O");

        Assert.Empty(result.Findings);
        Assert.Equal(7, result.Value.Number("O.Lines"));
        Assert.Equal(4, result.Value.Find("O.Lines").Offset);
    }

    [Fact]
    public void StringNotTerminated_BeforeAnotherField_LeavesThatFieldTooShort() {
        var result = Model.Type("TowOrder").Decode(new byte[] { 0x41, 0x42, 0x43, 0x44 }, "O");

        Assert.Equal(new[] { WireFindingKind.StringNotTerminated, WireFindingKind.TooShort }, result.Findings.Select(finding => finding.Kind));
        Assert.True(result.HasErrors);
    }

    /// <summary>Strings that are absent altogether are errors, not empty strings.</summary>
    [Theory]
    [InlineData("RTIobjectIdArray", new byte[] { 0, 0, 0, 2, 0x41, 0x42 })]
    [InlineData("Pair", new byte[] { 0x41, 0x42 })]
    [InlineData("Pair", new byte[0])]
    [InlineData("Rest", new byte[] { 0x41, 0x42 })]
    public void StringNotTerminated_BeforeAnItemThatCanBeEmpty_LeavesThatItemTooShort(string name, byte[] octets) {
        var model = Ieee1516(
            ArrayType("RTIobjectId", "HLAASCIIchar", "Dynamic", "RPRnullTerminatedArray"),
            ArrayType("RTIobjectIdArray", "RTIobjectId", "Dynamic", "HLAvariableArray"),
            ArrayType("Tail", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Record("Pair", "A:RTIobjectId", "B:RTIobjectId"),
            Record("Rest", "A:RTIobjectId", "B:Tail"));

        var result = model.Type(name).Decode(octets, "R");

        Assert.Equal(new[] { WireFindingKind.StringNotTerminated, WireFindingKind.TooShort }, result.Findings.Select(finding => finding.Kind));
        Assert.Equal(octets.Length, result.Value.Length);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    public void NullTerminated_TheEncodedSizeHoldsTheTerminator(int count, int size) {
        Assert.True(Model.Type("RTIobjectId").TryGetEncodedSize("Id", WireChoices.Empty.WithCount("Id", count), out var single, out _));
        Assert.Equal(size, single);

        var choices = WireChoices.Empty.WithCount("Ids", 2).WithCount("Ids[0]", count).WithCount("Ids[1]", count);
        Assert.True(Model.Type("RTIobjectIdArray").TryGetEncodedSize("Ids", choices, out var list, out _));
        Assert.Equal(4 + (2 * size), list);
    }

    [Fact]
    public void NullTerminated_ACountChosenWithoutText_IsReported() {
        var choices = WireChoices.Empty.WithCount("Id", 3);

        Assert.Equal(new byte[] { 0 }, new WireValueBuilder(Model.Type("RTIobjectId"), "Id", choices).Build(out var findings));
        Assert.Equal(WireFindingKind.WrongValueKind, Assert.Single(findings).Kind);
        Assert.Equal(new byte[] { 0x41, 0 }, new WireValueBuilder(Model.Type("RTIobjectId"), "Id", choices).Text("Id", "A").Clean());
    }

    [Fact]
    public void NullTerminated_ACountedListOfThem() {
        var octets = new OctetWriter().Int32(3).Latin1("A").Octet(0).Octet(0).Latin1("BC").Octet(0).ToArray();

        var result = Model.Type("RTIobjectIdArray").Decode(octets, "Ids");

        Assert.Empty(result.Findings);
        Assert.Equal(new[] { "A", "", "BC" }, result.Value.Children.Select(child => child.GetDisplayText()));
    }

    [Fact]
    public void NullTerminated_AListCountOfMoreStringsThanOctets_IsRefusedBeforeAnyIsRead() {
        Model.Type("RTIobjectIdArray").Decode(new OctetWriter().Int32(3).Octets(0, 0).ToArray(), "Ids")
            .Single(WireFindingKind.CountExceedsRemaining).AssertAt(0, 4, "Ids");
    }

    [Fact]
    public void NullTerminated_TheCardinalityLeavesOutTheTerminator() {
        Assert.Empty(Model.Type("Tag").Decode(new OctetWriter().Latin1("00A1B2C3").Octet(0).ToArray()).Findings);

        var finding = Model.Type("Tag").Decode(new OctetWriter().Latin1("00A1B2C").Octet(0).ToArray(), "Tag").Single(WireFindingKind.CountOutsideCardinality);
        Assert.Equal("7", finding.Actual);
    }

    [Theory]
    [InlineData("HLAunicodeChar", "Dynamic")]
    [InlineData("HLAoctet", "Dynamic")]
    [InlineData("HLAASCIIstring", "Dynamic")]
    [InlineData("HLAASCIIchar", "8")]
    [InlineData("HLAASCIIchar", "[8..8]")]
    [InlineData("HLAASCIIchar", null)]
    public void NullTerminated_OverAnythingButAVariableRunOfAsciiCharacters_IsUnresolved(string element, string? cardinality) {
        var model = Ieee1516(ArrayType("Name", element, cardinality, "RPRnullTerminatedArray"));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Name");
    }

    [Fact]
    public void NullTerminated_IsBuiltFromTextOrOctetsOnly() {
        var type = Model.Type("RTIobjectId");

        Assert.Equal(new byte[] { 0x41, 0x42, 0 }, new WireValueBuilder(type, "Id").Text("Id", "AB").Clean());
        Assert.Equal(new byte[] { 0x41 }, new WireValueBuilder(type, "Id").Octets("Id", 0x41).Clean());
        Assert.Equal(new byte[] { 0 }, new WireValueBuilder(type, "Id").Build(out var findings));
        Assert.Equal(new[] { "Id" }, findings.UnsetPaths());

        var builder = new WireValueBuilder(type, "Id");
        BuildFixtures.Fails(builder.TrySetText("Id", "A\0B", out var error), error, WireFindingKind.TextNotEncodable);
        BuildFixtures.Fails(builder.TrySetText("Id", "\u20AC", out error), error, WireFindingKind.TextNotEncodable);
        BuildFixtures.Fails(builder.TrySetCount("Id", 2, out error), error, WireFindingKind.WrongValueKind);
        BuildFixtures.Fails(builder.TrySet("Id[0]", 0L, out error), error, WireFindingKind.NotIndexable);
    }

    // ------------------------------------------------------------- padding to a boundary

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    public void Padding32_FillsUpToTheBoundary(int count, int padding) {
        var octets = new OctetWriter().Int32(count).Octets(Enumerable.Repeat((byte)9, count).ToArray()).Zeros(padding).ToArray();

        var result = Model.Type("Blob").Decode(octets, "B");

        Assert.Empty(result.Findings);
        var node = result.Value.Find("B.PaddingTo32");
        Assert.Equal(4 + count, node.Offset);
        Assert.Equal(padding, node.Length);
        Assert.Empty(node.Children);
        Assert.Null(node.CountAsWritten);
        Assert.Equal(WireAssumptions.RprEncoding, node.Type.Assumptions & WireAssumptions.RprEncoding);
        Assert.Equal("{x8[#],x8[pad4]}", Model.Type("Blob").Signature);
    }

    /// <summary>
    /// One int16 after a 4-octet count ends at 14, so two octets reach 16. SISO-STD-001-2015 gives six
    /// for the same shape, which leaves out the count and would not end on a 64-bit boundary.
    /// </summary>
    [Fact]
    public void Padding64_FollowsTheRuleNotTheExampleInTheGuidance() {
        var value = new OctetWriter().Float64(1).Int32(1).Int16(5);

        Assert.Empty(Model.Type("Curve").Decode(value.Zeros(2).ToArray()).Findings);
        Model.Type("Curve").Decode(value.Zeros(4).ToArray(), "C").Single(WireFindingKind.TrailingBytes).AssertAt(16, 4, "C");
    }

    [Fact]
    public void Padding_NotZero_IsAWarningOnThePaddingField() {
        var result = Model.Type("Blob").Decode(new OctetWriter().Int32(1).Octets(9, 0, 7, 0).ToArray(), "B");

        var finding = result.Single(WireFindingKind.NonZeroPadding);
        finding.AssertAt(5, 3, "B.PaddingTo32");
        Assert.Equal("000700", finding.Actual);
    }

    [Fact]
    public void Padding_AbsentAtTheEndOfTheValue_IsInfo() {
        var result = Model.Type("Blob").Decode(new OctetWriter().Int32(1).Octet(9).Octet(0).ToArray(), "B");

        result.Single(WireFindingKind.PaddingAbsent).AssertAt(6, 2, "B.PaddingTo32");
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void Padding_AbsentBeforeAnotherElement_IsTooShort() {
        var octets = new OctetWriter().Int32(2).Int32(1).Octet(9).ToArray();

        var result = Model.Type("BlobList").Decode(octets, "L");

        Assert.True(result.HasErrors);
        Assert.DoesNotContain(result.Findings, finding => finding.Kind == WireFindingKind.PaddingAbsent);
    }

    [Fact]
    public void Padding_IsWrittenWithoutBeingSetAndCountsTowardsTheSize() {
        var builder = new WireValueBuilder(Model.Type("Blob"), "B").Octets("B.Data[0]", 9);

        Assert.Equal(new byte[] { 0, 0, 0, 1, 9, 0, 0, 0 }, builder.Clean());
        Assert.True(Model.Type("Blob").TryGetEncodedSize("B", WireChoices.Empty.WithCount("B.Data", 1), out var size, out _));
        Assert.Equal(8, size);
        BuildFixtures.Fails(builder.TrySetCount("B.PaddingTo32", 1, out var error), error, WireFindingKind.WrongValueKind);
        BuildFixtures.Fails(builder.TrySet("B.PaddingTo32[0]", 1L, out error), error, WireFindingKind.NotIndexable);
    }

    [Fact]
    public void Padding_ToALargerBoundaryThanTheRecordsOwn_IsUnresolved() {
        var model = Ieee1516(
            ArrayType("OctetPadding64Array", "HLAoctet", "Dynamic", "RPRpaddingTo64Array"),
            Record("Loose", "A:HLAinteger32BE", "P:OctetPadding64Array"));

        Assert.Equal("P", model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Loose").FieldPath);
    }

    [Fact]
    public void Padding_AsAnElementOrAPayload_IsUnresolved() {
        var model = Ieee1516(
            ArrayType("Pad", "HLAoctet", "Dynamic", "RPRpaddingTo32Array"),
            ArrayType("Pads", "Pad", "Dynamic", "HLAvariableArray"),
            Enumerated("Mode", "HLAoctet", "A=1"),
            Variant("Choice", "Mode", "Mode", "P=A:Pad"),
            ArrayType("Wide", "HLAinteger16BE", "Dynamic", "RPRpaddingTo32Array"));

        Assert.Equal(new[] { "Choice", "Pads", "Wide" }, model.Findings.Select(finding => finding.TypeName).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(model.Findings, finding => Assert.Equal(WireFindingKind.UnsupportedConstruct, finding.Kind));
    }

    [Theory]
    [InlineData(FomStandard.Ieee1516_2010, null)]
    [InlineData(FomStandard.Hla13, null)]
    [InlineData(FomStandard.Hla13, "0+")]
    public void Padding_AsAMember_IsUnresolved(FomStandard standard, string? cardinality) {
        FomDataType padding = standard == FomStandard.Hla13
            ? ComplexType("OctetPadding32Array", Component("OctetPadding32Array", "octet", "0+"))
            : ArrayType("OctetPadding32Array", "HLAoctet", "Dynamic", "RPRpaddingTo32Array");
        var document = ShipDocument(standard, new[] { Attribute("Pad", "OctetPadding32Array", cardinality) }, padding);
        var model = WireModel.Create(document);

        Assert.Equal(WireFindingKind.UnsupportedConstruct, Assert.IsType<WireUnresolvedType>(model.MemberType(document.AttributeOf("Ship", "Pad"))).Reason);
        Assert.Equal("Pad", model.SingleFinding(WireFindingKind.UnsupportedConstruct, "OctetPadding32Array").FieldPath);
    }

    [Fact]
    public void Padding_InARecordWithAnUndefinedField_LeavesTheRecordPartlyLaidOut() {
        var model = Ieee1516(
            ArrayType("Pad", "HLAoctet", "Dynamic", "RPRpaddingTo64Array"),
            Record("Partial", "A:HLAoctet", "B:Missing", "P:Pad"));

        model.SingleFinding(WireFindingKind.UndefinedDataType, "Missing");
        Assert.Equal(5, model.Type("Partial").Decode(new byte[] { 5, 0, 0 }).Value.Number("A"));
    }

    // ------------------------------------------------------------- lengthless ranges

    [Fact]
    public void LengthlessArray_ARange_TakesItsLengthFromTheBufferAndChecksIt() {
        var model = Ieee1516(ArrayType("Pairs", "HLAinteger16BE", "[1..2]", "RPRlengthlessArray"));
        var pairs = model.Type<WireArrayType>("Pairs");

        Assert.Equal(WireArrayLayout.LengthFromBuffer, pairs.Layout);
        Assert.Equal(WireAssumptions.LengthFromBuffer, pairs.Assumptions);
        Assert.Empty(pairs.Decode(new byte[4]).Findings);
        pairs.Decode(Array.Empty<byte>()).Single(WireFindingKind.CountOutsideCardinality);
        pairs.Decode(new byte[6]).Single(WireFindingKind.CountOutsideCardinality);
        pairs.Decode(new byte[3]).Single(WireFindingKind.PartialElement);
    }

    // ------------------------------------------------------------- count notes

    [Fact]
    public void CountNote_LetsTheRecordRepeatInAList() {
        Assert.Equal("{u16be,x8,i32be[=0]}", Model.Type("Crew").Signature);
        Assert.True((Model.Type("Crew").Assumptions & WireAssumptions.RprEncoding) != 0);
        var octets = new OctetWriter()
            .Int16(2).Octets(1, 0).Int32(10).Int32(11)
            .Int16(0).Octets(2, 0)
            .Int16(1).Octets(3, 0).Int32(12)
            .ToArray();

        var result = Model.Type("CrewList").Decode(octets, "L");

        Assert.Empty(result.Findings);
        Assert.Equal(new int?[] { 2, 0, 1 }, result.Value.Children.Select(crew => crew.Find("Members").CountAsWritten));
        Assert.Equal(12, result.Value.Number("L[2].Members[0]"));
    }

    [Fact]
    public void CountNote_MoreElementsThanRemain_IsCountExceedsRemaining() {
        var result = Model.Type("Crew").Decode(new OctetWriter().UInt16(65535).Octets(1, 0).Int32(10).ToArray(), "C");

        result.Single(WireFindingKind.CountExceedsRemaining).AssertAt(4, 4, "C.Members");
    }

    [Fact]
    public void CountNote_ACountOutsideTheListsCardinality_IsAWarning() {
        var model = NotedModel("RPRunsignedInteger32BE", "RPRlengthlessArrayLength=Order", "[2..3]", "Coefficients");

        model.Type("Pattern").Decode(new OctetWriter().Int32(1).Zeros(4).Float32(1).ToArray()).Single(WireFindingKind.CountOutsideCardinality);
        Assert.Empty(model.Type("Pattern").Decode(new OctetWriter().Int32(2).Zeros(4).Float32(1).Float32(2).ToArray()).Findings);
    }

    [Fact]
    public void CountNote_FewerElementsThanRemain_LeavesTrailingBytes() {
        Model.Type("Crew").Decode(new OctetWriter().Int16(1).Octets(1, 0).Int32(10).Int32(11).ToArray(), "C")
            .Single(WireFindingKind.TrailingBytes).AssertAt(8, 4, "C");
    }

    [Fact]
    public void CountNote_TheBuilderWritesTheCount() {
        var type = Model.Type("Crew");
        byte[] expected = { 0, 2, 1, 0, 0, 0, 0, 5, 0, 0, 0, 6 };

        Assert.Equal(expected, new WireValueBuilder(type, null).Set("Deck", 1).Set("Members[0]", 5).Set("Members[1]", 6).Clean());
        Assert.Equal(expected, new WireValueBuilder(type, null).Set("Deck", 1).Octets("Members", 0, 0, 0, 5, 0, 0, 0, 6).Clean());
        Assert.Equal(expected, new WireValueBuilder(type, null).Set("Size", 2).Set("Deck", 1).Set("Members[0]", 5).Set("Members[1]", 6).Clean());
    }

    [Fact]
    public void CountNote_ACountThatDisagreesOrDoesNotFit_IsOutOfRange() {
        var type = Model.Type("Crew");

        new WireValueBuilder(type, null).Set("Size", 3).Set("Deck", 1).Set("Members[0]", 5).Build(out var findings);
        Assert.Equal((WireFindingKind.ValueOutOfRange, "Size"), (Assert.Single(findings).Kind, findings[0].FieldPath));

        new WireValueBuilder(type, null).Set("Deck", 1).Octets("Members", 1, 2, 3).Build(out findings);
        Assert.Equal((WireFindingKind.ValueOutOfRange, "Size"), (Assert.Single(findings).Kind, findings[0].FieldPath));

        new WireValueBuilder(type, null).Set("Deck", 1).Count("Members", 65536).Build(out findings);
        Assert.Contains(findings, finding => finding.Kind == WireFindingKind.ValueOutOfRange && finding.FieldPath == "Size");
    }

    [Theory]
    [InlineData("RPRlengthlessArrayLength=Order*Order+2*Order+1")]
    [InlineData("RPRlengthlessArrayLength=Missing")]
    [InlineData("RPRlengthlessArrayLength=Signed")]
    [InlineData("RPRlengthlessArrayLength=Late")]
    [InlineData("Default value: empty")]
    public void CountNote_ThatNamesNoUsableEarlierField_LeavesTheRecordUnresolved(string note) {
        AssertListNotCounted(NotedModel("RPRunsignedInteger32BE", note, "Dynamic", "Coefficients", "Late"));
    }

    [Fact]
    public void CountNote_NamingAFieldOfMoreThanFourOctets_LeavesTheRecordUnresolved() {
        AssertListNotCounted(NotedModel("RPRunsignedInteger64BE", "RPRlengthlessArrayLength=Order", "Dynamic", "Coefficients", "Late"));
    }

    [Fact]
    public void CountNote_NamingAFieldAfterAVariableSizeOne_LeavesTheRecordUnresolved() {
        AssertListNotCounted(NotedModel("RPRunsignedInteger32BE", "RPRlengthlessArrayLength=Order", "Dynamic", "Coefficients", "Late", startsWithText: true));
    }

    [Fact]
    public void CountNote_NamingAFieldThatCountsAnotherList_LeavesTheRecordUnresolved() {
        var model = NotedModel("RPRunsignedInteger32BE", "RPRlengthlessArrayLength=Order", "Dynamic", "First", "Coefficients", "Late");

        AssertListNotCounted(model);
    }

    private static void AssertListNotCounted(WireModel model) =>
        Assert.Equal("Coefficients", model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Pattern").FieldPath);

    private static WireModel NotedModel(string countType, string note, string cardinality, params string[] fields) =>
        NotedModel(countType, note, cardinality, startsWithText: false, fields);

    private static WireModel NotedModel(string countType, string note, string cardinality, string list, string last, bool startsWithText) =>
        NotedModel(countType, note, cardinality, startsWithText, list, last);

    /// <summary>
    /// A record <c>Pattern</c>: a string when asked for, <c>Order</c> of <paramref name="countType"/>,
    /// <c>Signed</c>, then <paramref name="fields"/>, each a noted list of float32 except <c>Late</c>, an unsigned int32.
    /// </summary>
    private static WireModel NotedModel(string countType, string note, string cardinality, bool startsWithText, params string[] fields) {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddDataType(Basic("RPRunsignedInteger32BE", "32", "Big"));
        builder.AddDataType(Basic("RPRunsignedInteger64BE", "64", "Big"));
        builder.AddDataType(ArrayType("Values", "HLAfloat32BE", cardinality, "RPRlengthlessArray"));
        var first = startsWithText ? new[] { Noted("Title", "HLAASCIIstring", null, null) } : Array.Empty<RecordField>();
        builder.AddDataType(new FixedRecordDataType("Pattern", "HLAfixedRecord", null, fields: first
            .Append(Noted("Order", countType, null, null))
            .Append(Noted("Signed", "HLAinteger32BE", null, null))
            .Concat(fields.Select(name => name == "Late" ? Noted(name, "RPRunsignedInteger32BE", null, null) : Noted(name, "Values", null, "N")))));
        builder.AddNote(new FomNote("N", "N", semantics: note));
        return WireModel.Create(builder.Build());
    }

    // ------------------------------------------------------------- an enumerator with no alternative

    [Theory]
    [InlineData(8, WireFindingKind.NoAlternativeDefined)]
    [InlineData(1, WireFindingKind.NoAlternativeDefined, WireFindingKind.PaddingAbsent)]
    [InlineData(12, WireFindingKind.NoAlternativeDefined)]
    public void NoAlternativeDefined_WhenTheValueEndsThereOrOnlyZerosFollow(int length, params WireFindingKind[] kinds) {
        var result = Model.Type("Motion").Decode(new byte[length], "M");

        Assert.Equal(kinds, result.Findings.Select(finding => finding.Kind));
        result.Findings[0].AssertAt(0, 1, "M.Mode");
        Assert.False(result.HasErrors);
        Assert.Equal(length, result.Value.Length);
        Assert.Null(result.Value.Alternative);
    }

    [Fact]
    public void NoAlternativeDefined_NotWhenAnyOtherOctetFollows() {
        // In the payload, then in the padding before it.
        Model.Type("Motion").Decode(new OctetWriter().Zeros(11).Octet(1).ToArray(), "M").Single(WireFindingKind.NoMatchingAlternative);
        var result = Model.Type("Motion").Decode(new OctetWriter().Octet(0).Octet(1).Zeros(10).ToArray(), "M");

        result.Single(WireFindingKind.NoMatchingAlternative).AssertAt(0, 1, "M.Mode");
    }

    /// <summary>In a list without a count, zeros may be further elements, so only the end of the value settles it.</summary>
    [Fact]
    public void NoAlternativeDefined_InAListWithoutACount_OnlyAtTheEndOfTheValue() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Level=On:HLAoctet"),
            ArrayType("Switches", "Switch", "Dynamic", "RPRlengthlessArray"));

        model.Type("Switches").Decode(new byte[] { 1, 5, 0 }, "S").Single(WireFindingKind.NoAlternativeDefined).AssertAt(2, 1, "S[1].Mode");
        model.Type("Switches").Decode(new byte[] { 0, 0 }, "S").Single(WireFindingKind.NoMatchingAlternative).AssertAt(0, 1, "S[0].Mode");
        Assert.Empty(model.Type("Switches").Decode(new byte[] { 1, 5, 1, 0 }, "S").Findings);
    }

    /// <summary>An entity that is part of no other sends zeros, whatever length the sender gives the location (SISO-STD-001-2015, 9.7.4.2).</summary>
    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    public void NoAlternativeDefined_ARecordOfZerosThatEndsInAVariant(int length) {
        var result = Model.Type("Link").Decode(new byte[length], "L");

        result.Single(WireFindingKind.NoAlternativeDefined).AssertAt(8, 1, "L.Move.Mode");
        Assert.Equal(length, result.ConsumedLength);
    }

    // ------------------------------------------------------------- variants with a payload size

    private static OctetWriter Point(uint size = 16) => new OctetWriter().Int32(1).UInt32(size).Float64(1.5).Float64(2.5);

    [Fact]
    public void PayloadSize_SitsBetweenTheDiscriminantAndThePayload() {
        var shape = Model.Type<WireVariantType>("Shape");

        Assert.Equal("<e(i32be)+u32be|1:{f64be*2};2:i16be[#]>", shape.Signature);
        Assert.Equal(8, shape.MinimumSize);
        Assert.Equal(8, shape.Boundary);
        Assert.All(shape.Alternatives, alternative => Assert.Equal(8, alternative.PayloadOffset));
        Assert.True((shape.Assumptions & WireAssumptions.RprEncoding) != 0);

        var result = shape.Decode(Point().ToArray(), "S");
        Assert.Empty(result.Findings);
        Assert.Equal(2.5, result.Value.Number("S.Y"));
        Assert.True(shape.TryGetEncodedSize("S", WireChoices.Empty.WithAlternative("S", "Point"), out var size, out _));
        Assert.Equal(24, size);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(0)]
    public void PayloadSizeMismatch_OfAFixedPayload_IsAnErrorOnTheSize(int size) {
        var result = Model.Type("Shape").Decode(Point((uint)size).ToArray(), "S");

        result.Single(WireFindingKind.PayloadSizeMismatch).AssertAt(4, 4, "S");
        Assert.True(result.Value.LastLeaf().IsOpaque);
        Assert.Equal(24, result.ConsumedLength);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(10)]
    public void PayloadSizeMismatch_OfAVariablePayload_IsAnErrorWhereThePayloadEnds(int size) {
        var octets = new OctetWriter().Int32(2).UInt32((uint)size).Int32(2).Int16(7).Int16(8).Zeros(8).ToArray();

        var result = Model.Type("Shape").Decode(octets, "S");

        result.Single(WireFindingKind.PayloadSizeMismatch).AssertAt(16, 0, "S");
        Assert.Equal(octets.Length, result.ConsumedLength);
    }

    [Theory]
    [InlineData(17u)]
    [InlineData(uint.MaxValue)]
    public void PayloadSize_OfMoreThanRemains_IsTooShort(uint size) {
        Assert.Equal(8, Model.Type("Shape").Decode(Point(size).ToArray(), "S").Single(WireFindingKind.TooShort).Offset);
    }

    [Fact]
    public void PayloadSize_CutOff_IsTooShort() {
        Model.Type("Shape").Decode(new byte[] { 0, 0, 0, 1, 0, 0 }, "S").Single(WireFindingKind.TooShort).AssertAt(4, 4, "S");
    }

    [Fact]
    public void PayloadSize_LetsTheWalkPassOverAnUnknownPayload() {
        var octets = new OctetWriter().Int32(2).Zeros(4)
            .Int32(1).Zeros(4).Int32(99).Int32(3).Octets(7, 8, 9).Zeros(1).Int16(5).Zeros(2)
            .Int32(2).Zeros(4).Int32(1).Int32(16).Float64(1).Float64(2).Int16(6).Zeros(6)
            .ToArray();

        var result = Model.Type("ShapeList").Decode(octets, "L");

        result.Single(WireFindingKind.EnumValueNotInFom).AssertAt(16, 4, "L[0].Form.Type");
        Assert.Equal(new byte[] { 7, 8, 9 }, result.Value.Find("L[0].Form").Children[1].GetBytes());
        Assert.Equal(5, result.Value.Number("L[0].Mark"));
        Assert.Equal(6, result.Value.Number("L[1].Mark"));
    }

    [Theory]
    [InlineData(0, WireFindingKind.NoAlternativeDefined)]
    [InlineData(4, WireFindingKind.NoMatchingAlternative)]
    public void PayloadSize_OfADeclaredEnumeratorWithNoAlternative(int size, WireFindingKind kind) {
        var octets = new OctetWriter().Int32(1).Zeros(4).Int32(0).Int32(size).Zeros(size).Int16(5).Zeros(6 - size).ToArray();

        var result = Model.Type("ShapeEntry").Decode(octets, "E");

        result.Single(kind).AssertAt(8, 4, "E.Form.Type");
        Assert.Equal(5, result.Value.Number("E.Mark"));
    }

    [Fact]
    public void PayloadSize_OfZeroAtTheEndOfTheValue_LeavesNoNode() {
        var result = Model.Type("Shape").Decode(new byte[8], "S");

        result.Single(WireFindingKind.NoAlternativeDefined);
        Assert.Equal("S.Type", Assert.Single(result.Value.Children).FieldPath);
    }

    /// <summary>Integer discriminants, an alternative without data and an HLAother, all with a payload size.</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 4, WireFindingKind.PayloadSizeMismatch)]
    [InlineData(2, 4)]
    [InlineData(9, 0, WireFindingKind.NoMatchingAlternative)]
    [InlineData(9, 4, WireFindingKind.NoMatchingAlternative)]
    public void PayloadSize_WithAnIntegerDiscriminant(int discriminant, int size, params WireFindingKind[] kinds) {
        var type = SizedVariant("HLAinteger32BE", new VariantAlternative("Nothing", "1", null), new VariantAlternative("Number", "2", "HLAinteger32BE"));

        var result = type.Decode(new OctetWriter().Int32(discriminant).Int32(size).Zeros(size).ToArray(), "S");

        Assert.Equal(kinds, result.Findings.Select(finding => finding.Kind));
        Assert.All(result.Findings, finding => Assert.Equal(finding.Kind == WireFindingKind.PayloadSizeMismatch ? 4 : 0, finding.Offset));
    }

    [Fact]
    public void PayloadSize_WithHlaOther_IsCheckedAgainstItsPayload() {
        var type = SizedVariant("HLAinteger32BE", new VariantAlternative("Rest", "HLAother", "HLAinteger32BE"));

        Assert.Empty(type.Decode(new OctetWriter().Int32(9).Int32(4).Int32(5).ToArray()).Findings);
        type.Decode(new OctetWriter().Int32(9).Int32(0).Int32(5).ToArray()).Single(WireFindingKind.PayloadSizeMismatch);
    }

    /// <summary>A variant that ends a sized payload does not end the value while octets follow that payload.</summary>
    [Fact]
    public void PayloadSize_DoesNotPutItsPayloadAtTheEndOfTheValue() {
        var type = SizedVariant("HLAinteger32BE", new VariantAlternative("Inner", "1", "Motion"));

        type.Decode(new OctetWriter().Int32(1).Int32(8).Zeros(8).ToArray()).Single(WireFindingKind.NoAlternativeDefined);
        type.Decode(new OctetWriter().Int32(1).Int32(8).Zeros(12).ToArray()).Single(WireFindingKind.NoMatchingAlternative);
    }

    [Fact]
    public void NoMatchingAlternative_EveryFindingOnATypeSharesOneExpectedText() {
        var entry = new OctetWriter().Int32(1).Zeros(4).Int32(0).Int32(4).Zeros(4).Int16(5).Zeros(2).ToArray();
        var octets = new OctetWriter().Int32(2).Zeros(4).Octets(entry).Octets(entry).ToArray();

        var findings = Model.Type("ShapeList").Decode(octets).Findings;

        Assert.Equal(2, findings.Count);
        Assert.Equal("Point, Trail", findings[0].Expected);
        Assert.Same(findings[0].Expected, findings[1].Expected);
    }

    private static WireType SizedVariant(string discriminant, params VariantAlternative[] alternatives) =>
        Ieee1516(
            Enumerated("ModeEnum8", "HLAoctet", "Still=0", "Drift=1"),
            Variant("Motion", "Mode", "ModeEnum8", "Drift=Drift:HLAfloat64BE"),
            new VariantRecordDataType("Sized", "Kind", discriminant, "RPRextendedVariantRecord", alternatives: alternatives)).Type("Sized");

    [Fact]
    public void PayloadSize_IsWrittenByTheBuilder() {
        var trail = new WireValueBuilder(Model.Type("Shape"), "S").Choose("S", "Trail").Set("S.Trail[0]", 7).Set("S.Trail[1]", 8);

        Assert.Equal(new OctetWriter().Int32(2).Int32(8).Int32(2).Int16(7).Int16(8).ToArray(), trail.Clean());
        Assert.Equal(trail.Clean(), trail.Clean());
    }

    [Theory]
    [InlineData("HLAinteger16BE", "HLAinteger32BE")]
    [InlineData("HLAinteger32BE", "Wide")]
    [InlineData("HLAinteger32BE", "Rest")]
    public void PayloadSize_WhereItsPlaceIsInDoubt_IsUnresolved(string discriminant, string payload) {
        var model = Ieee1516(
            Basic("Wide", "128", "Big"),
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Enumerated("Kind", discriminant, "A=1"),
            new VariantRecordDataType("Shape", "Kind", "Kind", "RPRextendedVariantRecord", alternatives: new[] { new VariantAlternative("P", "A", payload) }));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Shape");
    }

    [Fact]
    public void NoAlternativeDefined_NotForAValueTheFomDoesNotDeclare() {
        var kinds = Model.Type("Motion").Decode(new byte[] { 9, 0, 0, 0, 0, 0, 0, 0 }).Findings.Select(finding => finding.Kind);

        Assert.Equal(new[] { WireFindingKind.EnumValueNotInFom, WireFindingKind.NoMatchingAlternative }, kinds);
    }

    [Fact]
    public void NoAlternativeDefined_NotBeforeAnotherItem() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Level=On:HLAoctet"),
            Record("Panel", "A:Switch", "B:HLAtoken"));

        model.Type("Panel").Decode(new byte[] { 0 }, "P").Single(WireFindingKind.NoMatchingAlternative);
    }

    [Fact]
    public void NoAlternativeDefined_InTheLastFieldOfARecord() {
        var octets = new OctetWriter().Latin1("AB").Octets(0, 0).Int16(3).Zeros(2).Zeros(8).ToArray();

        Model.Type("Link").Decode(octets, "L").Single(WireFindingKind.NoAlternativeDefined).AssertAt(8, 1, "L.Move.Mode");
    }
}
