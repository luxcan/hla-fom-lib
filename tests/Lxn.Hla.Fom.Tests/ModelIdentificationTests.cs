using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The immutable <see cref="ModelIdentification"/>, its builder, structured
/// <see cref="ModelReference"/>s and the copy-with flow through
/// <see cref="FomDocument.WithIdentification"/>.
/// </summary>
public sealed class ModelIdentificationTests {
    // ---- builder -------------------------------------------------------------------------------

    [Fact]
    public void BuildCopiesEveryValue() {
        var builder = FullBuilder();

        var identification = builder.Build();

        Assert.Equal(
            new[] { "Harbour", "FOM", "2.0", "2026-01-01", "Unclassified", "None", "Ports", "Shipping", "A harbour.", "Tests", "Other", "glyph" },
            new[] {
                identification.Name, identification.Type, identification.Version, identification.ModificationDate,
                identification.SecurityClassification, identification.ReleaseRestriction, identification.Purpose,
                identification.ApplicationDomain, identification.Description, identification.UseLimitation,
                identification.Other, identification.Glyph,
            });
        Assert.Equal(new[] { "harbour", "tugs" }, identification.Keywords);
        Assert.Equal(new[] { "Primary: Harbour master" }, identification.PointsOfContact);
        Assert.Equal(new[] { "Created." }, identification.UseHistory);
        Assert.Equal(new[] { "Dependency: HarbourBase" }, identification.References.Select(r => r.ToString()));
    }

    [Fact]
    public void ABuiltIdentificationDoesNotSeeLaterBuilderChanges() {
        var builder = FullBuilder();
        var identification = builder.Build();

        builder.Name = "Changed";
        builder.Keywords.Clear();
        builder.References.Add(new ModelReference(null, "late"));

        Assert.Equal("Harbour", identification.Name);
        Assert.Equal(2, identification.Keywords.Count);
        Assert.Single(identification.References);
    }

    [Fact]
    public void TheListsCannotBeChangedThroughACast() {
        var identification = FullBuilder().Build();

        Assert.Throws<NotSupportedException>(() => ((IList<string>)identification.Keywords).Add("late"));
        Assert.Throws<NotSupportedException>(() => ((IList<ModelReference>)identification.References).Clear());
    }

    [Fact]
    public void ToBuilderCopiesEveryValueAndLeavesTheOriginalAlone() {
        var original = FullBuilder().Build();

        var builder = original.ToBuilder();
        var copy = builder.Build();
        builder.Name = "Changed";
        builder.UseHistory.Add("Edited.");

        Assert.NotSame(original, copy);
        Assert.Equal(Describe(original), Describe(copy));
        Assert.Equal("Harbour", original.Name);
        Assert.Equal(new[] { "Created." }, original.UseHistory);
    }

    [Fact]
    public void AnEmptyBuilderBuildsTheEmptyIdentification() {
        var empty = new ModelIdentificationBuilder().Build();

        Assert.Null(empty.Name);
        Assert.Empty(empty.Keywords);
        Assert.Empty(empty.PointsOfContact);
        Assert.Empty(empty.UseHistory);
        Assert.Empty(empty.References);
    }

    [Fact]
    public void TheBuilderListsRefuseNull() {
        var builder = new ModelIdentificationBuilder();
        builder.Keywords.Add("harbour");

        Assert.Throws<ArgumentNullException>(() => builder.Keywords.Add(null!));
        Assert.Throws<ArgumentNullException>(() => builder.PointsOfContact.Insert(0, null!));
        Assert.Throws<ArgumentNullException>(() => builder.Keywords[0] = null!);
        Assert.Throws<ArgumentNullException>(() => builder.UseHistory.Add(null!));
        Assert.Throws<ArgumentNullException>(() => builder.References.Add(null!));
    }

    // ---- ModelReference ------------------------------------------------------------------------

