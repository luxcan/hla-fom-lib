using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// HLA 1.3 OMT documents (.omt). Unlike a FED, an OMT carries the attribute table, so a 1.3 model
/// read from one has real datatypes, sharing and descriptions.
/// </summary>
/// <remarks>
/// The files under <c>TestData/Omt</c> describe a small invented container harbour. The <c>.omt</c>
/// and the <c>.fed</c> describe the same federation; the OMT lists its classes flat and builds the
/// tree from <c>SuperClass</c> / <c>SuperInteraction</c> pointers, and declares one interaction before
/// its parent on purpose.
/// </remarks>
public sealed class OmtParserTests {
    private const string Folder = "Omt";

    [Fact]
    public void DetectStandard_OmtFile_IsHla13() {
        Assert.Equal(FomStandard.Hla13, FomLoader.DetectStandard(TestFiles.Path(Folder, "harbour.omt")));
    }

    [Fact]
    public void ParseFile_WellFormedOmt_ReadsWithoutErrorsOrWarnings() {
        var document = ParseHarbourOmt();

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.False(document.HasErrors, Describe(document.Diagnostics));
        Assert.DoesNotContain(document.Diagnostics, d => d.Severity != DiagnosticSeverity.Info);
        Assert.Contains(document.Diagnostics, d => d.Message.IndexOf("DIF HLA-OMT", StringComparison.Ordinal) >= 0);

        Assert.Equal(4, document.AllObjectClasses().Count);
        Assert.Equal(4, document.AttributeCount);
        Assert.Equal(3, document.AllInteractionClasses().Count);
        Assert.Equal(3, document.ParameterCount);
        Assert.Equal(2, document.DataTypes.AllDataTypes().Count);
    }

    /// <summary>The reason to read an OMT at all: a 1.3 model that actually has types.</summary>
    [Fact]
    public void ParseFile_Omt_CarriesDatatypesAndMetadataThatAFedLacks() {
        var fed = FomFileParser.ParseFile(TestFiles.Path(Folder, "harbour.fed"));
        var omt = ParseHarbourOmt();

        Assert.True(fed.DataTypes.IsEmpty, "a FED has no datatype table");
        Assert.NotEmpty(omt.DataTypes.FixedRecordDataTypes);
        Assert.NotEmpty(omt.DataTypes.EnumeratedDataTypes);

        var attributes = omt.AllObjectClasses().SelectMany(c => c.Attributes).ToList();
        Assert.All(attributes, a => Assert.False(string.IsNullOrWhiteSpace(a.DataType)));

        var berth = FindAttribute(omt, "Vessel.ContainerShip.Berth");
        Assert.Equal("BerthPosition", berth.DataType);
        Assert.Equal("1", berth.CardinalityText);
        Assert.Equal("N/A", berth.Units);
        Assert.Equal("Conditional", berth.UpdateType);
        Assert.Equal("On berth change", berth.UpdateCondition);
        Assert.Equal("DivestAcquire", berth.Ownership);
        Assert.Equal("PublishSubscribe", berth.Sharing);
        Assert.Equal("reliable", berth.Transportation);
        Assert.Equal("receive", berth.Order);
        Assert.Equal("Current berth", berth.Semantics);

        Assert.Equal("deg", FindAttribute(omt, "Crane.BoomAngle").Units);

        // Sharing, which a FED cannot express at all.
        Assert.All(fed.AllObjectClasses(), c => Assert.Null(c.Sharing));
        Assert.Equal("PublishSubscribe", FindClass(omt, "Vessel").Sharing);
        Assert.Equal("Subscribe", FindClass(omt, "Vessel.ContainerShip").Sharing);
        Assert.Equal("Publish", FindClass(omt, "Crane").Sharing);
        Assert.Equal("PublishSubscribe", FindInteraction(omt, "CargoMove").Sharing);
    }

