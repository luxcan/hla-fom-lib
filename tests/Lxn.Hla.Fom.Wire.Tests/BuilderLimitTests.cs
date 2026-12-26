using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireValueBuilder.ToBytes and the decoder's item limit (1,048,576 fields, array elements,
/// discriminants and payloads per call): a value of more items is refused with WIRE5001, so a value
/// built with no Error findings always decodes whole.
/// </summary>
public class BuilderLimitTests {
    private const int Limit = 1_048_576;

    private static readonly WireModel Model = Ieee1516(DecodeFixtures.Types());

    private static readonly WireModel Rows = Ieee1516(
        ArrayType("Tokens", "HLAtoken", "Dynamic", "HLAvariableArray"),
        ArrayType("TokenRows", "Tokens", "2", "HLAfixedArray"),
        Record("TokenPair", "A:HLAtoken", "B:HLAtoken"),
        ArrayType("TokenPairs", "TokenPair", "Dynamic", "HLAvariableArray"));

    [Fact]
    public void TokensUpToTheLimit_AreWrittenAndDecodeWithNoFindings() {
        var octets = new WireValueBuilder(Model.Type("Tokens"), null).Count("", Limit).Clean();

        Assert.Equal(new OctetWriter().Int32(Limit).ToArray(), octets);
        Assert.Empty(Model.Type("Tokens").Decode(octets).Findings);
    }

    [Theory]
    [InlineData(Limit + 1)]
    [InlineData(int.MaxValue)]
    public void TokensPastTheLimit_AreWire5001AndNoOctets(int count) {
        var octets = new WireValueBuilder(Model.Type("Tokens"), null).Count("", count).Build(out var findings);

        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings), "", count);
    }

    [Fact]
    public void ElementsOfNestedArrays_CountTogether() {
        var octets = new WireValueBuilder(Rows.Type("TokenRows"), null).Count("[0]", 600_000).Count("[1]", 600_000).Build(out var findings);

        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings), "[1]", 1_200_002);
    }

    [Fact]
    public void RawOctetsForAFixedArrayAtTheLimit_AreWrittenAndDecodeWithNoFindings() {
        var octets = new WireValueBuilder(Model.Type("MaxOctets"), null).Octets("", new byte[Limit]).Clean();

        Assert.Equal(Limit, octets.Length);
        Assert.Empty(Model.Type("MaxOctets").Decode(octets).Findings);
    }

    [Fact]
    public void FieldsOfEachElement_CountAsItems() {
        var atLimit = new WireValueBuilder(Rows.Type("TokenPairs"), null).Count("", Limit / 3).Clean();
        var octets = new WireValueBuilder(Rows.Type("TokenPairs"), null).Count("", (Limit / 3) + 1).Build(out var findings);

        Assert.Empty(Rows.Type("TokenPairs").Decode(atLimit).Findings);
        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings), "", 3 * ((Limit / 3) + 1));
    }

    [Fact]
    public void RawOctetsForAFixedRecordOfArrays_CountTheItemsBelowIt() {
        var model = Ieee1516(
            ArrayType("Tokens", "HLAtoken", "Dynamic", "HLAvariableArray"),
            ArrayType("Half", "HLAoctet", "600000", "HLAfixedArray"),
            Record("Halves", "A:Half"),
            Record("Mixed", "Y:Tokens", "X:Halves"));

        var octets = new WireValueBuilder(model.Type("Mixed"), null).Count("Y", 500_000).Octets("X", new byte[600_000]).Build(out var findings);

        // Y and its elements are 500,001 items, X one more, and the 600,001 below X take the value past the limit.
        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings), "X", 1_100_003);
    }

    /// <summary>The octets of a list are items to the decoder, so more than the limit could not be decoded.</summary>
    [Theory]
    [InlineData("VariableDatumStruct", "DatumValue", 3)]
    [InlineData("AttributePairStruct", "Value", 3)]
    public void RawOctetsForAList_CountItsElements(string typeName, string path, int itemsBefore) {
        var type = WireModel.Create(Rpr1RecordTests.Rpr1Document()).Type(typeName);

        var octets = new WireValueBuilder(type, null).Octets(path, new byte[Limit + 1]).Build(out var findings);

        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings, finding => finding.Severity == DiagnosticSeverity.Error), path, Limit + 1 + itemsBefore);
    }

    [Theory]
    [InlineData(Limit, false)]
    [InlineData(Limit + 1, true)]
    public void RawOctetsForACountedArray_CountTheElementsAfterItsCount(int elements, bool isRefused) {
        var type = Ieee1516(ArrayType("Cargo", "HLAoctet", "Dynamic", "HLAvariableArray")).Type("Cargo");
        var raw = new OctetWriter().Int32(elements).Zeros(elements).ToArray();

        var octets = new WireValueBuilder(type, null).Octets("", raw).Build(out var findings);

        if (isRefused) {
            Assert.Empty(octets);
            AssertOverLimit(Assert.Single(findings), "", elements);
            return;
        }

        Assert.Empty(findings);
        Assert.Empty(type.Decode(octets).Findings);
    }

    /// <summary>A count alone would ask for gigabytes of zeros and a finding for each character.</summary>
    [Theory]
    [InlineData("HLAASCIIstring", Limit + 1)]
    [InlineData("HLAASCIIstring", 2_000_000_000)]
    [InlineData("HLAunicodeString", 1_000_000_000)]
    public void StringOfMoreUnsetCharactersThanTheLimit_IsWire5001AndNoOctets(string typeName, int count) {
        var octets = new WireValueBuilder(Model.Type(typeName), "Name").Count("Name", count).Build(out var findings);

        Assert.Empty(octets);
        AssertOverLimit(Assert.Single(findings), "Name", count);
    }

    [Fact]
    public void UnsetCharactersOfAString_AreZerosWithOneFindingForTheString() {
        var text = Model.Type("HLAunicodeString");

        var octets = new WireValueBuilder(text, "Name").Count("Name", Limit).Octets("Name[1]", 0, 0x41).Build(out var findings);

        Assert.Equal(new[] { "Name" }, findings.UnsetPaths());
        Assert.Contains((Limit - 1) + " of its " + Limit + " characters", findings[0].Message);
        Assert.Equal(0, findings[0].Offset);
        Assert.Equal(octets.Length, findings[0].Length);
        Assert.Equal(new OctetWriter().Int32(Limit).Utf16('\0', 'A').Zeros(2 * (Limit - 2)).ToArray(), octets);
        Assert.Empty(text.Decode(octets, "Name").Findings);
    }

    /// <summary>The characters of a text that was set are no items, to the builder as to the decoder.</summary>
    [Fact]
    public void TextOfMoreCharactersThanTheLimit_IsWritten() {
        var text = new string('A', Limit + 1);

        Assert.Equal(4 + Limit + 1, new WireValueBuilder(Model.Type("HLAASCIIstring"), null).Text("", text).Clean().Length);
    }

    private static void AssertOverLimit(WireFinding finding, string fieldPath, long elements) {
        Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal(fieldPath, finding.FieldPath);
        Assert.Equal("at most 1048576 items", finding.Expected);
        Assert.Equal(elements.ToString(System.Globalization.CultureInfo.InvariantCulture) + " items", finding.Actual);
        Assert.Null(finding.Offset);
    }
}