    [Theory]
    [InlineData("Dependency", "HarbourBase", "Dependency: HarbourBase")]
    [InlineData(null, "HarbourBase", "HarbourBase")]
    [InlineData("", "HarbourBase", "HarbourBase")]
    [InlineData("   ", "HarbourBase", "HarbourBase")]
    [InlineData("Dependency", "", "Dependency")]
    [InlineData("Dependency", "  ", "Dependency")]
    [InlineData(null, "", "")]
    public void ToStringJoinsTypeAndIdentificationSkippingABlankPart(string? type, string identification, string expected) {
        var reference = new ModelReference(type, identification);

        Assert.Equal(expected, reference.ToString());
        Assert.Equal(type, reference.Type);
        Assert.Equal(identification, reference.Identification);
    }

    [Fact]
    public void AFlatReferenceRoundTripsAsAnUntypedReference() {
        const string flat = "Dependency: HarbourBase; Standard: SISO-STD-001.1-2015";

        Assert.Equal(flat, new ModelReference(null, flat).ToString());
    }

    [Fact]
    public void ANullIdentificationIsRejected() =>
        Assert.Throws<ArgumentNullException>("identification", () => new ModelReference("Dependency", null!));

    // ---- the XML reader ------------------------------------------------------------------------

    [Fact]
    public void TheReaderKeepsReferencesStructuredAndTheirJoinIsTodaysFlatText() {
        var document = ParseXml("""
            <modelIdentification>
              <name>Harbour</name>
              <reference><type>Dependency</type><identification>HarbourBase</identification></reference>
              <reference><type>Standard</type><identification>SISO-STD-001.1-2015</identification></reference>
              <reference><identification>Only an identification</identification></reference>
              <reference><type>OnlyAType</type></reference>
              <reference>Bare text</reference>
            </modelIdentification>
            """);

        var references = document.Identification.References;

        Assert.Equal(
            new[] { "Dependency=HarbourBase", "Standard=SISO-STD-001.1-2015", "<null>=Only an identification", "OnlyAType=", "<null>=Bare text" },
            references.Select(r => (r.Type ?? "<null>") + "=" + r.Identification));
        Assert.Equal(
            "Dependency: HarbourBase; Standard: SISO-STD-001.1-2015; Only an identification; OnlyAType; Bare text",
            Flatten(document.Identification));
    }

    [Fact]
    public void TheReaderFallsBackToAReferenceAttribute() {
        var document = ParseXml("""
            <modelIdentification reference="Harbour handbook">
              <name>Harbour</name>
            </modelIdentification>
            """);

        var reference = Assert.Single(document.Identification.References);
        Assert.Null(reference.Type);
        Assert.Equal("Harbour handbook", Flatten(document.Identification));
    }

    [Fact]
    public void ADocumentWithoutReferencesFlattensToNull() {
        var document = ParseXml("<modelIdentification><name>Harbour</name></modelIdentification>");

        Assert.Empty(document.Identification.References);
        Assert.Null(Flatten(document.Identification));
    }

    // ---- WithIdentification --------------------------------------------------------------------

    [Fact]
    public void AnEditedIdentificationGoesThroughWithIdentification() {
        var merged = FomLoader.Load(
            TestFiles.Path("Loader", "harbour-base.xml"), TestFiles.Path("Loader", "harbour-cranes.xml")).Document;
        var dependency = ParseXml("""
            <modelIdentification>
              <name>HarbourCranes</name>
              <reference><type>Dependency</type><identification>HarbourBase</identification></reference>
              <reference><type>Standard</type><identification>SISO-STD-001.1-2015</identification></reference>
            </modelIdentification>
            """).Identification;
        merged = merged.WithIdentification(dependency);

        // Rename the merged document, drop its dependency references and note a use.
        var builder = merged.Identification.ToBuilder();
        builder.Name = "Harbour (merged)";
        foreach (var reference in builder.References.Where(r => string.Equals(r.Type, "Dependency", StringComparison.OrdinalIgnoreCase)).ToList()) {
            builder.References.Remove(reference);
        }

        builder.UseHistory.Add("Merged for the harbour trial.");
        var edited = merged.WithIdentification(builder.Build());

        Assert.Equal("Harbour (merged)", edited.Identification.Name);
        Assert.Equal("Standard: SISO-STD-001.1-2015", Flatten(edited.Identification));
        Assert.Equal(new[] { "Merged for the harbour trial." }, edited.Identification.UseHistory);
        Assert.Equal("HarbourCranes", merged.Identification.Name);
        Assert.Equal(2, merged.Identification.References.Count);
    }

