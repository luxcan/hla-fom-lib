using System;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The 1516 parser has to cope with what real OMT tools emit: any of the three namespaces, none,
/// or a prefixed one. The FED parser has to cope with the looser things that appear in
/// hand-written .fed files.
/// </summary>
public sealed class ParserToleranceTests {
    private const string Ieee2010Namespace = "http://standards.ieee.org/IEEE1516-2010";

    private static FomDocument ParseXml(string xml) =>
        new Ieee1516XmlParser().Parse(new StringReader(xml));

    private static FomDocument ParseFed(string fed) =>
        new FedParser().Parse(new StringReader(fed));

    /// <summary>A small harbour FOM in element form, with the given namespace declaration on its root.</summary>
    private static string HarbourFom(string rootNamespaceDeclaration) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <objectModel{rootNamespaceDeclaration}>
          <modelIdentification>
            <name>Harbour</name>
            <type>FOM</type>
            <version>1.0</version>
          </modelIdentification>
          <objects>
            <objectClass>
              <name>HLAobjectRoot</name>
              <sharing>PublishSubscribe</sharing>
              <attribute>
                <name>HLAprivilegeToDeleteObject</name>
                <dataType>NA</dataType>
                <transportation>HLAreliable</transportation>
                <order>Receive</order>
              </attribute>
              <objectClass>
                <name>Vessel</name>
                <sharing>PublishSubscribe</sharing>
                <attribute>
                  <name>BerthPosition</name>
                  <dataType>BerthPositionRecord</dataType>
                  <transportation>HLAbestEffort</transportation>
                  <order>TimeStamp</order>
                </attribute>
              </objectClass>
            </objectClass>
          </objects>
        </objectModel>
        """;

    private static string NamespaceDeclaration(string namespaceUri) => $" xmlns=\"{namespaceUri}\"";

    [Theory]
    [InlineData("http://standards.ieee.org/IEEE1516-2010", FomStandard.Ieee1516_2010)]
    [InlineData("http://standards.ieee.org/IEEE1516-2000", FomStandard.Ieee1516_2000)]
    [InlineData("http://standards.ieee.org/IEEE1516-2025", FomStandard.Ieee1516_2025)]
    public void DetectsTheStandardFromTheRootNamespace(string namespaceUri, FomStandard expected) {
        var document = ParseXml(HarbourFom(NamespaceDeclaration(namespaceUri)));

        Assert.Equal(expected, document.Standard);
        Assert.Equal(namespaceUri, document.SourceNamespace);
        Assert.Equal(2, document.AllObjectClasses().Count);
    }

    [Fact]
    public void ReadsAFomThatDeclaresNoNamespaceAtAll() {
        var document = ParseXml(HarbourFom(""));

        Assert.False(document.HasErrors, string.Join(" | ", document.Diagnostics));
        Assert.Equal(2, document.AllObjectClasses().Count);
        Assert.Equal(2, document.AttributeCount);
        Assert.Contains(document.AllObjectClasses(), c => c.Name == "Vessel");
    }

    [Fact]
    public void ReadsAFomThatUsesANamespacePrefix() {
        const string prefixed = """
            <?xml version="1.0" encoding="UTF-8"?>
            <hbr:objectModel xmlns:hbr="http://standards.ieee.org/IEEE1516-2010">
              <hbr:objects>
                <hbr:objectClass>
                  <hbr:name>HLAobjectRoot</hbr:name>
                  <hbr:objectClass>
                    <hbr:name>Crane</hbr:name>
                    <hbr:attribute><hbr:name>BoomAngle</hbr:name><hbr:dataType>AngleDegrees</hbr:dataType></hbr:attribute>
                  </hbr:objectClass>
                </hbr:objectClass>
              </hbr:objects>
            </hbr:objectModel>
            """;

        var document = ParseXml(prefixed);

        Assert.Equal(FomStandard.Ieee1516_2010, document.Standard);
        Assert.Equal(2, document.AllObjectClasses().Count);
        var crane = document.AllObjectClasses().Single(c => c.Name == "Crane");
        Assert.Equal("AngleDegrees", Assert.Single(crane.Attributes).DataType);
    }

    [Fact]
    public void MalformedXmlIsReportedAsADiagnosticRatherThanAnException() {
        var document = ParseXml("<objectModel><objects><objectClass></objects></objectModel>");

        Assert.True(document.HasErrors);
        Assert.Contains(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void FedParserAcceptsQuotedNamesCommentsAndMissingOrderTokens() {
        const string fed = """
            ;; a hand-written FED
            (FED
              (Federation "Harbour Operations")   ;; quoted, with a space
              (FEDversion v1.3)
              (objects
                (class ObjectRoot
                  (attribute privilegeToDelete reliable receive)
                  (class "Container Ship"
                    (attribute Callsign reliable)          ;; order token omitted
                    (attribute Heading best_effort timestamp)
                  )
                )
              )
              (interactions
                (class InteractionRoot BEST_EFFORT RECEIVE
                  (class AssignBerth RELIABLE TIMESTAMP
                    (parameter BerthNumber)
                  )
                )
              )
            )
            """;

        var document = ParseFed(fed);

        Assert.False(document.HasErrors, string.Join(" | ", document.Diagnostics));
        Assert.Equal("Harbour Operations", document.Identification.Name);
        Assert.Equal("v1.3", document.Identification.Version);

        var ship = document.AllObjectClasses().Single(c => c.Name == "Container Ship");
        Assert.Equal("ObjectRoot.Container Ship", ship.QualifiedName);
        Assert.Equal(2, ship.Attributes.Count);

        // The attribute missing its order token still parses, and says so.
        Assert.Null(ship.Attributes.Single(a => a.Name == "Callsign").Order);
        Assert.Contains(document.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Warning && d.Message.IndexOf("Callsign", StringComparison.Ordinal) >= 0);

        var assignBerth = document.AllInteractionClasses().Single(c => c.Name == "AssignBerth");
        Assert.Equal("InteractionRoot.AssignBerth", assignBerth.QualifiedName);
        Assert.Equal("BerthNumber", Assert.Single(assignBerth.Parameters).Name);
    }

    [Fact]
    public void FedParserNeverThrowsOnGarbage() {
        var document = ParseFed("(((( this is not a FED file at all ");

        Assert.NotNull(document);
        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.NotEmpty(document.Diagnostics);
    }

    /// <summary>A 1516 FOM that someone saved with a .fed extension must still be read as XML.</summary>
    [Fact]
    public void XmlContentBeatsAFedExtension() {
        Assert.Equal(FomStandard.Ieee1516_2010,
            FomFileParser.DetectStandardFromContent(HarbourFom(NamespaceDeclaration(Ieee2010Namespace)), ".fed"));
    }

    /// <summary>A FED saved as .xml must still be read as FED.</summary>
    [Fact]
    public void FedContentBeatsAnXmlExtension() {
        Assert.Equal(FomStandard.Hla13,
            FomFileParser.DetectStandardFromContent("(FED (Federation Harbour) (FEDversion v1.3)", ".xml"));
    }
}
