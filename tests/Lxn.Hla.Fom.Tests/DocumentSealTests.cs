using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The read-only model and <c>FomDocument.Seal</c>: what a published document guarantees, whether
/// it came from a load, a merge or a hand-built tree.
/// </summary>
public sealed class DocumentSealTests {
    // ---- read-only surface -------------------------------------------------------------------

    [Fact]
    public void NoModelTypeHasAPublicSetter() {
        // The builders are the mutable way in; what they build has no setters.
        var settable = ModelTypes()
            .Where(type => !Builders.Contains(type))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(property => property.SetMethod is { } setter && (setter.IsPublic || setter.IsFamily || setter.IsFamilyOrAssembly))
            .Select(property => property.DeclaringType!.Name + "." + property.Name)
            .ToList();

        Assert.Empty(settable);
    }

    [Fact]
    public void EveryModelCollectionIsAFomReadOnlyList() {
        // The diagnostic types and the identification are specified with plain read-only lists:
        // they hold no model nodes. The builders hand out mutable lists by design.
        var plainListTypes = new[] { typeof(FomDiagnostic), typeof(DiagnosticSnippet), typeof(ModelIdentification) }.Concat(Builders);

        // Typed companions computed from raw text are specified as plain read-only lists too.
        var typedCompanions = new[] { "EnumeratorValue.NumericValues", "VariantAlternative.EnumeratorNames" };
        var other = ModelTypes()
            .Where(type => !plainListTypes.Contains(type))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(property => !typedCompanions.Contains(property.DeclaringType!.Name + "." + property.Name))
            .Where(property => property.PropertyType != typeof(string)
                && typeof(System.Collections.IEnumerable).IsAssignableFrom(property.PropertyType)
                && !(property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(FomReadOnlyList<>)))
            .Select(property => property.DeclaringType!.Name + "." + property.Name)
            .ToList();

        Assert.Empty(other);
    }

    [Fact]
    public void FomDocumentHasNoPublicConstructor() {
        Assert.Empty(typeof(FomDocument).GetConstructors());
    }

    [Fact]
    public void FomReadOnlyListHasNoPublicConstructor() {
        Assert.Empty(typeof(FomReadOnlyList<string>).GetConstructors());
    }

    // ---- loads and merges publish sealed documents --------------------------------------------

