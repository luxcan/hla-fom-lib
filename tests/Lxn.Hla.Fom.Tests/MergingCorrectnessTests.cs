using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The merging fixes: no shared rows, datatype conflicts, structured and complete conflict
/// lists, diagnostics owned by the mergers, the strict IEEE 1516 option and input validation.
/// </summary>
public sealed class MergingCorrectnessTests {
    private const string Folder = "Merging";

    // ------------------------------------------------------------ rows are copied, not shared

    [Fact]
    public void ModuleMergeCopiesEveryTableRowInsteadOfSharingIt() {
        var module = Module("tables");
        module.Dimensions.Add(new FomDimension { Name = "BerthZone", UpperBound = "12" });
        module.Transportations.Add(new FomTransportation { Name = "Radio", Reliable = "No" });
        module.Synchronizations.Add(new FomSynchronization { Name = "HighTide", Capability = "Register" });
        module.UpdateRates.Add(new FomUpdateRate { Name = "Gauge", Rate = "1" });
        module.Switches.Add(new FomSwitch { Name = "AutoProvide", IsEnabled = "Enabled" });
        module.Tags.Add(new FomTag { Name = "UpdateReflectTag", DataType = "HLAunicodeString" });
        module.RoutingSpaces.Add(new FomRoutingSpace { Name = "Quay" });
        module.RoutingSpaces[0].Dimensions.Add("BerthZone");
        module.Notes.Add(new FomNote { Name = "N1", Text = "Tides follow the moon." });
        module.Time = new FomTime { TimeStampDataType = "HLAfloat64Time" };

        var merged = FomModuleMerger.Merge(new[] { module });

        Assert.NotSame(module.Dimensions[0], Assert.Single(merged.Dimensions));
        Assert.NotSame(module.Transportations[0], Assert.Single(merged.Transportations));
        Assert.NotSame(module.Synchronizations[0], Assert.Single(merged.Synchronizations));
        Assert.NotSame(module.UpdateRates[0], Assert.Single(merged.UpdateRates));
        Assert.NotSame(module.Switches[0], Assert.Single(merged.Switches));
        Assert.NotSame(module.Tags[0], Assert.Single(merged.Tags));
        Assert.NotSame(module.RoutingSpaces[0], Assert.Single(merged.RoutingSpaces));
        Assert.NotSame(module.RoutingSpaces[0].Dimensions, merged.RoutingSpaces[0].Dimensions);
        Assert.NotSame(module.Notes[0], Assert.Single(merged.Notes));
        Assert.NotSame(module.Time, merged.Time);
    }

    [Fact]
    public void ModuleMergeCopiesKeepEveryValue() {
        var module = Module("tables");
        module.Dimensions.Add(new FomDimension {
            Name = "BerthZone",
            DataType = "BerthIndex",
            UpperBound = "12",
            Normalization = "linear",
            Value = "[0..12)",
        });
        module.Switches.Add(new FomSwitch { Name = "AutoProvide", IsEnabled = "Enabled", ResignSwitch = "No" });
        module.Synchronizations.Add(new FomSynchronization { Name = "HighTide", Capability = "Register", DataType = "TideHeight" });

        var merged = FomModuleMerger.Merge(new[] { module });

        var dimension = Assert.Single(merged.Dimensions);
        Assert.Equal(("BerthIndex", "12", "linear", "[0..12)"),
            (dimension.DataType, dimension.UpperBound, dimension.Normalization, dimension.Value));
        Assert.Equal(("Enabled", "No"), (merged.Switches[0].IsEnabled, merged.Switches[0].ResignSwitch));
        Assert.Equal(("Register", "TideHeight"), (merged.Synchronizations[0].Capability, merged.Synchronizations[0].DataType));
    }

    [Fact]
    public void TheMergedDocumentSharesNoRowsWithItsInputs() {
        var module = Module("tables");
        module.Transportations.Add(new FomTransportation { Name = "Radio", Reliable = "No" });
        module.RoutingSpaces.Add(new FomRoutingSpace { Name = "Quay" });

        var merged = FomModuleMerger.Merge(new[] { module, Module("extension") });

        // The merged document is sealed, so sharing a row would freeze the input's lists too.
        Assert.NotSame(module.Transportations[0], merged.Transportations[0]);
        Assert.NotSame(module.RoutingSpaces[0], merged.RoutingSpaces[0]);
        module.RoutingSpaces[0].Dimensions.Add("BerthZone");
        Assert.Empty(merged.RoutingSpaces[0].Dimensions);
    }

