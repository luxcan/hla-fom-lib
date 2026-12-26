using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The module merge: what a federation actually runs, assembled from the modules it loads.
/// </summary>
/// <remarks>
/// Built from documents constructed in code rather than from sample files, because the repo has no
/// modular FOM to read and the cases worth pinning are shapes, not contents. The invented module
/// Harbour-Tugs extends Harbour-Vessels: it declares <c>Vessel</c> as a bare name so it can hang
/// <c>Tug</c> underneath, and every attribute of <c>Vessel</c> lives in Harbour-Vessels.
/// </remarks>
public sealed class FomModuleMergerTests {
    [Fact]
    public void ScaffoldingClassInheritsTheBaseModulesAttributes() {
        var baseModule = Module("Harbour-Vessels");
        var vessel = Class(baseModule, "HLAobjectRoot.Asset.Craft.Vessel");
        vessel.Attributes.Add(Attribute("Moored", "HarbourFlag"));
        vessel.Attributes.Add(Attribute("VesselType", "VesselTypeStruct"));

        // The module under test restates Vessel with nothing on it, as an extension does.
        var extension = Module("Harbour-Tugs");
        var scaffold = Class(extension, "HLAobjectRoot.Asset.Craft.Vessel");
        var tug = Child(scaffold, "Tug");
        tug.Attributes.Add(Attribute("BerthId", "BerthIdArray"));

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        var merging = Find(merged, "HLAobjectRoot.Asset.Craft.Vessel");
        Assert.Equal(new[] { "Moored", "VesselType" }, merging.Attributes.Select(a => a.Name));

        // And the extension is attached beneath it rather than replacing it.
        var extended = Find(merged, "HLAobjectRoot.Asset.Craft.Vessel.Tug");
        Assert.Equal("BerthId", Assert.Single(extended.Attributes).Name);
        Assert.Same(merging, extended.Parent);
    }

    /// <summary>
    /// A merge restores the attributes that a module read alone appears to lack.
    /// </summary>
    /// <remarks>
    /// Read alone, the extension module reports one attribute where the federation has three. Comparing
    /// it with a complete FOM would show the base module's attributes as removed.
    /// </remarks>
    [Fact]
    public void MergingRecoversTheAttributesAModuleAloneAppearsToLack() {
        var baseModule = Module("Harbour-Vessels");
        var vessel = Class(baseModule, "HLAobjectRoot.Vessel");
        vessel.Attributes.Add(Attribute("Moored", "HarbourFlag"));
        vessel.Attributes.Add(Attribute("VesselType", "VesselTypeStruct"));

        var extension = Module("Harbour-Tugs");
        Child(Class(extension, "HLAobjectRoot.Vessel"), "Tug")
            .Attributes.Add(Attribute("BerthId", "BerthIdArray"));

        Assert.Equal(1, extension.AttributeCount);

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        Assert.Equal(3, merged.AttributeCount);
        Assert.Empty(ConflictsOf(merged));
    }