    [Fact]
    public void ALoadedDocumentIsSealed() {
        var document = LoadHarbourFed();

        Assert.True(document.IsSealed);
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses.Add(new FomObjectClass { Name = "Late" }));
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses[0].Attributes.Add(new FomAttribute { Name = "Late" }));
        Assert.Throws<InvalidOperationException>(() => document.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Content, "late")));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)document.Identification.Keywords).Add("late"));
    }

    [Fact]
    public void ALoadedDocumentHasItsCountsDepthsAndWalks() {
        var document = LoadHarbourFed();

        Assert.Equal(new[] { "ObjectRoot", "Vessel", "Tug", "Crane" }, document.AllObjectClasses().Select(c => c.Name));
        Assert.Equal(new[] { 0, 1, 2, 1 }, document.AllObjectClasses().Select(c => c.Depth));
        Assert.Equal(new[] { 0, 1 }, document.AllInteractionClasses().Select(c => c.Depth));
        Assert.Equal(5, document.AttributeCount);
        Assert.Equal(2, document.ParameterCount);
        Assert.False(document.IsEmpty);
        Assert.False(document.HasErrors);
    }

    [Fact]
    public void ASealedDocumentReturnsTheSameCachedWalkEachTime() {
        var document = LoadHarbourFed();

        Assert.Same(document.AllObjectClasses(), document.AllObjectClasses());
        Assert.Same(document.AllInteractionClasses(), document.AllInteractionClasses());
        Assert.Throws<NotSupportedException>(() => ((IList<FomObjectClass>)document.AllObjectClasses()).Add(new FomObjectClass()));
    }

    [Fact]
    public void AMergeIsSealedOnlyWhenTheLoaderPublishesIt() {
        var module = Document();
        module.Standard = FomStandard.Ieee1516_2010;
        module.ObjectClasses.Add(new FomObjectClass { Name = "HLAobjectRoot", QualifiedName = "HLAobjectRoot" });

        var merged = Merging.FomModuleMerger.Merge(new[] { module });

        Assert.False(merged.IsSealed);
        Assert.False(module.IsSealed);
    }

    [Fact]
    public void AModuleSetLoadIsSealed() {
        var document = FomLoader.Load(
            TestFiles.Path("Loader", "harbour-base.xml"), TestFiles.Path("Loader", "harbour-cranes.xml")).Document;

        Assert.True(document.IsSealed);
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses.Add(new FomObjectClass { Name = "Late" }));
    }

    [Fact]
    public void AFedAndOmtMergeIsSealed() {
        var document = FomLoader.Load(
            TestFiles.Path("Loader", "harbour.fed"), TestFiles.Path("Loader", "harbour.omt")).Document;

        Assert.True(document.IsSealed);
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses.Add(new FomObjectClass { Name = "Late" }));
        Assert.Equal(new[] { "ObjectRoot", "Vessel", "Tug", "Crane" }, document.AllObjectClasses().Select(c => c.Name));
        Assert.Equal(new[] { 0, 1, 2, 1 }, document.AllObjectClasses().Select(c => c.Depth));
    }

    [Fact]
    public void AFailedLoadIsSealedWithItsDiagnosticsFrozen() {
        var document = FomLoader.Load(
            TestFiles.Path("Loader", "harbour.fed"), TestFiles.Path("Loader", "harbour-base.xml")).Document;

        Assert.True(document.IsSealed);
        Assert.True(document.HasErrors);
        Assert.Throws<InvalidOperationException>(() => document.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Content, "late")));
    }

    // ---- structure -----------------------------------------------------------------------------

    [Fact]
    public void ACycleIsBrokenAtTheLinkThatClosesItWithAnError() {
        var document = Document();
        var root = Root(document, "HLAobjectRoot");
        var a = Child(root, "A");
        var b = Child(a, "B");
        b.Children.Add(a);

        document.Seal();

        Assert.Empty(b.Children);
        Assert.Same(root, a.Parent);
        Assert.Same(a, b.Parent);
        Assert.Equal(new[] { root, a, b }, document.AllObjectClasses());
        var error = Assert.Single(document.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCategory.Structure, error.Category);
        Assert.Equal(FomDiagnosticCodes.ClassCycle, error.Code);
        Assert.Equal("HLAobjectRoot.A", error.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.A.B" }, error.RelatedElements);
        Assert.Contains("'HLAobjectRoot.A'", error.Message, StringComparison.Ordinal);
        Assert.Contains("cycle", error.Message, StringComparison.Ordinal);
        Assert.True(document.HasErrors);
    }

    [Fact]
    public void ASelfLoopIsBrokenWithAnError() {
        var document = Document();
        var root = InteractionRoot(document, "HLAinteractionRoot");
        var ping = new FomInteractionClass { Name = "Ping" };
        root.Children.Add(ping);
        ping.Children.Add(ping);

        document.Seal();

        Assert.Empty(ping.Children);
        Assert.Equal(1, ping.Depth);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(document.Diagnostics).Severity);
    }

    [Fact]
    public void AClassListedUnderTwoParentsKeepsItsFirstPlaceWithAnError() {
        var document = Document();
        var root = Root(document, "HLAobjectRoot");
        var vessel = Child(root, "Vessel");
        var crane = Child(root, "Crane");
        var shared = Child(vessel, "Shared");
        crane.Children.Add(shared);

        document.Seal();

        Assert.Same(vessel, shared.Parent);
        Assert.Empty(crane.Children);
        Assert.Equal(new[] { "HLAobjectRoot", "HLAobjectRoot.Vessel", "HLAobjectRoot.Vessel.Shared", "HLAobjectRoot.Crane" },
            document.AllObjectClasses().Select(c => c.QualifiedName));
        var error = Assert.Single(document.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCodes.ClassListedTwice, error.Code);
        Assert.Equal("HLAobjectRoot.Vessel.Shared", error.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.Crane" }, error.RelatedElements);
    }

    [Fact]
    public void ARootThatAlsoSitsBelowAnotherClassIsDroppedFromTheRootsWithAnError() {
        var document = Document();
        var root = Root(document, "HLAobjectRoot");
        var vessel = Child(root, "Vessel");
        document.ObjectClasses.Add(vessel);

        document.Seal();

        Assert.Equal(new[] { root }, document.ObjectClasses);
        Assert.Same(root, vessel.Parent);
        var error = Assert.Single(document.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCodes.ClassListedTwice, error.Code);
        Assert.Empty(error.RelatedElements);
    }

    [Fact]
    public void NullRootsAndChildrenAreRemovedWithoutADiagnostic() {
        var document = Document();
        var root = Root(document, "HLAobjectRoot");
        root.Children.Add(null!);
        var vessel = Child(root, "Vessel");
        document.ObjectClasses.Add(null!);
        var other = Root(document, "OtherRoot");

        document.Seal();

        Assert.Equal(new[] { root, vessel, other }, document.AllObjectClasses());
        Assert.Equal(new[] { root, other }, document.ObjectClasses);
        Assert.Equal(new[] { vessel }, root.Children);
        Assert.Equal(1, vessel.Depth);
        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public void StructureErrorsComeAfterTheDiagnosticsAlreadyThere() {
        var document = Document();
        document.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Warning, FomDiagnosticCategory.Content, "from the parser"));
        var root = Root(document, "HLAobjectRoot");
        root.Children.Add(root);

        document.Seal();

        Assert.Equal(new[] { DiagnosticSeverity.Warning, DiagnosticSeverity.Error }, document.Diagnostics.Select(d => d.Severity));
    }

    [Fact]
    public void SealSetsParentFromTheTreeAndComputesDepth() {
        var document = Document();
        var root = Root(document, "ObjectRoot");
        var vessel = Child(root, "Vessel");
        var tug = new FomObjectClass { Name = "Tug" };
        vessel.Children.Add(tug);

        document.Seal();

        Assert.Same(vessel, tug.Parent);
        Assert.Null(root.Parent);
        Assert.Equal(new[] { 0, 1, 2 }, new[] { root.Depth, vessel.Depth, tug.Depth });
        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public void SealFillsMissingQualifiedNamesAndKeepsSetOnes() {
        var document = Document();
        var root = Root(document, "ObjectRoot");
        var vessel = new FomObjectClass { Name = "Vessel" };
        vessel.Attributes.Add(new FomAttribute { Name = "Draught" });
        root.Children.Add(vessel);
        var kept = new FomObjectClass { Name = "Crane", QualifiedName = "As.Parsed" };
        root.Children.Add(kept);
        var parameterOwner = new FomInteractionClass { Name = "InteractionRoot" };
        parameterOwner.Parameters.Add(new FomParameter { Name = "Berth" });
        document.InteractionClasses.Add(parameterOwner);
        var enumerated = new EnumeratedDataType { Name = "BerthState" };
        enumerated.Enumerators.Add(new EnumeratorValue { Name = "Free" });
        document.DataTypes.EnumeratedDataTypes.Add(enumerated);
        var record = new FixedRecordDataType { Name = "Position" };
        record.Fields.Add(new RecordField { Name = "X" });
        document.DataTypes.FixedRecordDataTypes.Add(record);
        var variant = new VariantRecordDataType { Name = "Cargo" };
        variant.Alternatives.Add(new VariantAlternative { Name = "Bulk" });
        document.DataTypes.VariantRecordDataTypes.Add(variant);
        document.Dimensions.Add(new FomDimension { Name = "BerthIndex" });

        document.Seal();

        Assert.Equal("ObjectRoot.Vessel", vessel.QualifiedName);
        Assert.Equal("ObjectRoot.Vessel.Draught", vessel.Attributes[0].QualifiedName);
        Assert.Equal("As.Parsed", kept.QualifiedName);
        Assert.Equal("InteractionRoot.Berth", parameterOwner.Parameters[0].QualifiedName);
        Assert.Equal("BerthState", enumerated.QualifiedName);
        Assert.Equal("BerthState.Free", enumerated.Enumerators[0].QualifiedName);
        Assert.Equal("Position.X", record.Fields[0].QualifiedName);
        Assert.Equal("Cargo.Bulk", variant.Alternatives[0].QualifiedName);
        Assert.Equal("BerthIndex", document.Dimensions[0].QualifiedName);
    }

    [Fact]
    public void SealingTwiceChangesNothing() {
        var document = Document();
        var root = Root(document, "HLAobjectRoot");
        root.Children.Add(root);
        document.Seal();
        var walk = document.AllObjectClasses();

        document.Seal();

        Assert.Single(document.Diagnostics);
        Assert.Same(walk, document.AllObjectClasses());
    }

    [Fact]
    public void SealFreezesEveryListInTheDocument() {
        var document = Document();
        var root = Root(document, "ObjectRoot");
        var attribute = new FomAttribute { Name = "Draught" };
        root.Attributes.Add(attribute);
        var space = new FomRoutingSpace { Name = "Quay" };
        document.RoutingSpaces.Add(space);
        var enumerated = new EnumeratedDataType { Name = "BerthState" };
        document.DataTypes.EnumeratedDataTypes.Add(enumerated);

        document.Seal();

        Assert.Throws<InvalidOperationException>(() => root.Children.Add(new FomObjectClass()));
        Assert.Throws<InvalidOperationException>(() => attribute.Dimensions.Add("BerthIndex"));
        Assert.Throws<InvalidOperationException>(() => space.Dimensions.Insert(0, "Zone"));
        Assert.Throws<InvalidOperationException>(() => enumerated.Enumerators.AddRange(new[] { new EnumeratorValue() }));
        Assert.Throws<InvalidOperationException>(() => document.DataTypes.SimpleDataTypes.Add(new SimpleDataType()));
        Assert.Throws<InvalidOperationException>(() => document.Notes.Add(new FomNote()));
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses.RemoveAt(0));
    }

    // ---- counts ------------------------------------------------------------------------------

    [Fact]
    public void AttributeAndParameterCountsAddUpDeclaredMembersOnly() {
        var document = Document();
        var root = Root(document, "ObjectRoot");
        root.Attributes.Add(new FomAttribute { Name = "privilegeToDelete" });
        var vessel = Child(root, "Vessel");
        vessel.Attributes.Add(new FomAttribute { Name = "Name" });
        vessel.Attributes.Add(new FomAttribute { Name = "privilegeToDelete" });
        var interactions = InteractionRoot(document, "InteractionRoot");
        var request = new FomInteractionClass { Name = "BerthRequest" };
        request.Parameters.Add(new FomParameter { Name = "VesselName" });
        interactions.Children.Add(request);

        Assert.Equal(3, document.AttributeCount);
        Assert.Equal(1, document.ParameterCount);

        document.Seal();

        Assert.Equal(3, document.AttributeCount);
        Assert.Equal(1, document.ParameterCount);
    }

    [Fact]
    public void CountsOfAnEmptyDocumentAreZero() {
        var document = Document();

        document.Seal();

        Assert.Equal(0, document.AttributeCount);
        Assert.Equal(0, document.ParameterCount);
        Assert.Empty(document.AllObjectClasses());
        Assert.Empty(document.AllInteractionClasses());
        Assert.False(document.HasErrors);
    }

    [Fact]
    public void ADocumentWithNothingInItIsEmpty() {
        var document = Document();

        document.Seal();

        Assert.True(document.IsEmpty);
    }

    [Theory]
    [InlineData("objectClass")]
    [InlineData("interactionClass")]
    [InlineData("dataType")]
    [InlineData("dimension")]
    public void ADocumentWithAnyClassDatatypeOrDimensionIsNotEmpty(string content) {
        var document = Document();
        switch (content) {
            case "objectClass":
                document.ObjectClasses.Add(new FomObjectClass { Name = "ObjectRoot" });
                break;
            case "interactionClass":
                document.InteractionClasses.Add(new FomInteractionClass { Name = "InteractionRoot" });
                break;
            case "dataType":
                document.DataTypes.BasicDataRepresentations.Add(new BasicDataType { Name = "HLAoctet" });
                break;
            default:
                document.Dimensions.Add(new FomDimension { Name = "BerthIndex" });
                break;
        }

        Assert.False(document.IsEmpty);
        document.Seal();
        Assert.False(document.IsEmpty);
    }

    [Fact]
    public void TablesOtherThanClassesDatatypesAndDimensionsDoNotMakeADocumentNonEmpty() {
        var document = Document();
        document.Notes.Add(new FomNote { Name = "n1", Text = "A note." });
        document.RoutingSpaces.Add(new FomRoutingSpace { Name = "Quay" });
        document.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Error, FomDiagnosticCategory.Content, "Could not read the file."));

        document.Seal();

        Assert.True(document.IsEmpty);
        Assert.True(document.HasErrors);
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static readonly Type[] Builders = { typeof(FomDocumentBuilder), typeof(ModelIdentificationBuilder) };

    private static IEnumerable<Type> ModelTypes() =>
        typeof(FomDocument).Assembly.GetExportedTypes()
            .Where(type => type.Namespace == typeof(FomDocument).Namespace);

    private static FomDocument LoadHarbourFed() =>
        FomLoader.Load(TestFiles.Path("Loader", "harbour.fed")).Document;

    private static FomDocument Document() => new() { Standard = FomStandard.Ieee1516_2010 };

    private static FomObjectClass Root(FomDocument document, string name) {
        var root = new FomObjectClass { Name = name };
        document.ObjectClasses.Add(root);
        return root;
    }

    private static FomInteractionClass InteractionRoot(FomDocument document, string name) {
        var root = new FomInteractionClass { Name = name };
        document.InteractionClasses.Add(root);
        return root;
    }

    private static FomObjectClass Child(FomObjectClass parent, string name) {
        var child = new FomObjectClass { Name = name };
        parent.Children.Add(child);
        return child;
    }
}