    [Fact]
    public void ParseFile_ValuesWithNoteReferences_KeepTheValueAndRecordTheNoteNumbers() {
        var omt = ParseHarbourOmt();

        // A name written as (Name "ContainerShip" [2]) must not become "ContainerShip [2]".
        Assert.All(omt.AllObjectClasses(), c => {
            Assert.DoesNotContain("[", c.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("]", c.Name, StringComparison.Ordinal);
        });
        Assert.All(omt.DataTypes.AllDataTypes(), d => {
            Assert.DoesNotContain("[", d.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("]", d.Name, StringComparison.Ordinal);
        });

        Assert.Equal("2", FindClass(omt, "Vessel.ContainerShip").Notes);
        Assert.Equal("1", Assert.Single(omt.DataTypes.FixedRecordDataTypes).Notes);
        Assert.Equal("1, 2", FindAttribute(omt, "Vessel.ContainerShip.Berth").Notes);

        // A class does not inherit the references of its attributes.
        Assert.Null(FindClass(omt, "Vessel").Notes);

        Assert.Equal(new string?[] { "1", "2" }, omt.Notes.Select(n => n.Label));
        Assert.Equal("Quay positions are measured from the north end.", omt.Notes[0].Text);
    }

    /// <summary>
    /// The .fed and the .omt describe the same federation. The FED hangs everything under the 1.3
    /// roots; once those are set aside the class and interaction trees line up element for element.
    /// </summary>
    [Fact]
    public void ParseFile_FedAndOmtOfTheSameFederation_DescribeTheSameTreeBelowTheRoots() {
        var fed = FomFileParser.ParseFile(TestFiles.Path(Folder, "harbour.fed"));
        var omt = ParseHarbourOmt();

        var fedObjectRoot = Assert.Single(fed.ObjectClasses);
        Assert.Equal(HlaWellKnownNames.Hla13ObjectRoot, fedObjectRoot.Name);
        var fedClasses = fed.AllObjectClasses().Where(c => c.Parent is not null).ToList();

        Assert.Equal(
            Sorted(omt.AllObjectClasses().Select(c => c.QualifiedName)),
            Sorted(fedClasses.Select(c => BelowRoot(c.QualifiedName, HlaWellKnownNames.Hla13ObjectRoot))));
        Assert.Equal(
            Sorted(omt.AllObjectClasses().SelectMany(c => c.Attributes).Select(a => a.QualifiedName)),
            Sorted(fedClasses.SelectMany(c => c.Attributes)
                .Select(a => BelowRoot(a.QualifiedName, HlaWellKnownNames.Hla13ObjectRoot))));

        var fedInteractionRoot = Assert.Single(fed.InteractionClasses);
        Assert.Equal(HlaWellKnownNames.Hla13InteractionRoot, fedInteractionRoot.Name);
        var fedInteractions = fed.AllInteractionClasses().Where(c => c.Parent is not null).ToList();

        Assert.Equal(
            Sorted(omt.AllInteractionClasses().Select(c => c.QualifiedName)),
            Sorted(fedInteractions.Select(c => BelowRoot(c.QualifiedName, HlaWellKnownNames.Hla13InteractionRoot))));
        Assert.Equal(
            Sorted(omt.AllInteractionClasses().SelectMany(c => c.Parameters).Select(p => p.QualifiedName)),
            Sorted(fedInteractions.SelectMany(c => c.Parameters)
                .Select(p => BelowRoot(p.QualifiedName, HlaWellKnownNames.Hla13InteractionRoot))));
    }

    /// <summary>A standalone OMT keeps OMT-rooted names: no <c>ObjectRoot.</c> prefix and no MOM.</summary>
    [Fact]
    public void ParseFile_StandaloneOmt_RootsClassNamesAtTheTopmostClass() {
        var omt = ParseHarbourOmt();

        Assert.Equal(new[] { "Vessel", "Crane" }, omt.ObjectClasses.Select(c => c.QualifiedName));
        Assert.Equal(
            new[] { "Vessel", "Vessel.ContainerShip", "Vessel.ContainerShip.Feeder", "Crane" },
            omt.AllObjectClasses().Select(c => c.QualifiedName));

        var feeder = FindClass(omt, "Vessel.ContainerShip.Feeder");
        Assert.Equal("Feeder", feeder.Name);
        Assert.Same(FindClass(omt, "Vessel.ContainerShip"), feeder.Parent);
        Assert.Equal("Vessel.ContainerShip.TeuCapacity", FindAttribute(omt, "Vessel.ContainerShip.TeuCapacity").QualifiedName);

        Assert.DoesNotContain(omt.AllObjectClasses(), c =>
            c.QualifiedName.StartsWith(HlaWellKnownNames.Hla13ObjectRoot, StringComparison.Ordinal)
            || c.Name.Equals(HlaWellKnownNames.Hla13Manager, StringComparison.Ordinal));
        Assert.DoesNotContain(omt.AllObjectClasses().SelectMany(c => c.Attributes), a =>
            a.Name.Equals(HlaWellKnownNames.Hla13PrivilegeToDelete, StringComparison.Ordinal));
    }

    /// <summary>The OMT declares Twistlock before Lift and CargoMove; the pointers still build the tree.</summary>
    [Fact]
    public void ParseFile_SuperInteractionPointers_ResolveNestedInteractionNames() {
        var omt = ParseHarbourOmt();

        var cargoMove = Assert.Single(omt.InteractionClasses);
        Assert.Equal("CargoMove", cargoMove.QualifiedName);
        Assert.Null(cargoMove.Parent);

        var lift = FindInteraction(omt, "CargoMove.Lift");
        Assert.Same(cargoMove, lift.Parent);

        var twistlock = FindInteraction(omt, "CargoMove.Lift.Twistlock");
        Assert.Same(lift, twistlock.Parent);
        Assert.Equal("Twistlock", twistlock.Name);

        var locked = Assert.Single(twistlock.Parameters);
        Assert.Equal("CargoMove.Lift.Twistlock.Locked", locked.QualifiedName);
        Assert.Equal("boolean", locked.DataType);

        Assert.Equal("Subscribe", twistlock.Sharing);
        Assert.Equal("Publish", lift.Sharing);
        Assert.Equal("timestamp", twistlock.Order);
    }

    [Fact]
    public void ParseFile_SuperPointersThatCannotResolve_AreRootedWithWarnings() {
        var omt = FomFileParser.ParseFile(TestFiles.Path(Folder, "dangling-super.omt"));

        Assert.False(omt.HasErrors, Describe(omt.Diagnostics));

        // A SuperClass that names no declared ID: the class becomes a root.
        Assert.Equal(new[] { "Vessel", "Tug" }, omt.ObjectClasses.Select(c => c.QualifiedName));
        Assert.Null(FindClass(omt, "Tug").Parent);
        Assert.Contains(omt.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Warning
            && d.Message.IndexOf("Tug", StringComparison.Ordinal) >= 0
            && d.Message.IndexOf("(SuperClass 7)", StringComparison.Ordinal) >= 0);

        // A SuperInteraction that names the interaction itself: also a root.
        Assert.Equal("Tow", Assert.Single(omt.InteractionClasses).QualifiedName);
        Assert.Contains(omt.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Warning
            && d.Message.IndexOf("Tow", StringComparison.Ordinal) >= 0
            && d.Message.IndexOf("its own", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void ParseFile_ComplexDataType_BecomesAFixedRecordWithItsComponentsAsFields() {
        var omt = ParseHarbourOmt();

        var record = Assert.Single(omt.DataTypes.FixedRecordDataTypes);
        Assert.Equal("BerthPosition", record.Name);
        Assert.Equal("BerthPosition", record.QualifiedName);

        Assert.Equal(new[] { "QuayMetre", "Side" }, record.Fields.Select(f => f.Name));
        Assert.Equal(new[] { "BerthPosition.QuayMetre", "BerthPosition.Side" }, record.Fields.Select(f => f.QualifiedName));
        Assert.Equal(new string?[] { "float", "QuaySide" }, record.Fields.Select(f => f.DataType));

        // The description leads the semantics; the 1.3 measurement columns may follow it.
        Assert.NotNull(record.Fields[0].Semantics);
        Assert.StartsWith("Distance from the north end of the quay", record.Fields[0].Semantics, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseFile_EnumeratedDataType_KeepsEnumeratorsAndTheirValues() {
        var omt = ParseHarbourOmt();

        var enumerated = Assert.Single(omt.DataTypes.EnumeratedDataTypes);
        Assert.Equal("QuaySide", enumerated.Name);
        Assert.Equal("QuaySide", enumerated.QualifiedName);

        // HLA 1.3 has no representation column for an enumeration.
        Assert.Null(enumerated.Representation);

        Assert.Equal(new[] { "Port", "Starboard" }, enumerated.Enumerators.Select(e => e.Name));
        Assert.Equal(new[] { "QuaySide.Port", "QuaySide.Starboard" }, enumerated.Enumerators.Select(e => e.QualifiedName));
        Assert.Equal(new string?[] { "0", "1" }, enumerated.Enumerators.Select(e => e.Values));
    }

    [Fact]
    public void ParseFile_OmtHeader_FillsTheIdentification() {
        var identification = ParseHarbourOmt().Identification;

        Assert.Equal("HarbourOps", identification.Name);
        Assert.Equal("0.1", identification.Version);
        Assert.Equal("FOM", identification.Type);
        Assert.Equal("Test object model of a small container harbour", identification.Purpose);
        Assert.Equal("Logistics", identification.ApplicationDomain);
        Assert.Equal(identification.Purpose, identification.Description);
    }

    private static FomDocument ParseHarbourOmt() => FomFileParser.ParseFile(TestFiles.Path(Folder, "harbour.omt"));

    private static FomObjectClass FindClass(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllObjectClasses(), c => c.QualifiedName == qualifiedName);

    private static FomInteractionClass FindInteraction(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllInteractionClasses(), c => c.QualifiedName == qualifiedName);

    private static FomAttribute FindAttribute(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllObjectClasses().SelectMany(c => c.Attributes), a => a.QualifiedName == qualifiedName);

    private static string BelowRoot(string qualifiedName, string root) {
        var prefix = root + ".";
        Assert.StartsWith(prefix, qualifiedName, StringComparison.Ordinal);
        return qualifiedName.Substring(prefix.Length);
    }

    private static List<string> Sorted(IEnumerable<string> names) =>
        names.OrderBy(n => n, StringComparer.Ordinal).ToList();

    private static string Describe(IEnumerable<FomDiagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(d => d.ToString()));
}