    [Fact]
    public void ALaterModuleAddsAttributesToAClassThatAlreadyExists() {
        var baseModule = Module("base");
        Class(baseModule, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthPosition", "BerthPositionRecord"));

        var extension = Module("extension");
        Class(extension, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAunicodeString"));

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        var vessel = Find(merged, "HLAobjectRoot.Vessel");
        Assert.Equal(new[] { "BerthPosition", "BerthName" }, vessel.Attributes.Select(a => a.Name));
        Assert.Equal(new[] { "HLAobjectRoot", "HLAobjectRoot.Vessel" }, merged.AllObjectClasses().Select(c => c.QualifiedName));
    }

    /// <summary>
    /// Two modules disagreeing about what is on the wire is reported, never silently resolved.
    /// </summary>
    /// <remarks>
    /// Restating an inherited attribute is legal and common, so a repeat is not itself a problem —
    /// only a repeat that changes the datatype, which would make the merged document describe a
    /// federation neither author wrote. First writer wins so the result stays usable; the conflict
    /// is what tells somebody the module set is wrong.
    /// </remarks>
    [Fact]
    public void ContradictoryDatatypesAreReportedAndTheFirstWins() {
        var baseModule = Module("base");
        Class(baseModule, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAunicodeString"));

        var extension = Module("extension");
        Class(extension, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAASCIIstring"));

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
        Assert.Equal(FomDiagnosticCategory.ModuleMerge, conflict.Category);
        Assert.Equal("HLAobjectRoot.Vessel.BerthName", conflict.Subject);
        Assert.Equal(new[] { "base", "extension" }, conflict.RelatedElements);
        Assert.StartsWith("Attribute 'HLAobjectRoot.Vessel.BerthName'", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("HLAunicodeString", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("HLAASCIIstring", conflict.Message, StringComparison.Ordinal);

        var vessel = Find(merged, "HLAobjectRoot.Vessel");
        Assert.Equal("HLAunicodeString", Assert.Single(vessel.Attributes).DataType);
    }

    /// <summary>Restating an attribute identically is normal and must stay quiet.</summary>
    [Fact]
    public void RestatingAnAttributeIdenticallyIsNotAConflict() {
        var baseModule = Module("base");
        Class(baseModule, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAunicodeString"));

        var extension = Module("extension");
        Class(extension, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAunicodeString"));

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        Assert.Empty(ConflictsOf(merged));
        Assert.Single(Find(merged, "HLAobjectRoot.Vessel").Attributes);
    }

    /// <summary>A module that states a property the base left blank fills it in.</summary>
    [Fact]
    public void AnUnstatedPropertyIsFilledByALaterModuleButNeverOverwritten() {
        var baseModule = Module("base");
        var a = Attribute("BerthName", "HLAunicodeString");
        a.Sharing = null;
        a.Ownership = "NoTransfer";
        Class(baseModule, "HLAobjectRoot.Vessel").Attributes.Add(a);

        var extension = Module("extension");
        var b = Attribute("BerthName", "HLAunicodeString");
        b.Sharing = "PublishSubscribe";
        b.Ownership = "DivestAcquire";
        Class(extension, "HLAobjectRoot.Vessel").Attributes.Add(b);

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });
        var attribute = Assert.Single(Find(merged, "HLAobjectRoot.Vessel").Attributes);

        Assert.Equal("PublishSubscribe", attribute.Sharing);   // was blank, so filled
        Assert.Equal("NoTransfer", attribute.Ownership);       // was stated, so kept
    }

    [Fact]
    public void DatatypesFromEveryModuleEndUpInOneSetOfTables() {
        var baseModule = Module("base");
        baseModule.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "HarbourFlag" });
        baseModule.DataTypes.FixedRecordDataTypes.Add(new FixedRecordDataType { Name = "VesselTypeStruct" });

        var extension = Module("extension");
        extension.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "HarbourFlag" });   // restated
        extension.DataTypes.ArrayDataTypes.Add(new ArrayDataType { Name = "BerthIdArray" });

        var merged = FomModuleMerger.Merge(new[] { baseModule, extension });

        Assert.Equal(
            new[] { "HarbourFlag", "BerthIdArray", "VesselTypeStruct" },
            merged.DataTypes.AllDataTypes().Select(t => t.Name));
        Assert.Empty(ConflictsOf(merged));
    }

    /// <summary>
    /// Note text can carry meaning, so the note that loses to an earlier module's is reported
    /// whichever way round the modules are loaded.
    /// </summary>
    [Theory]
    [InlineData("harbour", "Berths=Count", "tugs", "Berths=Length")]
    [InlineData("tugs", "Berths=Length", "harbour", "Berths=Count")]
    public void ANoteLabelWithDifferentTextIsReportedAndTheFirstWins(
        string firstModule, string firstText, string secondModule, string secondText) {
        var merged = FomModuleMerger.Merge(new[] {
            ModuleWithNote(firstModule, "berthNote", firstText),
            ModuleWithNote(secondModule, "berthNote", secondText),
        });

        var conflict = Assert.Single(ConflictsOf(merged));
        Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
        Assert.Equal("berthNote", conflict.Subject);
        Assert.Equal(new[] { firstModule, secondModule }, conflict.RelatedElements);
        Assert.Contains(firstText, conflict.Message, StringComparison.Ordinal);
        Assert.Contains(secondText, conflict.Message, StringComparison.Ordinal);
        Assert.Equal(firstText, Assert.Single(merged.Notes).Text);
    }

    [Fact]
    public void RestatingANoteIdenticallyIsNotAConflict() {
        var merged = FomModuleMerger.Merge(new[] {
            ModuleWithNote("harbour", "berthNote", "Berths=Count"),
            ModuleWithNote("tugs", "berthNote", "Berths=Count"),
        });

        Assert.Empty(ConflictsOf(merged));
        Assert.Single(merged.Notes);
    }

    [Fact]
    public void NotesWithDifferentLabelsAreAllKept() {
        var merged = FomModuleMerger.Merge(new[] {
            ModuleWithNote("harbour", "berthNote", "Berths=Count"),
            ModuleWithNote("tugs", "tugNote", "Berths=Length"),
        });

        Assert.Empty(ConflictsOf(merged));
        Assert.Equal(new[] { "berthNote", "tugNote" }, merged.Notes.Select(n => n.Label));
    }

    /// <summary>A label repeated inside one module is not a conflict between modules.</summary>
    [Fact]
    public void ANoteLabelRepeatedWithinOneModuleIsNotAConflict() {
        var harbour = ModuleWithNote("harbour", "berthNote", "Berths=Count");
        harbour.Notes.Add(new FomNote("berthNote", "berthNote", "Berths=Length"));

        var merged = FomModuleMerger.Merge(new[] { harbour, Module("tugs") });

        Assert.Empty(ConflictsOf(merged));
        Assert.Equal("Berths=Count", Assert.Single(merged.Notes).Text);
    }

    /// <summary>The union is named after the last module, not after its base.</summary>
    [Fact]
    public void IdentityComesFromTheLastModule() {
        var merged = FomModuleMerger.Merge(new[] { Module("Harbour-Vessels"), Module("Harbour-Tugs") });
        Assert.Equal("Harbour-Tugs", merged.Identification.Name);
    }

    /// <summary>Every input is left exactly as it was parsed.</summary>
    [Fact]
    public void InputsAreNotMutated() {
        var baseModule = Module("base");
        Class(baseModule, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthPosition", "BerthPositionRecord"));

        var extension = Module("extension");
        Class(extension, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthName", "HLAunicodeString"));

        FomModuleMerger.Merge(new[] { baseModule, extension });

        Assert.Equal(1, baseModule.AttributeCount);
        Assert.Equal(1, extension.AttributeCount);
        Assert.Single(baseModule.ObjectClasses[0].Children[0].Attributes);
    }

    [Fact]
    public void ASingleModuleMergesToItself() {
        var only = Module("only");
        Class(only, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("BerthPosition", "BerthPositionRecord"));

        var merged = FomModuleMerger.Merge(new[] { only });

        Assert.Equal(1, merged.AttributeCount);
        Assert.Equal(new[] { "HLAobjectRoot", "HLAobjectRoot.Vessel" }, merged.AllObjectClasses().Select(c => c.QualifiedName));
        Assert.Empty(merged.Diagnostics);
    }

    /// <summary>
    /// The same base arriving twice contributes once.
    /// </summary>
    /// <remarks>
    /// This is the shape a real module set has, not an edge case. Harbour-Tugs depends on
    /// Harbour-Base and on Harbour-Vessels; Harbour-Base depends on Harbour-Vessels too. Both paths lead to the same entry, so
    /// the merge is handed it twice. Everything here matches on name — classes on qualified name,
    /// attributes within a class, datatypes across the flat type namespace — which makes absorbing
    /// a document a second time a no-op rather than a duplication, and means the caller never has to
    /// flatten the graph before asking.
    /// </remarks>
    [Fact]
    public void AbsorbingTheSameBaseTwiceChangesNothing() {
        var vessels = Module("Harbour-Vessels");
        Class(vessels, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("Moored", "HarbourFlag"));
        vessels.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "HarbourFlag" });

        var harbourBase = Module("Harbour-Base");
        Class(harbourBase, "HLAobjectRoot.HarbourFacility").Attributes.Add(Attribute("BerthId", "BerthIdArray"));

        var tugs = Module("Harbour-Tugs");
        Child(Class(tugs, "HLAobjectRoot.Vessel"), "Tug")
            .Attributes.Add(Attribute("MooringStatus", "MooringStatusEnum8"));

        var once = FomModuleMerger.Merge(new[] { vessels, harbourBase, tugs });

        // The base reached twice: once as Harbour-Base's dependency, once as Harbour-Tugs's.
        var twice = FomModuleMerger.Merge(new[] { vessels, harbourBase, vessels, tugs });

        Assert.Equal(once.AllObjectClasses().Count, twice.AllObjectClasses().Count);
        Assert.Equal(once.AttributeCount, twice.AttributeCount);
        Assert.Equal(once.DataTypes.AllDataTypes().Count, twice.DataTypes.AllDataTypes().Count);
        Assert.Empty(ConflictsOf(twice));

        Assert.Single(Find(twice, "HLAobjectRoot.Vessel").Attributes);
    }

    /// <summary>
    /// A dependency answered with a superset brings the superset, which is the point.
    /// </summary>
    /// <remarks>
    /// A module may ask for one module of a FOM that arrives as a single merged document, as RPR 2.0
    /// often does. Pointing the dependency at that document is the correct answer and it brings all
    /// of it in, because that is what the federation loads: the RTI is given whole modules, not the
    /// parts of them something references. Trying to take only a subset would need a marker saying
    /// which classes came from which module, which a merged file does not carry, and would break the datatype
    /// references that reach across the type system anyway.
    /// </remarks>
    [Fact]
    public void ADependencyAnsweredWithASupersetBringsAllOfIt() {
        var mergedBase = Module("Harbour-Complete");
        Class(mergedBase, "HLAobjectRoot.Vessel").Attributes.Add(Attribute("Moored", "HarbourFlag"));
        Class(mergedBase, "HLAobjectRoot.Fleet").Attributes.Add(Attribute("Size", "HLAcount"));
        Class(mergedBase, "HLAobjectRoot.Crane").Attributes.Add(Attribute("Working", "HarbourFlag"));

        var tugs = Module("Harbour-Tugs");
        Child(Class(tugs, "HLAobjectRoot.Vessel"), "Tug")
            .Attributes.Add(Attribute("BerthId", "BerthIdArray"));

        var merged = FomModuleMerger.Merge(new[] { mergedBase, tugs });

        // Fleet and Crane are no part of what the extension asks for and are present regardless.
        Assert.Equal(4, merged.AttributeCount);
        Assert.NotNull(Find(merged, "HLAobjectRoot.Fleet"));
        Assert.NotNull(Find(merged, "HLAobjectRoot.Crane"));
    }

    [Fact]
    public void AnEmptyModuleListIsRejected() =>
        Assert.Throws<ArgumentException>(() => FomModuleMerger.Merge(Array.Empty<FomDocument>()));

    // ---- repeated members and dimensions ------------------------------------------------------

    /// <summary>A module may repeat a member name, or leave two unnamed; a later module that restates the class must not fail on it.</summary>
    [Theory]
    [InlineData("Fuel")]
    [InlineData("(unnamed)")]
    public void AMemberNameRepeatedInAnEarlierModuleKeepsTheFirst(string name) {
        var first = Module("Base");
        var tug = Class(first, "HLAobjectRoot.Tug");
        tug.Attributes.Add(Attribute(name, "HLAoctet"));
        tug.Attributes.Add(Attribute(name, "HLAfloat32BE"));
        var dock = Interaction(first, "Dock");
        dock.Parameters.Add(new FomParameter { Name = name, DataType = "HLAoctet" });
        dock.Parameters.Add(new FomParameter { Name = name, DataType = "HLAfloat32BE" });

        var second = Module("Extension");
        Class(second, "HLAobjectRoot.Tug").Attributes.Add(Attribute(name, "HLAoctet"));
        Interaction(second, "Dock").Parameters.Add(new FomParameter { Name = name, DataType = "HLAoctet" });

        var merged = FomModuleMerger.Merge(new[] { first, second });

        Assert.Equal(new[] { "HLAoctet", "HLAfloat32BE" }, Find(merged, "HLAobjectRoot.Tug").Attributes.Select(a => a.DataType));
        Assert.Equal(new[] { "HLAoctet", "HLAfloat32BE" }, merged.InteractionClasses.Single().Parameters.Select(p => p.DataType));
        Assert.Empty(ConflictsOf(merged));
    }

    /// <summary><c>NA</c> says there is no dimension, so it never stands beside one, whichever module comes first.</summary>
    [Theory]
    [InlineData("Pier", "NA", "Pier")]
    [InlineData("NA", "Pier", "Pier")]
    [InlineData("NA", "NA", "NA")]
    public void APlaceholderDimension_GivesWayToARealOne(string first, string second, string expected) {
        var modules = new[] { first, second }.Select((dimension, index) => {
            var module = Module("module" + index);
            Interaction(module, "Dock").Dimensions.Add(dimension);
            var boat = new FomObjectClass { Name = "Boat", QualifiedName = "Boat" };
            var draught = new FomAttribute { Name = "Draught", QualifiedName = "Boat.Draught" };
            draught.Dimensions.Add(dimension);
            boat.Attributes.Add(draught);
            module.ObjectClasses.Add(boat);
            return module;
        }).ToArray();

        var merged = FomModuleMerger.Merge(modules);

        Assert.Equal(new[] { expected }, merged.InteractionClasses.Single().Dimensions);
        Assert.Equal(new[] { expected }, merged.ObjectClasses.Single().Attributes.Single().Dimensions);
    }

    [Fact]
    public void AnInteractionsDimensionsSurviveWhicheverModuleStatesThem() {
        var scaffolding = Module("Base");
        Interaction(scaffolding, "Dock");
        var definition = Module("Extension");
        Interaction(definition, "Dock").Dimensions.Add("Pier");
        var more = Module("More");
        Interaction(more, "Dock").Dimensions.AddRange(new[] { "Pier", "Berth" });

        var merged = FomModuleMerger.Merge(new[] { scaffolding, definition, more });

        Assert.Equal(new[] { "Pier", "Berth" }, merged.InteractionClasses.Single().Dimensions);
    }

    // ---- builders ---------------------------------------------------------------------------

    private static FomDocument Module(string name) {
        return new FomDocument {
            Standard = FomStandard.Ieee1516_2010,
            Identification = new ModelIdentificationBuilder { Name = name }.Build(),
        };
    }

    private static FomDocument ModuleWithNote(string name, string label, string text) {
        var module = Module(name);
        module.Notes.Add(new FomNote(label, label, text));
        return module;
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
        var child = new FomObjectClass {
            Name = name,
            QualifiedName = $"{parent.QualifiedName}.{name}",
            Parent = parent,
        };

        parent.Children.Add(child);
        return child;
    }

    private static FomInteractionClass Interaction(FomDocument document, string name) {
        var interaction = new FomInteractionClass { Name = name, QualifiedName = name };
        document.InteractionClasses.Add(interaction);
        return interaction;
    }

    private static FomAttribute Attribute(string name, string dataType) =>
        new() { Name = name, DataType = dataType };

    private static FomObjectClass Find(FomDocument document, string qualifiedName) =>
        document.AllObjectClasses().Single(c => c.QualifiedName == qualifiedName);

    private static List<FomDiagnostic> ConflictsOf(FomDocument merged) =>
        merged.Diagnostics.Where(d => d.Code == FomDiagnosticCodes.ModuleMergeConflict).ToList();
}
