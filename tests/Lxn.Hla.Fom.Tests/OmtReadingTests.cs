using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>HLA 1.3 object models: routing spaces, unknown clauses, parent cycles and the cost of recovery.</summary>
public sealed class OmtReadingTests {
    private const string Header = "(DIF HLA-OMT v1.3 (TYPE Single))\n";

    private const string QuaySpace = "(RoutingSpace (Name \"QuaySpace\") (Dimension (Name \"Berth\")))";

    // ---- routing spaces and unknown clauses ----------------------------------------------------

    [Fact]
    public void RoutingSpacesOfAttributesAndInteractions_AreRead() {
        var document = Parse(
            $"(ObjectModel {QuaySpace} " +
            "(Class (ID 1) (Name \"Tug\") (Attribute (Name \"Draught\") (DataType \"float\") (RoutingSpace \"QuaySpace\"))) " +
            "(Interaction (ID 1) (Name \"Dock\") (RoutingSpace \"QuaySpace\")))");

        Assert.Equal("QuaySpace", Assert.Single(document.RoutingSpaces).Name);
        Assert.Equal("QuaySpace", Assert.Single(Assert.Single(document.ObjectClasses).Attributes).RoutingSpace);
        Assert.Equal("QuaySpace", Assert.Single(document.InteractionClasses).RoutingSpace);
        Assert.DoesNotContain(document.Diagnostics, d => d.Code == FomDiagnosticCodes.Hla13ElementUnrecognised);
    }

    [Theory]
    [InlineData("(Class (ID 1) (Name \"Tug\") (Attribute (Name \"Draught\") (Bogus 1)))")]
    [InlineData("(Interaction (ID 1) (Name \"Dock\") (Parameter (Name \"Pier\") (Bogus 1)))")]
    [InlineData("(ComplexDataType (Name \"Quay\") (ComplexComponent (FieldName \"Length\") (Bogus 1)))")]
    [InlineData("(EnumeratedDataType (Name \"Cargo\") (Enumeration (Enumerator \"Dry\") (Bogus 1)))")]
    public void AnUnknownClauseOfAMember_IsReported(string element) {
        var info = Assert.Single(Parse($"(ObjectModel {element})").Diagnostics, d => d.Code == FomDiagnosticCodes.Hla13ElementUnrecognised);

        Assert.Contains("'Bogus'", info.Message);
    }

    [Fact]
    public void AModelWithoutClasses_IsReadWhole() {
        var document = Parse($"(ObjectModel (Name \"Harbour\") {QuaySpace} (Interaction (ID 1) (Name \"Dock\")))");

        Assert.DoesNotContain(document.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed);
        Assert.Equal("QuaySpace", Assert.Single(document.RoutingSpaces).Name);
        Assert.Equal("Dock", Assert.Single(document.InteractionClasses).Name);
    }

    [Fact]
    public void RecoveryMode_ReadsTheRoutingSpaceTableButNotTheClausesThatNameASpace() {
        // The class never closes, so recovery looks at what is inside it.
        var document = Parse($"(ObjectModel {QuaySpace} (Class (Name \"Tug\") (Attribute (Name \"Draught\") (RoutingSpace \"Other\"))");

        Assert.Contains(document.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed);
        var space = Assert.Single(document.RoutingSpaces);
        Assert.Equal("QuaySpace", space.Name);
        Assert.Equal(new[] { "Berth" }, space.Dimensions);
    }

    // ---- misplaced parentheses -----------------------------------------------------------------

    /// <summary>The entry lacks its ')' and so takes the one that closes the whole model.</summary>
    [Theory]
    [InlineData("(RoutingSpace (Name \"Quay\") (Dimension (Name \"Berth\"))", "RoutingSpace")]
    [InlineData("(ComplexDataType (Name \"Quay\") (ComplexComponent (FieldName \"Length\") (DataType \"float\"))", "ComplexDataType")]
    public void AnEntryWithoutItsClosingParenthesis_DoesNotTakeTheBlocksAfterItAway(string entry, string keyword) {
        var document = Parse(
            $"(ObjectModel (Name \"Harbour\") {entry} (Class (ID 1) (Name \"Boat\")) (Interaction (ID 1) (Name \"Dock\")) (Note (NoteNumber 1) (NoteText \"Dry\")))");

        Assert.Equal("Harbour", document.Identification.Name);
        Assert.Equal("Boat", Assert.Single(document.ObjectClasses).Name);
        Assert.Equal("Dock", Assert.Single(document.InteractionClasses).Name);
        Assert.Single(document.Notes);
        Assert.Equal("Quay", keyword == "RoutingSpace" ? Assert.Single(document.RoutingSpaces).Name : Assert.Single(document.DataTypes.FixedRecordDataTypes).Name);
        Assert.Contains(document.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed);
    }