    [Fact]
    public void WithIdentificationSharesEverythingElseAndStaysSealed() {
        var original = FomLoader.Load(TestFiles.Path("Loader", "harbour.fed"), TestFiles.Path("Loader", "harbour.omt")).Document;
        var identification = new ModelIdentificationBuilder { Name = "Renamed" }.Build();

        var edited = original.WithIdentification(identification);

        Assert.NotSame(original, edited);
        Assert.True(edited.IsSealed);
        Assert.Same(identification, edited.Identification);
        Assert.Equal((original.Standard, original.SourcePath, original.SourceNamespace), (edited.Standard, edited.SourcePath, edited.SourceNamespace));
        Assert.Same(original.ObjectClasses, edited.ObjectClasses);
        Assert.Same(original.InteractionClasses, edited.InteractionClasses);
        Assert.Same(original.DataTypes, edited.DataTypes);
        Assert.Same(original.RoutingSpaces, edited.RoutingSpaces);
        Assert.Same(original.Diagnostics, edited.Diagnostics);
        Assert.Same(original.Time, edited.Time);
        Assert.Same(original.AllObjectClasses(), edited.AllObjectClasses());
        Assert.Equal((original.HasErrors, original.IsEmpty, original.AttributeCount, original.ParameterCount),
            (edited.HasErrors, edited.IsEmpty, edited.AttributeCount, edited.ParameterCount));
        Assert.True(edited.TryGetObjectClass("Vessel.Tug", out var tug));
        Assert.True(original.TryGetObjectClass("Vessel.Tug", out var originalTug));
        Assert.Same(originalTug, tug);
        Assert.NotEqual("Renamed", original.Identification.Name);
        Assert.Throws<InvalidOperationException>(() => edited.ObjectClasses.Add(new FomObjectClass("Late")));
    }

    [Fact]
    public void WithIdentificationRejectsNull() {
        var document = new FomDocumentBuilder(FomStandard.Ieee1516_2010).Build();

        Assert.Throws<ArgumentNullException>("identification", () => document.WithIdentification(null!));
    }

    [Fact]
    public void WithIdentificationRefusesADocumentStillBeingAssembled() {
        var unsealed = new FomDocument();

        Assert.Throws<InvalidOperationException>(() => unsealed.WithIdentification(new ModelIdentificationBuilder().Build()));
    }

    // ---- helpers -------------------------------------------------------------------------------

    /// <summary>The references as one flat text: joined with "; ", or null when there are none.</summary>
    private static string? Flatten(ModelIdentification identification) =>
        identification.References.Count == 0 ? null : string.Join("; ", identification.References.Select(r => r.ToString()));

    private static FomDocument ParseXml(string modelIdentification) {
        var document = new Ieee1516XmlParser().Parse(new StringReader(
            "<objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\">" + modelIdentification + "</objectModel>"));
        document.Seal();
        return document;
    }

    private static ModelIdentificationBuilder FullBuilder() {
        var builder = new ModelIdentificationBuilder {
            Name = "Harbour",
            Type = "FOM",
            Version = "2.0",
            ModificationDate = "2026-01-01",
            SecurityClassification = "Unclassified",
            ReleaseRestriction = "None",
            Purpose = "Ports",
            ApplicationDomain = "Shipping",
            Description = "A harbour.",
            UseLimitation = "Tests",
            Other = "Other",
            Glyph = "glyph",
        };
        builder.Keywords.Add("harbour");
        builder.Keywords.Add("tugs");
        builder.PointsOfContact.Add("Primary: Harbour master");
        builder.UseHistory.Add("Created.");
        builder.References.Add(new ModelReference("Dependency", "HarbourBase"));
        return builder;
    }

    private static string Describe(ModelIdentification id) => string.Join(
        "|",
        new[] {
            id.Name, id.Type, id.Version, id.ModificationDate, id.SecurityClassification, id.ReleaseRestriction,
            id.Purpose, id.ApplicationDomain, id.Description, id.UseLimitation, id.Other, id.Glyph,
            string.Join(";", id.Keywords), string.Join(";", id.PointsOfContact), string.Join(";", id.UseHistory),
            string.Join(";", id.References.Select(r => r.Type + "=" + r.Identification)),
        });
}
