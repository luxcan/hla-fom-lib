using System;
using System.IO;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// IEEE 1516-2000 documents as tools write them: no XML namespace, a <c>DTDversion</c> on the root,
/// and the identification in the root's attributes.
/// </summary>
public sealed class RootHeaderTests {
    private const string Header =
        "name=\"Harbour\" type=\"FOM\" version=\"1-7\" date=\"2026-01-15\" purpose=\"Ports\" appDomain=\"Shipping\" " +
        "sponsor=\"Harbour board\" pocName=\"Harbour master\" pocOrg=\"Harbour office\" pocPhone=\"555 0100\" pocEmail=\"master@harbour.example\"";

    // ---- detection -----------------------------------------------------------------------------

    [Theory]
    [InlineData("DTDversion=\"1516.2\"")]
    [InlineData("dtdVERSION=\" 1516.2 \"")]
    [InlineData("DTDversion=\"1516.2\" purpose=\"Converted from IEEE1516-2010\"")]
    [InlineData("xmlns=\"urn:harbour\" DTDversion=\"1516.2\"")]
    public void ADtdVersionOf1516_2_IsIeee2000OnEveryPath(string rootAttributes) =>
        AssertDetected(FomStandard.Ieee1516_2000, assumed: false, Xml(rootAttributes));

    [Theory]
    [InlineData("http://standards.ieee.org/IEEE1516-2010", FomStandard.Ieee1516_2010)]
    [InlineData("http://standards.ieee.org/IEEE1516-2025", FomStandard.Ieee1516_2025)]
    public void ARecognisedNamespaceWinsOverTheDtdVersion(string namespaceUri, FomStandard expected) =>
        AssertDetected(expected, assumed: false, Xml($"xmlns=\"{namespaceUri}\" DTDversion=\"1516.2\""));

    [Theory]
    [InlineData("")]
    [InlineData("DTDversion=\"1.0\"")]
    public void ARootWithNeitherIsStillAssumedToBeIeee2010(string rootAttributes) {
        var document = AssertDetected(FomStandard.Ieee1516_2010, assumed: true, Xml(rootAttributes + " " + Header));

        Assert.Null(document.Identification.Name);
    }

    [Fact]
    public void ADtdVersionInACommentIsNoEvidence() =>
        AssertDetected(FomStandard.Ieee1516_2010, assumed: true, "<!-- <objectModel DTDversion=\"1516.2\"> -->" + Xml(""));

    [Theory]
    [InlineData("xmlns=\"http://standards.ieee.org/IEEE1516-2025\"", FomStandard.Ieee1516_2025, false)]
    [InlineData("", FomStandard.Ieee1516_2010, true)]
    public void ANamespaceInACommentIsNoEvidence(string rootAttributes, FomStandard expected, bool assumed) =>
        AssertDetected(expected, assumed, "<!-- converted from\nIEEE1516-2000 or IEEE1516-2010 -->" + Xml(rootAttributes));