    /// <summary>The parentheses balance as a whole, but the model closes early or an entry swallows those after it.</summary>
    [Theory]
    [InlineData("(ObjectModel (EnumeratedDataType (Name \"Cargo\") (Enumeration (Enumerator \"Dry\") Representation 0))) {0}")]
    [InlineData("(ObjectModel (EnumeratedDataType (Name \"Cargo\") (Enumeration (Enumerator \"Dry\") (Representation 0)))) (ObjectModel {0})")]
    [InlineData("(ObjectModel (EnumeratedDataType (Name \"Cargo\") (Enumeration (Enumerator \"Dry\") (Representation 0)) {0}))")]
    [InlineData("(ObjectModel (Class (ID 9) (Name \"Pier\"))) (EnumeratedDataType (Name \"Cargo\")) {0}")]
    public void AClassOutsideItsPlaceInABalancedFile_IsRecoveredWithAWarning(string model) {
        const string Blocks = "(ComplexDataType (Name \"Quay\") (ComplexComponent (FieldName \"Length\") (DataType \"float\"))) " +
            "(Class (ID 1) (Name \"Boat\")) (Interaction (ID 1) (Name \"Dock\"))";

        var document = Parse(model.Replace("{0}", Blocks));

        Assert.Contains(document.ObjectClasses, c => c.Name == "Boat");
        Assert.Equal("Dock", Assert.Single(document.InteractionClasses).Name);
        Assert.Equal("Quay", Assert.Single(document.DataTypes.FixedRecordDataTypes).Name);
        Assert.Equal("Cargo", Assert.Single(document.DataTypes.EnumeratedDataTypes).Name);
        Assert.Contains("line 2", Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed).Message, StringComparison.Ordinal);
    }

    // ---- parent cycles -------------------------------------------------------------------------

    [Theory]
    [InlineData("Tug", "Vessel", "Craft")]
    [InlineData("Vessel", "Tug", "Craft")]
    [InlineData("Vessel", "Craft", "Tug")]
    public void AClassBelowACycle_KeepsItsParentWhereverItIsListed(params string[] order) {
        // Vessel and Craft point at each other; Tug only points at Vessel.
        var classes = order.Select(name => name switch {
            "Tug" => "(Class (ID 1) (Name \"Tug\") (SuperClass 2))",
            "Vessel" => "(Class (ID 2) (Name \"Vessel\") (SuperClass 3) (Attribute (Name \"Callsign\")))",
            _ => "(Class (ID 3) (Name \"Craft\") (SuperClass 2))",
        });

        var document = Parse($"(ObjectModel {string.Join(" ", classes)})");

        Assert.Equal(
            new[] { "Vessel", "Vessel.Craft", "Vessel.Tug" },
            document.AllObjectClasses().Select(c => c.QualifiedName).OrderBy(name => name, StringComparer.Ordinal));
        var warning = Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtParentCycle);
        Assert.StartsWith("Class 'Vessel'", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoSeparateCycles_AreEachBrokenOnce() {
        var document = Parse(
            "(ObjectModel (Class (ID 1) (Name \"A\") (SuperClass 2)) (Class (ID 2) (Name \"B\") (SuperClass 1)) " +
            "(Class (ID 3) (Name \"C\") (SuperClass 4)) (Class (ID 4) (Name \"D\") (SuperClass 3)))");

        Assert.Equal(new[] { "A", "C" }, document.ObjectClasses.Select(c => c.Name));
        Assert.Equal(2, document.Diagnostics.Count(d => d.Code == FomDiagnosticCodes.OmtParentCycle));
    }

    // ---- cost ----------------------------------------------------------------------------------

    /// <summary>
    /// 1 MB and 3 MB. Time that grows with the square of the size needs many minutes for these;
    /// time that grows with the size needs a second or two, so the limit leaves a slow machine plenty.
    /// </summary>
    [Theory]
    [InlineData("(Class ", 150_000)]
    [InlineData("(Class (ID 1) (Name \"Tug\")) ", 100_000)]
    public async Task ALargeBrokenFile_IsReadInTimeProportionalToItsSize(string block, int count) {
        var text = Header + "(ObjectModel " + new StringBuilder(block.Length * count).Insert(0, block, count);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var load = Task.Run(() => FomLoader.Load(stream, "broken.omt"));

        Assert.True(await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(60))) == load, "The load did not finish in 60 seconds.");
        Assert.Contains((await load).Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed);
    }

    private static FomDocument Parse(string objectModel) => new OmtDifParser().Parse(new StringReader(Header + objectModel));
}