    [Fact]
    public void ARowNamedByTwoModulesIsTakenFromTheFirst() {
        var first = Module("first");
        first.Transportations.Add(new FomTransportation { Name = "Radio", Reliable = "No" });
        var second = Module("second");
        second.Transportations.Add(new FomTransportation { Name = "Radio", Reliable = "Yes" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Equal("No", Assert.Single(merged.Transportations).Reliable);
    }

    [Fact]
    public void Hla13MergeCopiesTheFedsTableRows() {
        var fed = new FomDocument { Standard = FomStandard.Hla13 };
        fed.Transportations.Add(new FomTransportation { Name = "Radio", Reliable = "No" });
        fed.Tags.Add(new FomTag { Name = "Tag", DataType = "HLAopaqueData" });
        fed.RoutingSpaces.Add(new FomRoutingSpace { Name = "Quay" });

        var merged = Hla13FomMerger.Merge(fed, new FomDocument { Standard = FomStandard.Hla13 });

        Assert.NotSame(fed.Transportations[0], Assert.Single(merged.Transportations));
        Assert.Equal("No", merged.Transportations[0].Reliable);
        Assert.NotSame(fed.Tags[0], Assert.Single(merged.Tags));
        Assert.NotSame(fed.RoutingSpaces[0], Assert.Single(merged.RoutingSpaces));
    }

    // ------------------------------------------------------------ datatype conflicts

    [Fact]
    public void ADatatypeDefinedDifferentlyIsAConflictNamingBothModulesAndTheFirstIsKept() {
        var first = Module("Tides");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE", Units = "m" });
        var second = Module("TidesImperial");
        second.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat32BE", Units = "ft" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, conflict.Code);
        Assert.Equal("TideHeight", conflict.Subject);
        Assert.Equal(new[] { "Tides", "TidesImperial" }, conflict.RelatedElements);
        Assert.StartsWith("Datatype 'TideHeight'", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("'Tides'", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("'TidesImperial'", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("representation 'HLAfloat64BE' then 'HLAfloat32BE'", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("units 'm' then 'ft'", conflict.Message, StringComparison.Ordinal);

        var kept = Assert.Single(merged.DataTypes.SimpleDataTypes);
        Assert.Equal("HLAfloat64BE", kept.Representation);
    }

    [Fact]
    public void AnIdenticalDatatypeRestatementIsNotAConflict() {
        var first = Module("first");
        first.DataTypes.EnumeratedDataTypes.Add(Enumeration("BerthState", ("Free", "0"), ("Taken", "1")));
        var second = Module("second");
        second.DataTypes.EnumeratedDataTypes.Add(Enumeration("BerthState", ("Free", "0"), ("Taken", "1")));

        Assert.Empty(ConflictsOf(new[] { first, second }));
    }

    [Fact]
    public void ADatatypeRestatementThatOnlyRewordsOrOmitsIsNotAConflict() {
        var first = Module("first");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType {
            Name = "TideHeight",
            Representation = "HLAfloat64BE",
            Units = "m",
            Semantics = "Water level.",
        });
        var second = Module("second");
        second.DataTypes.SimpleDataTypes.Add(new SimpleDataType {
            Name = "TideHeight",
            Representation = "HLAfloat64BE",
            Semantics = "Height above chart datum.",
        });

        Assert.Empty(ConflictsOf(new[] { first, second }));
    }

    [Fact]
    public void ADatatypeNameInTwoTablesIsAConflictNamingBothTables() {
        var first = Module("first");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "BerthState", Representation = "HLAinteger32BE" });
        var second = Module("second");
        second.DataTypes.EnumeratedDataTypes.Add(Enumeration("BerthState", ("Free", "0")));

        var merged = FomModuleMerger.Merge(new[] { first, second });

        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal("BerthState", conflict.Subject);
        Assert.Equal(
            "Datatype 'BerthState' is defined in the simple datatype table by 'first' and in the enumerated datatype table by 'second'; the first is kept.",
            conflict.Message);
        Assert.Empty(merged.DataTypes.EnumeratedDataTypes);
    }

    [Fact]
    public void DifferentEnumeratorsAreAConflict() {
        var first = Module("first");
        first.DataTypes.EnumeratedDataTypes.Add(Enumeration("BerthState", ("Free", "0"), ("Taken", "1")));
        var second = Module("second");
        second.DataTypes.EnumeratedDataTypes.Add(Enumeration("BerthState", ("Free", "0"), ("Closed", "1")));

        var conflict = Assert.Single(ConflictsOf(new[] { first, second }));

        Assert.Contains("enumerators [Free=0, Taken=1] then [Free=0, Closed=1]", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DifferentRecordFieldsAreAConflict() {
        var first = Module("first");
        first.DataTypes.FixedRecordDataTypes.Add(Record("Mooring", ("Bollard", "HLAinteger32BE")));
        var second = Module("second");
        second.DataTypes.FixedRecordDataTypes.Add(Record("Mooring", ("Bollard", "HLAinteger16BE")));

        var conflict = Assert.Single(ConflictsOf(new[] { first, second }));

        Assert.Contains("fields [Bollard:HLAinteger32BE] then [Bollard:HLAinteger16BE]", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DatatypeConflictsFromFilesAreWarningsOnTheLoadedDocument() {
        var result = FomLoader.Load(TestFile("harbour-tides.xml"), TestFile("harbour-tides-feet.xml"));

        Assert.False(result.HasErrors);
        var warning = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.ModuleMergeConflict);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(FomDiagnosticCategory.ModuleMerge, warning.Category);
        Assert.Null(warning.SourceFile);
        Assert.Null(warning.Snippet);
        Assert.Equal(new[] { TestFile("harbour-tides.xml"), TestFile("harbour-tides-feet.xml") }, warning.RelatedElements);
        Assert.Contains("'harbour-tides.xml' and 'harbour-tides-feet.xml'", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIdenticalDatatypeRestatementFromFilesIsQuiet() {
        var result = FomLoader.Load(TestFile("harbour-tides.xml"), TestFile("harbour-tides-restated.xml"));

        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.ModuleMerge);
    }

    // ------------------------------------------------------------ case policy

    [Fact]
    public void DatatypeNamesDifferingOnlyInCaseAreOneDatatypeAndTheSpellingIsAConflict() {
        var first = Module("Tides");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE", Units = "m" });
        var second = Module("TidesLower");
        second.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "tideheight", Representation = "HLAfloat64BE", Units = "m" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Equal("TideHeight", Assert.Single(merged.DataTypes.SimpleDataTypes).Name);
        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal("TideHeight", conflict.Subject);
        Assert.Equal(new[] { "Tides", "TidesLower" }, conflict.RelatedElements);
        Assert.Contains("name 'TideHeight' then 'tideheight'", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DatatypeNamesDifferingOnlyInCaseAcrossTablesAreACrossTableConflict() {
        var first = Module("first");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE" });
        var second = Module("second");
        second.DataTypes.BasicDataRepresentations.Add(new BasicDataType { Name = "TIDEHEIGHT", Size = "64" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Single(merged.DataTypes.SimpleDataTypes);
        Assert.Empty(merged.DataTypes.BasicDataRepresentations);
        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal("TideHeight", conflict.Subject);
        Assert.Contains("in the simple datatype table", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("by 'second' as 'TIDEHEIGHT'", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DatatypeNamesDifferingOnlyInCaseWithinOneMergedModuleKeepTheFirstQuietly() {
        var first = Module("first");
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE", Units = "m" });
        first.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "tideheight", Representation = "HLAfloat32BE", Units = "ft" });
        var second = Module("second");
        second.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Draught", Representation = "HLAfloat64BE" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Equal(new[] { "TideHeight", "Draught" }, merged.DataTypes.SimpleDataTypes.Select(t => t.Name));
        Assert.Empty(ConflictsOf(merged));
    }

    [Fact]
    public void ClassNamesDifferingOnlyInCaseAreDistinctClasses() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel");
        var second = Module("second");
        Class(second, "HLAobjectRoot.vessel");

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Empty(ConflictsOf(merged));
        Assert.Equal(new[] { "Vessel", "vessel" }, merged.ObjectClasses[0].Children.Select(c => c.Name));
        Assert.True(merged.TryGetObjectClass("HLAobjectRoot.vessel", out var lower));
        Assert.Same(merged.ObjectClasses[0].Children[1], lower);
    }

    [Fact]
    public void AttributeNamesDifferingOnlyInCaseAreDistinctMembers() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("Draught", "Metres"));
        var second = Module("second");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("draught", "Feet"));

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Empty(ConflictsOf(merged));
        var vessel = merged.ObjectClasses[0].Children[0];
        Assert.Equal(new[] { "Draught", "draught" }, vessel.Attributes.Select(a => a.Name));
    }

    // ------------------------------------------------------------ structured conflicts

    [Fact]
    public void AttributeAndParameterConflictsAreDistinguishable() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        Interaction(first, "HLAinteractionRoot.BerthAssigned").Parameters.Add(Parameter("Berth", "BerthIndex"));

        var second = Module("second");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAASCIIstring"));
        Interaction(second, "HLAinteractionRoot.BerthAssigned").Parameters.Add(Parameter("Berth", "HLAinteger16BE"));

        var conflicts = ConflictsOf(new[] { first, second });

        Assert.Equal(2, conflicts.Count);
        var attribute = Assert.Single(conflicts, c => c.Subject == "HLAobjectRoot.Vessel.CallSign");
        Assert.Equal(new[] { "first", "second" }, attribute.RelatedElements);
        Assert.Equal(
            "Attribute 'HLAobjectRoot.Vessel.CallSign' has datatype 'HLAunicodeString' in 'first' but 'HLAASCIIstring' in 'second'; the first is kept.",
            attribute.Message);

        var parameter = Assert.Single(conflicts, c => c.Subject == "HLAinteractionRoot.BerthAssigned.Berth");
        Assert.Equal(
            "Parameter 'HLAinteractionRoot.BerthAssigned.Berth' has datatype 'BerthIndex' in 'first' but 'HLAinteger16BE' in 'second'; the first is kept.",
            parameter.Message);
        Assert.Equal("Warning FOM5001: " + parameter.Message, parameter.ToString());
    }

    [Fact]
    public void AModuleIsNamedByItsFileThenItsModelNameThenItsPosition() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        var fromFile = Module("model name");
        fromFile.SourcePath = System.IO.Path.Combine("modules", "harbour-ascii.xml");
        Class(fromFile, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAASCIIstring"));

        var unnamed = Module("  ");
        Class(unnamed, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAbyte"));

        var conflicts = ConflictsOf(new[] { first, fromFile, unnamed });

        // The related elements name each module by its path, else by the label the message uses.
        Assert.Equal(new[] { fromFile.SourcePath, "module 3" }, conflicts.Select(c => c.RelatedElements[c.RelatedElements.Count - 1]));
        Assert.All(conflicts, c => Assert.Equal("first", c.RelatedElements[0]));
        Assert.Contains("'harbour-ascii.xml'", conflicts[0].Message, StringComparison.Ordinal);
        Assert.Contains("'module 3'", conflicts[1].Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------ complete lists

    [Fact]
    public void EveryConflictIsADiagnosticOfItsOwn() {
        var first = Module("first");
        var second = Module("second");
        for (var i = 1; i <= 60; i++) {
            var name = "Gauge" + i.ToString("00", CultureInfo.InvariantCulture);
            Class(first, "HLAobjectRoot.TideGauge").Attributes.Add(Attribute(name, "TideHeight"));
            Class(second, "HLAobjectRoot.TideGauge").Attributes.Add(Attribute(name, "HLAfloat32BE"));
        }

        var merged = FomModuleMerger.Merge(new[] { first, second });

        var conflicts = ConflictsOf(merged);
        Assert.Equal(60, conflicts.Count);
        Assert.Equal(60, merged.Diagnostics.Count);
        Assert.All(conflicts, c => Assert.Equal(DiagnosticSeverity.Warning, c.Severity));
        Assert.Equal("HLAobjectRoot.TideGauge.Gauge01", conflicts[0].Subject);
        Assert.Equal("HLAobjectRoot.TideGauge.Gauge60", conflicts[59].Subject);
    }

    [Fact]
    public void Hla13MismatchListsAreCompleteInBothDirections() {
        var fed = new FomDocument { Standard = FomStandard.Hla13, SourcePath = "harbour.fed" };
        var root = new FomObjectClass { Name = "ObjectRoot", QualifiedName = "ObjectRoot" };
        fed.ObjectClasses.Add(root);
        var omt = new FomDocument { Standard = FomStandard.Hla13, SourcePath = "harbour.omt" };
        for (var i = 1; i <= 55; i++) {
            var name = "Buoy" + i.ToString("00", CultureInfo.InvariantCulture);
            root.Children.Add(new FomObjectClass { Name = name, QualifiedName = "ObjectRoot." + name, Parent = root });
            omt.ObjectClasses.Add(new FomObjectClass { Name = "Light" + name, QualifiedName = "Light" + name });
        }

        var mismatches = Hla13FomMerger.Merge(fed, omt).Diagnostics.Where(d => d.Code == FomDiagnosticCodes.PairMismatch).ToList();

        var fedOnly = mismatches.Where(d => d.SourceFile == "harbour.fed").ToList();
        var omtOnly = mismatches.Where(d => d.SourceFile == "harbour.omt").ToList();
        Assert.Equal(55, fedOnly.Count);
        Assert.Equal(55, omtOnly.Count);
        Assert.All(fedOnly, d => Assert.StartsWith("ObjectRoot.Buoy", d.Subject, StringComparison.Ordinal));
        Assert.All(fedOnly, d => Assert.Equal(new[] { "harbour.omt" }, d.RelatedElements));
        Assert.All(omtOnly, d => Assert.StartsWith("LightBuoy", d.Subject, StringComparison.Ordinal));
        Assert.All(omtOnly, d => Assert.Equal(new[] { "harbour.fed" }, d.RelatedElements));
    }

    // ------------------------------------------------------------ the merger owns its diagnostics

    [Fact]
    public void ModuleMergeAddsAWarningPerConflictAfterTheModulesOwnDiagnostics() {
        var first = Module("first");
        first.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Content, "first's own note"));
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        var second = Module("second");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAASCIIstring"));

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Equal(
            new[] {
                "first's own note",
                "Attribute 'HLAobjectRoot.Vessel.CallSign' has datatype 'HLAunicodeString' in 'first' but 'HLAASCIIstring' in 'second'; the first is kept.",
            },
            merged.Diagnostics.Select(d => d.Message));
        Assert.Equal(DiagnosticSeverity.Warning, merged.Diagnostics[1].Severity);
        Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, merged.Diagnostics[1].Code);
    }

    [Fact]
    public void ModuleMergeWarnsAboutMixedRevisions() {
        var older = Module("older", FomStandard.Ieee1516_2000);
        var newer = Module("newer", FomStandard.Ieee1516_2010);

        var merged = FomModuleMerger.Merge(new[] { older, newer });

        var warning = Assert.Single(merged.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(FomDiagnosticCodes.MixedRevisions, warning.Code);
        Assert.Equal(FomDiagnosticCategory.ModuleMerge, warning.Category);
        Assert.Null(warning.Subject);
        Assert.Equal(new[] { "older", "newer" }, warning.RelatedElements);
        Assert.Equal(
            "The modules follow different IEEE 1516 revisions (Ieee1516_2000, Ieee1516_2010); the result is labelled Ieee1516_2010, after the last module.",
            warning.Message);
    }

    [Fact]
    public void ACleanModuleMergeAddsNoDiagnostics() {
        var first = Module("first");
        first.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Content, "parsed"));

        var merged = FomModuleMerger.Merge(new[] { first, Module("second") });

        Assert.Equal("parsed", Assert.Single(merged.Diagnostics).Message);
    }

    [Fact]
    public void TheLoaderDoesNotRepeatTheMergersDiagnostics() {
        var result = FomLoader.Load(TestFile("harbour-tides.xml"), TestFile("harbour-tides-feet.xml"));

        Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.ModuleMergeConflict);
    }

    // ------------------------------------------------------------ strict option

    [Fact]
    public void OptionsDefaultToLenient() =>
        Assert.Equal(FomModuleMergeStrictness.Lenient, new FomModuleMergeOptions().Strictness);

    [Fact]
    public void StrictMergeMakesAClassThatDiffersAcrossModulesAnError() {
        var (first, second) = VesselDefinedTwice();

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        var error = Assert.Single(merged.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCodes.StrictMergeViolation, error.Code);
        Assert.Equal(FomDiagnosticCategory.ModuleMerge, error.Category);
        Assert.Equal("HLAobjectRoot.Vessel", error.Subject);
        Assert.Equal(new[] { "first", "second" }, error.RelatedElements);
        Assert.StartsWith("Object class 'HLAobjectRoot.Vessel' in 'second'", error.Message, StringComparison.Ordinal);
        Assert.Contains("attribute 'Draught' added", error.Message, StringComparison.Ordinal);
        Assert.True(merged.HasErrors);

        // The union is still built, exactly as the lenient merge builds it.
        Assert.Equal(2, merged.AttributeCount);
    }

    [Fact]
    public void LenientMergeOfTheSameModulesIsTodaysUnion() {
        var (first, second) = VesselDefinedTwice();

        var merged = FomModuleMerger.Merge(new[] { first, second }, new FomModuleMergeOptions());

        Assert.Empty(merged.Diagnostics);
        Assert.Equal(new[] { "CallSign", "Draught" }, merged.AllObjectClasses()[1].Attributes.Select(a => a.Name));
    }

    [Fact]
    public void StrictMergeAcceptsAScaffoldingDefinition() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        var second = Module("second");
        var scaffold = Class(second, "HLAobjectRoot.Vessel");
        scaffold.Sharing = "Publish";
        Child(scaffold, "Tug").Attributes.Add(Attribute("BollardPull", "HLAfloat32BE"));

        // And the other way round: the base is the scaffolding, the later module the definition.
        var third = Module("third");
        Class(third, "HLAobjectRoot.Crane");
        var fourth = Module("fourth");
        Class(fourth, "HLAobjectRoot.Crane").Attributes.Add(Attribute("Reach", "HLAfloat32BE"));

        var merged = FomModuleMerger.Merge(new[] { first, second, third, fourth }, Strict());

        Assert.Empty(ConflictsOf(merged));
        Assert.False(merged.HasErrors);
    }

    [Fact]
    public void StrictMergeAcceptsAnIdenticalRestatementWhateverItsProse() {
        var first = Module("first");
        var a = Class(first, "HLAobjectRoot.Vessel");
        a.Sharing = "PublishSubscribe";
        a.Semantics = "Anything that floats.";
        a.Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        var second = Module("second");
        var b = Class(second, "HLAobjectRoot.Vessel");
        b.Sharing = "PublishSubscribe";
        b.Semantics = "A vessel in the harbour.";
        b.Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        Assert.Empty(ConflictsOf(new[] { first, second }, Strict()));
    }

    [Fact]
    public void StrictMergeCountsAnUnstatedPropertyAsADifference() {
        var first = Module("first");
        var a = Attribute("CallSign", "HLAunicodeString");
        a.Ownership = "NoTransfer";
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(a);

        var second = Module("second");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        var conflict = Assert.Single(ConflictsOf(new[] { first, second }, Strict()));

        Assert.Contains("attribute 'CallSign' ownership 'NoTransfer' then unstated", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StrictMergeReportsAnInteractionThatDiffersAcrossModules() {
        var first = Module("first");
        Interaction(first, "HLAinteractionRoot.BerthAssigned").Parameters.Add(Parameter("Berth", "BerthIndex"));
        var second = Module("second");
        var restated = Interaction(second, "HLAinteractionRoot.BerthAssigned");
        restated.Parameters.Add(Parameter("Berth", "HLAinteger16BE"));

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        // One discrepancy, one conflict: the parameter's, made an error by the strict rule.
        var conflict = Assert.Single(merged.Diagnostics);
        Assert.StartsWith("Parameter ", conflict.Message, StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Error, conflict.Severity);

        restated.Order = "TimeStamp";
        var mergedWithOrder = FomModuleMerger.Merge(new[] { first, second }, Strict());

        Assert.Equal(
            new[] { "HLAinteractionRoot.BerthAssigned", "HLAinteractionRoot.BerthAssigned.Berth" },
            mergedWithOrder.Diagnostics.Select(d => d.Subject));
        Assert.StartsWith("Interaction class ", mergedWithOrder.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.All(mergedWithOrder.Diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public void EveryStrictErrorIsADiagnosticOfItsOwn() {
        var first = Module("first");
        var second = Module("second");
        for (var i = 1; i <= 60; i++) {
            var name = "HLAobjectRoot.Gauge" + i.ToString("00", CultureInfo.InvariantCulture);
            Class(first, name).Attributes.Add(Attribute("Level", "TideHeight"));
            Class(second, name).Attributes.Add(Attribute("Level", "HLAfloat32BE"));
        }

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        // One datatype mismatch per class, each reported once.
        Assert.Equal(60, merged.Diagnostics.Count);
        Assert.All(merged.Diagnostics, d => {
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);
            Assert.Equal(FomDiagnosticCodes.StrictMergeViolation, d.Code);
            Assert.StartsWith("Attribute ", d.Message, StringComparison.Ordinal);
        });
        Assert.True(merged.HasErrors);
    }

    [Fact]
    public void MergeRejectsNullOptionsAndAnUndefinedStrictness() {
        var modules = new[] { Module("only") };

        Assert.Throws<ArgumentNullException>(() => FomModuleMerger.Merge(modules, null!));
        Assert.Throws<ArgumentException>(() => FomModuleMerger.Merge(
            modules, new FomModuleMergeOptions { Strictness = (FomModuleMergeStrictness)7 }));
    }

    // ------------------------------------------------------------ input validation

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Hla13)]
    [InlineData((FomStandard)99)]
    public void ModuleMergeRejectsADocumentThatIsNotAnIeee1516Module(FomStandard standard) {
        var modules = new[] { Module("base"), Module("odd one", standard) };

        var error = Assert.Throws<ArgumentException>(() => FomModuleMerger.Merge(modules));

        Assert.Equal("modules", error.ParamName);
        Assert.Contains("'odd one'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void ModuleMergeAcceptsEveryIeee1516Revision(FomStandard standard) =>
        Assert.Equal(standard, FomModuleMerger.Merge(new[] { Module("only", standard) }).Standard);

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Ieee1516_2010)]
    public void Hla13MergeRejectsADocumentThatIsNotHla13(FomStandard standard) {
        var hla13 = new FomDocument { Standard = FomStandard.Hla13 };
        var other = new FomDocument { Standard = standard };

        Assert.Equal("fed", Assert.Throws<ArgumentException>(() => Hla13FomMerger.Merge(other, hla13)).ParamName);
        Assert.Equal("omt", Assert.Throws<ArgumentException>(() => Hla13FomMerger.Merge(hla13, other)).ParamName);
    }

    // ------------------------------------------------------------ strict definitions, repeats and file names

    [Fact]
    public void StrictMergeComparesWithTheFirstDefinitionNotWithWhatScaffoldingFilledIn() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        var scaffolding = Module("scaffolding");
        var bare = Class(scaffolding, "HLAobjectRoot.Vessel");
        bare.Sharing = "PublishSubscribe";
        Child(bare, "Tug");

        var restated = Module("restated");
        Class(restated, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));

        var merged = FomModuleMerger.Merge(new[] { first, scaffolding, restated }, Strict());

        Assert.Empty(ConflictsOf(merged));
        Assert.False(merged.HasErrors);
    }

    [Fact]
    public void StrictMergeExemptsTheClassRoots() {
        var first = Module("first");
        var delete = Attribute("HLAprivilegeToDeleteObject", "HLAtoken");
        delete.UpdateType = "Static";
        delete.Ownership = "DivestAcquire";
        Class(first, "HLAobjectRoot").Attributes.Add(delete);
        var firstRoot = new FomInteractionClass { Name = "HLAinteractionRoot", QualifiedName = "HLAinteractionRoot" };
        firstRoot.Parameters.Add(Parameter("Tag", "HLAopaqueData"));
        first.InteractionClasses.Add(firstRoot);

        var second = Module("second");
        var root = Class(second, "HLAobjectRoot");
        root.Sharing = "Neither";
        root.Attributes.Add(Attribute("HLAprivilegeToDeleteObject", "HLAtoken"));
        var secondRoot = new FomInteractionClass { Name = "HLAinteractionRoot", QualifiedName = "HLAinteractionRoot", Order = "Receive" };
        secondRoot.Parameters.Add(Parameter("Tag", "HLAopaqueData"));
        secondRoot.Parameters.Add(Parameter("Origin", "HLAunicodeString"));
        second.InteractionClasses.Add(secondRoot);

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        Assert.Empty(ConflictsOf(merged));
        Assert.False(merged.HasErrors);
    }

    [Fact]
    public void StrictMergeKeepsARootMemberDatatypeMismatchAWarning() {
        var first = Module("first");
        Class(first, "HLAobjectRoot").Attributes.Add(Attribute("HLAprivilegeToDeleteObject", "HLAtoken"));
        var second = Module("second");
        Class(second, "HLAobjectRoot").Attributes.Add(Attribute("HLAprivilegeToDeleteObject", "HLAopaqueData"));

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        var conflict = Assert.Single(merged.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
        Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, conflict.Code);
        Assert.Equal("HLAobjectRoot.HLAprivilegeToDeleteObject", conflict.Subject);
        Assert.False(merged.HasErrors);
    }

    [Fact]
    public void StrictMergeReportsOneMemberDatatypeMismatchOnce() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        var second = Module("second");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAASCIIstring"));

        var merged = FomModuleMerger.Merge(new[] { first, second }, Strict());

        var conflict = Assert.Single(merged.Diagnostics);
        Assert.Equal("HLAobjectRoot.Vessel.CallSign", conflict.Subject);
        Assert.Equal(DiagnosticSeverity.Error, conflict.Severity);
    }

    [Fact]
    public void StrictErrorsNameTheModuleMergeRuleWithoutARevision() {
        var (first, second) = VesselDefinedTwice();

        var conflict = Assert.Single(ConflictsOf(new[] { first, second }, Strict()));

        Assert.Contains(
            "is defined differently from its definition in 'first', which the IEEE 1516 module-merge rule does not allow unless one of them is scaffolding: ",
            conflict.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ADatatypeRepeatedWithinOneModuleIsNotAConflictWithItself() {
        var only = Module("only");
        only.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE" });
        only.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat32BE" });
        var later = Module("later");
        later.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAinteger32BE" });

        Assert.Empty(ConflictsOf(new[] { only }));

        var conflict = Assert.Single(ConflictsOf(new[] { only, later }));
        Assert.Equal(new[] { "only", "later" }, conflict.RelatedElements);
        Assert.Equal("HLAfloat64BE", Assert.Single(FomModuleMerger.Merge(new[] { only }).DataTypes.SimpleDataTypes).Representation);
    }

    [Fact]
    public void ModulesSharingAFileNameAreToldApartByPosition() {
        var first = Module("first");
        first.SourcePath = System.IO.Path.Combine("quay", "Base.xml");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        var second = Module("second");
        second.SourcePath = System.IO.Path.Combine("marina", "Base.xml");
        Class(second, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAASCIIstring"));
        second.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat64BE" });
        var third = Module("third");
        third.SourcePath = System.IO.Path.Combine("marina", "Extra.xml");
        third.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "TideHeight", Representation = "HLAfloat32BE" });

        var conflicts = ConflictsOf(new[] { first, second, third });

        Assert.Contains("in 'Base.xml (module 1)' but 'HLAASCIIstring' in 'Base.xml (module 2)'", conflicts[0].Message, StringComparison.Ordinal);
        Assert.Contains("'Base.xml (module 2)' and 'Extra.xml'", conflicts[1].Message, StringComparison.Ordinal);

        // The related elements are the paths, which tell the two apart without a position.
        Assert.Equal(new[] { first.SourcePath, second.SourcePath }, conflicts[0].RelatedElements);
        Assert.Equal(new[] { second.SourcePath, third.SourcePath }, conflicts[1].RelatedElements);
    }

    [Fact]
    public void Hla13MergeRejectsAWrongStandardWhosePathIsNotAValidPath() {
        var hla13 = new FomDocument { Standard = FomStandard.Hla13 };
        var other = new FomDocument { Standard = FomStandard.Ieee1516_2010, SourcePath = "harbour|tides.xml" };

        var error = Assert.Throws<ArgumentException>(() => Hla13FomMerger.Merge(other, hla13));

        Assert.Equal("fed", error.ParamName);
    }

    // ------------------------------------------------------------ builders

    private static string TestFile(string fileName) => TestFiles.Path(Folder, fileName);

    /// <summary>The conflicts a module merge reports, lenient or strict, in the order found.</summary>
    private static List<FomDiagnostic> ConflictsOf(IReadOnlyList<FomDocument> modules, FomModuleMergeOptions? options = null) =>
        ConflictsOf(FomModuleMerger.Merge(modules, options ?? new FomModuleMergeOptions()));

    private static List<FomDiagnostic> ConflictsOf(FomDocument merged) =>
        merged.Diagnostics
            .Where(d => d.Code is FomDiagnosticCodes.ModuleMergeConflict or FomDiagnosticCodes.StrictMergeViolation)
            .ToList();

    private static FomModuleMergeOptions Strict() =>
        new() { Strictness = FomModuleMergeStrictness.Ieee1516Strict };

    /// <summary>Two full definitions of Vessel: the second adds an attribute the first lacks.</summary>
    private static (FomDocument First, FomDocument Second) VesselDefinedTwice() {
        var first = Module("first");
        Class(first, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        var second = Module("second");
        var vessel = Class(second, "HLAobjectRoot.Vessel");
        vessel.Attributes.Add(Attribute("CallSign", "HLAunicodeString"));
        vessel.Attributes.Add(Attribute("Draught", "Metres"));
        return (first, second);
    }

    private static FomDocument Module(string name, FomStandard standard = FomStandard.Ieee1516_2010) {
        return new FomDocument {
            Standard = standard,
            Identification = new ModelIdentificationBuilder { Name = name }.Build(),
        };
    }

    /// <summary>Creates the dotted path as nested classes and returns the leaf.</summary>
    private static FomObjectClass Class(FomDocument document, string qualifiedName) {
        FomObjectClass? parent = null;
        var path = "";

        foreach (var segment in qualifiedName.Split('.')) {
            path = path.Length == 0 ? segment : $"{path}.{segment}";
            var siblings = parent?.Children ?? document.ObjectClasses;
            var existing = siblings.FirstOrDefault(c => c.Name == segment);
            if (existing is null) {
                existing = new FomObjectClass { Name = segment, QualifiedName = path, Parent = parent };
                siblings.Add(existing);
            }

            parent = existing;
        }

        return parent!;
    }

    private static FomObjectClass Child(FomObjectClass parent, string name) {
        var child = new FomObjectClass { Name = name, QualifiedName = $"{parent.QualifiedName}.{name}", Parent = parent };
        parent.Children.Add(child);
        return child;
    }

    /// <summary>Creates a root with one child interaction and returns the child.</summary>
    private static FomInteractionClass Interaction(FomDocument document, string qualifiedName) {
        var segments = qualifiedName.Split('.');
        var root = new FomInteractionClass { Name = segments[0], QualifiedName = segments[0] };
        var leaf = new FomInteractionClass { Name = segments[1], QualifiedName = qualifiedName, Parent = root };
        root.Children.Add(leaf);
        document.InteractionClasses.Add(root);
        return leaf;
    }

    private static FomAttribute Attribute(string name, string dataType) => new() { Name = name, DataType = dataType };

    private static FomParameter Parameter(string name, string dataType) => new() { Name = name, DataType = dataType };

    private static EnumeratedDataType Enumeration(string name, params (string Name, string Value)[] enumerators) {
        var type = new EnumeratedDataType { Name = name, Representation = "HLAinteger32BE" };
        foreach (var (enumerator, value) in enumerators) {
            type.Enumerators.Add(new EnumeratorValue { Name = enumerator, Values = value });
        }

        return type;
    }

    private static FixedRecordDataType Record(string name, params (string Name, string DataType)[] fields) {
        var record = new FixedRecordDataType { Name = name };
        foreach (var (field, dataType) in fields) {
            record.Fields.Add(new RecordField { Name = field, DataType = dataType });
        }

        return record;
    }
}