    [Fact]
    public void ADtdVersionNeedsNoKnownExtension() {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Xml("DTDversion=\"1516.2\"")));

        var result = FomLoader.Load(stream, "harbour.model");

        Assert.Equal(FomStandard.Ieee1516_2000, result.Document.Standard);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.StandardAssumed);
    }

    // ---- identification ------------------------------------------------------------------------

    [Theory]
    [InlineData("DTDversion=\"1516.2\"")]
    [InlineData("xmlns=\"http://standards.ieee.org/IEEE1516-2000\"")]
    public void TheIdentificationIsReadFromTheRootAttributes(string mark) {
        var identification = Parse(Xml(mark + " " + Header)).Identification;

        Assert.Equal(
            new[] { "Harbour", "FOM", "1-7", "2026-01-15", "Ports", "Shipping", "Harbour board" },
            new[] {
                identification.Name, identification.Type, identification.Version, identification.ModificationDate,
                identification.Purpose, identification.ApplicationDomain, identification.Other,
            });
        Assert.Equal(
            new[] { "Harbour master, Harbour office, 555 0100, master@harbour.example" }, identification.PointsOfContact);
    }

    [Fact]
    public void TheRootsReferencesAndOtherAttributesAreRead() {
        var identification = Parse(Xml("DTDversion=\"1516.2\" " + Header + " references=\"Harbour base\" other=\"Draft\"")).Identification;

        Assert.Equal("Harbour board; Draft", identification.Other);
        var reference = Assert.Single(identification.References);
        Assert.Null(reference.Type);
        Assert.Equal("Harbour base", reference.Identification);
    }

    [Fact]
    public void ARootWithoutContactAttributesHasNoPointOfContact() {
        var identification = Parse(Xml("DTDversion=\"1516.2\" name=\"Harbour\" modificationDate=\"2026-01-15\"")).Identification;

        Assert.Equal("Harbour", identification.Name);
        Assert.Equal("2026-01-15", identification.ModificationDate);
        Assert.Empty(identification.PointsOfContact);
    }

    [Fact]
    public void AModelIdentificationElementWinsOverTheRootAttributes() {
        var identification = Parse(Xml(
            "DTDversion=\"1516.2\" " + Header, "<modelIdentification><name>Docks</name></modelIdentification>")).Identification;

        Assert.Equal("Docks", identification.Name);
        Assert.Null(identification.Version);
        Assert.Empty(identification.PointsOfContact);
    }

    // ---- values written as attributes ----------------------------------------------------------

    /// <summary>IEEE 1516-2000 states an enumerator's values in an attribute called <c>values</c>.</summary>
    [Theory]
    [InlineData("values=\"0\"", "0")]
    [InlineData("values=\" 4, 5 \"", "4, 5")]
    [InlineData("values=\" 4 5\t6 \"", "4, 5, 6")]
    [InlineData("value=\"7\"", "7")]
    [InlineData("", null)]
    public void AnEnumeratorsValuesAreReadFromItsAttribute(string attribute, string? expected) {
        var document = Parse(Xml("DTDversion=\"1516.2\"",
            "<dataTypes><enumeratedDataTypes><enumeratedData name=\"Berth\" representation=\"HLAoctet\">" +
            "<enumerator name=\"Free\" " + attribute + "/></enumeratedData></enumeratedDataTypes></dataTypes>"));

        Assert.Equal(expected, Assert.Single(Assert.Single(document.DataTypes.EnumeratedDataTypes).Enumerators).Values);
    }

    /// <summary>IEEE 1516-2000 states every switch in an attribute of one <c>switches</c> element.</summary>
    [Fact]
    public void SwitchesWrittenAsAttributesAreRead() {
        var document = Parse(Xml("DTDversion=\"1516.2\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"",
            "<switches xsi:type=\"x\" autoProvide=\"Enabled\" autoProvideNotes=\"S1\" serviceReporting=\"Disabled\"/>"));

        Assert.Equal(
            new[] { "autoProvide Enabled S1", "serviceReporting Disabled " },
            document.Switches.Select(s => $"{s.Name} {s.IsEnabled} {s.Notes}"));
    }

    [Fact]
    public void ATransportationsDescriptionAndNotesAreRead() {
        var document = Parse(Xml("DTDversion=\"1516.2\"",
            "<transportations><transportation name=\"Ferry\" nameNotes=\"F1\" description=\"Slow but sure\"/></transportations>"));

        var ferry = Assert.Single(document.Transportations);
        Assert.Equal(("Slow but sure", "F1"), (ferry.Semantics, ferry.Notes));
    }

    // ---- helpers -------------------------------------------------------------------------------

    private static string Xml(string rootAttributes, string content = "") =>
        "<!DOCTYPE objectModel SYSTEM \"HLA.dtd\">\n<objectModel " + rootAttributes + ">" + content +
        "<objects><objectClass name=\"HLAobjectRoot\"/></objects></objectModel>";

    private static FomDocument Parse(string xml) => new Ieee1516XmlParser().Parse(new StringReader(xml));

    /// <summary>Checks detection from the file, the load of the file and the parser alone; returns the loaded document.</summary>
    private static FomDocument AssertDetected(FomStandard expected, bool assumed, string xml) {
        var path = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-root-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, xml);
        try {
            Assert.Equal(expected, FomLoader.DetectStandard(path));

            var loaded = FomLoader.Load(path).Document;
            foreach (var document in new[] { loaded, Parse(xml) }) {
                Assert.Equal(expected, document.Standard);
                Assert.Equal(assumed, document.Diagnostics.Any(d => d.Code == FomDiagnosticCodes.NamespaceNotRecognised));
                Assert.Equal("HLAobjectRoot", Assert.Single(document.ObjectClasses).Name);
            }

            return loaded;
        } finally {
            File.Delete(path);
        }
    }
}
