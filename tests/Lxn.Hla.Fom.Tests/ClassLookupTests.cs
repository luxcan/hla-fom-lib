using System;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// Finding classes by name, whichever root spelling the caller uses: the document's Try lookups,
/// <see cref="HlaWellKnownNames.WithoutRoot"/>, <c>GetRtiName</c> and <c>IsManagementObjectModel</c>.
/// </summary>
public sealed class ClassLookupTests {
    // ---- TryGetObjectClass / TryGetInteractionClass --------------------------------------------

    [Theory]
    [InlineData("HLAobjectRoot.Vessel.Tug")]
    [InlineData("ObjectRoot.Vessel.Tug")]
    [InlineData("Vessel.Tug")]
    public void TryGetObjectClass_AcceptsEitherRootSpellingOrNone(string name) {
        var document = LoadHarbour("harbour.fed");

        Assert.True(document.TryGetObjectClass(name, out var tug));
        Assert.Equal("ObjectRoot.Vessel.Tug", tug.QualifiedName);
    }

    [Theory]
    [InlineData("HLAinteractionRoot.BerthRequest")]
    [InlineData("InteractionRoot.BerthRequest")]
    [InlineData("BerthRequest")]
    public void TryGetInteractionClass_AcceptsEitherRootSpellingOrNone(string name) {
        var document = LoadHarbour("harbour.fed");

        Assert.True(document.TryGetInteractionClass(name, out var request));
        Assert.Equal("InteractionRoot.BerthRequest", request.QualifiedName);
    }

    [Theory]
    [InlineData("HLAobjectRoot")]
    [InlineData("ObjectRoot")]
    public void TryGetObjectClass_FindsTheRootByEitherSpelling(string name) {
        var hla13 = LoadHarbour("harbour.fed");
        var ieee = Ieee1516Document();

        Assert.True(hla13.TryGetObjectClass(name, out var hla13Root));
        Assert.Same(hla13.ObjectClasses[0], hla13Root);
        Assert.True(ieee.TryGetObjectClass(name, out var ieeeRoot));
        Assert.Same(ieee.ObjectClasses[0], ieeeRoot);
    }

    [Theory]
    [InlineData("HLAinteractionRoot")]
    [InlineData("InteractionRoot")]
    public void TryGetInteractionClass_FindsTheRootByEitherSpelling(string name) {
        var document = Ieee1516Document();

        Assert.True(document.TryGetInteractionClass(name, out var root));
        Assert.Same(document.InteractionClasses[0], root);
    }

    [Theory]
    [InlineData("HLAobjectRoot.Vessel.Tug")]
    [InlineData("ObjectRoot.Vessel.Tug")]
    [InlineData("Vessel.Tug")]
    public void TryGetObjectClass_FindsClassesOfAnOmtOnlyDocument(string name) {
        var document = LoadHarbour("harbour.omt");

        Assert.True(document.TryGetObjectClass(name, out var tug));
        Assert.Equal("Vessel.Tug", tug.QualifiedName);
    }

    [Theory]
    [InlineData("HLAinteractionRoot.BerthRequest")]
    [InlineData("InteractionRoot.BerthRequest")]
    [InlineData("BerthRequest")]
    public void TryGetInteractionClass_FindsInteractionsOfAnOmtOnlyDocument(string name) {
        var document = LoadHarbour("harbour.omt");

        Assert.True(document.TryGetInteractionClass(name, out var request));
        Assert.Equal("BerthRequest", request.QualifiedName);
    }

    [Fact]
    public void TryGetObjectClass_FindsNoRootInAnOmtOnlyDocument() {
        var document = LoadHarbour("harbour.omt");

        Assert.False(document.TryGetObjectClass("ObjectRoot", out _));
        Assert.False(document.TryGetObjectClass("HLAobjectRoot", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Barge")]
    [InlineData("ObjectRoot.Barge")]
    [InlineData("ObjectRoot.")]
    [InlineData("objectroot.vessel")]
    [InlineData("ObjectRoot.vessel")]
    [InlineData("InteractionRoot.BerthRequest")]
    [InlineData("InteractionRoot")]
    [InlineData("ObjectRootVessel")]
    public void TryGetObjectClass_ReturnsFalseForANameItDoesNotHave(string name) {
        var document = LoadHarbour("harbour.fed");

        Assert.False(document.TryGetObjectClass(name, out var objectClass));
        Assert.Null(objectClass);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ObjectRoot.Vessel")]
    [InlineData("ObjectRoot")]
    [InlineData("interactionroot.berthrequest")]
    public void TryGetInteractionClass_ReturnsFalseForANameItDoesNotHave(string name) {
        var document = LoadHarbour("harbour.fed");

        Assert.False(document.TryGetInteractionClass(name, out var interactionClass));
        Assert.Null(interactionClass);
    }

    [Fact]
    public void TheClassLookupsThrowForANullName() {
        var document = LoadHarbour("harbour.fed");

        Assert.Equal("qualifiedName", Assert.Throws<ArgumentNullException>(() => document.TryGetObjectClass(null!, out _)).ParamName);
        Assert.Equal("qualifiedName", Assert.Throws<ArgumentNullException>(() => document.TryGetInteractionClass(null!, out _)).ParamName);
    }

    [Fact]
    public void TryGetObjectClass_FindsTheFirstInPreOrderWhenTwoClassesShareAName() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var first = new FomObjectClass { Name = "HLAobjectRoot" };
        var firstVessel = new FomObjectClass { Name = "Vessel" };
        first.Children.Add(firstVessel);
        var second = new FomObjectClass { Name = "ObjectRoot" };
        second.Children.Add(new FomObjectClass { Name = "Vessel" });
        document.ObjectClasses.Add(first);
        document.ObjectClasses.Add(second);
        document.Seal();

        Assert.True(document.TryGetObjectClass("ObjectRoot.Vessel", out var vessel));
        Assert.Same(firstVessel, vessel);
        Assert.True(document.TryGetObjectClass("ObjectRoot", out var root));
        Assert.Same(first, root);
        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public void TheClassLookupsWorkBeforeTheDocumentIsSealed() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var root = new FomObjectClass { Name = "HLAobjectRoot", QualifiedName = "HLAobjectRoot" };
        var vessel = new FomObjectClass { Name = "Vessel", QualifiedName = "HLAobjectRoot.Vessel" };
        root.Children.Add(vessel);
        document.ObjectClasses.Add(root);
        var interactionRoot = new FomInteractionClass { Name = "HLAinteractionRoot", QualifiedName = "HLAinteractionRoot" };
        document.InteractionClasses.Add(interactionRoot);

        Assert.True(document.TryGetObjectClass("Vessel", out var found));
        Assert.Same(vessel, found);
        Assert.True(document.TryGetInteractionClass("InteractionRoot", out var foundRoot));
        Assert.Same(interactionRoot, foundRoot);
    }

    // ---- HlaWellKnownNames.WithoutRoot -----------------------------------------------------------

    [Theory]
    [InlineData("HLAobjectRoot.A.B", "A.B")]
    [InlineData("ObjectRoot.A.B", "A.B")]
    [InlineData("HLAinteractionRoot.A", "A")]
    [InlineData("InteractionRoot.A", "A")]
    [InlineData("HLAobjectRoot", "")]
    [InlineData("ObjectRoot", "")]
    [InlineData("HLAinteractionRoot", "")]
    [InlineData("InteractionRoot", "")]
    [InlineData("A.B", "A.B")]
    [InlineData("", "")]
    [InlineData("ObjectRootA.B", "ObjectRootA.B")]
    [InlineData("ObjectRoot.", "ObjectRoot.")]
    [InlineData("objectroot.A", "objectroot.A")]
    [InlineData("A.ObjectRoot.B", "A.ObjectRoot.B")]
    public void WithoutRoot_StripsALeadingRootSegment(string qualifiedName, string expected) {
        Assert.Equal(expected, HlaWellKnownNames.WithoutRoot(qualifiedName));
    }

    [Fact]
    public void WithoutRoot_ThrowsForANullName() {
        Assert.Equal("qualifiedName", Assert.Throws<ArgumentNullException>(() => HlaWellKnownNames.WithoutRoot(null!)).ParamName);
    }

    // ---- GetRtiName ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(FomStandard.Hla13, "ObjectRoot.Vessel.Tug")]
    [InlineData(FomStandard.Ieee1516_2000, "HLAobjectRoot.Vessel.Tug")]
    [InlineData(FomStandard.Ieee1516_2010, "HLAobjectRoot.Vessel.Tug")]
    [InlineData(FomStandard.Ieee1516_2025, "HLAobjectRoot.Vessel.Tug")]
    public void GetRtiName_UsesTheRootSpellingOfTheStandard(FomStandard standard, string expected) {
        Assert.True(LoadHarbour("harbour.fed").TryGetObjectClass("Vessel.Tug", out var fromFed));
        Assert.True(LoadHarbour("harbour.omt").TryGetObjectClass("Vessel.Tug", out var fromOmt));
        Assert.True(Ieee1516Document().TryGetObjectClass("Vessel.Tug", out var fromXml));

        Assert.Equal(expected, fromFed.GetRtiName(standard));
        Assert.Equal(expected, fromOmt.GetRtiName(standard));
        Assert.Equal(expected, fromXml.GetRtiName(standard));
    }

    [Theory]
    [InlineData(FomStandard.Hla13, "InteractionRoot.BerthRequest")]
    [InlineData(FomStandard.Ieee1516_2010, "HLAinteractionRoot.BerthRequest")]
    public void GetRtiName_OfAnInteractionUsesTheInteractionRoot(FomStandard standard, string expected) {
        Assert.True(LoadHarbour("harbour.fed").TryGetInteractionClass("BerthRequest", out var fromFed));
        Assert.True(LoadHarbour("harbour.omt").TryGetInteractionClass("BerthRequest", out var fromOmt));

        Assert.Equal(expected, fromFed.GetRtiName(standard));
        Assert.Equal(expected, fromOmt.GetRtiName(standard));
    }

    [Fact]
    public void GetRtiName_OfARootIsTheBareRootName() {
        var document = Ieee1516Document();

        Assert.Equal("ObjectRoot", document.ObjectClasses[0].GetRtiName(FomStandard.Hla13));
        Assert.Equal("HLAobjectRoot", document.ObjectClasses[0].GetRtiName(FomStandard.Ieee1516_2010));
        Assert.Equal("InteractionRoot", document.InteractionClasses[0].GetRtiName(FomStandard.Hla13));
        Assert.Equal("HLAinteractionRoot", document.InteractionClasses[0].GetRtiName(FomStandard.Ieee1516_2025));
    }

    [Fact]
    public void GetRtiName_ThrowsForAnUnknownStandard() {
        var document = Ieee1516Document();

        Assert.Equal("standard", Assert.Throws<ArgumentException>(() => document.ObjectClasses[0].GetRtiName(FomStandard.Unknown)).ParamName);
        Assert.Equal("standard", Assert.Throws<ArgumentException>(() => document.InteractionClasses[0].GetRtiName(FomStandard.Unknown)).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ObjectClasses[0].GetRtiName((FomStandard)99));
    }

    // ---- IsManagementObjectModel ------------------------------------------------------------------

    [Fact]
    public void IsManagementObjectModel_MarksTheManagerSubtreeOnly() {
        var document = Ieee1516Document();

        Assert.False(Object(document, "HLAobjectRoot").IsManagementObjectModel);
        Assert.True(Object(document, "HLAmanager").IsManagementObjectModel);
        Assert.True(Object(document, "HLAmanager.HLAfederate").IsManagementObjectModel);
        Assert.False(Object(document, "Vessel").IsManagementObjectModel);
        Assert.False(Object(document, "Vessel.Manager").IsManagementObjectModel);
        Assert.False(Interaction(document, "HLAinteractionRoot").IsManagementObjectModel);
        Assert.True(Interaction(document, "Manager.Federate.Report").IsManagementObjectModel);
        Assert.False(Interaction(document, "BerthRequest").IsManagementObjectModel);
    }

    [Fact]
    public void IsManagementObjectModel_IsFalseThroughoutADocumentWithoutAManager() {
        var document = LoadHarbour("harbour.fed");

        Assert.All(document.AllObjectClasses(), c => Assert.False(c.IsManagementObjectModel));
        Assert.All(document.AllInteractionClasses(), c => Assert.False(c.IsManagementObjectModel));
    }

    [Fact]
    public void IsManagementObjectModel_MarksATopLevelManagerOfADocumentWithoutARoot() {
        var document = new FomDocument { Standard = FomStandard.Hla13 };
        var manager = new FomObjectClass { Name = "Manager" };
        var federate = new FomObjectClass { Name = "Federate" };
        manager.Children.Add(federate);
        document.ObjectClasses.Add(manager);
        document.Seal();

        Assert.True(manager.IsManagementObjectModel);
        Assert.True(federate.IsManagementObjectModel);
    }

    private static FomDocument LoadHarbour(string fileName) =>
        FomLoader.Load(TestFiles.Path("Loader", fileName)).Document;

    private static FomObjectClass Object(FomDocument document, string name) {
        Assert.True(document.TryGetObjectClass(name, out var objectClass), name);
        return objectClass;
    }

    private static FomInteractionClass Interaction(FomDocument document, string name) {
        Assert.True(document.TryGetInteractionClass(name, out var interactionClass), name);
        return interactionClass;
    }

    /// <summary>
    /// A sealed IEEE 1516 document with the MOM sub-root, a federate class below it, and the
    /// harbour classes, including one named <c>Manager</c> that is not directly under the root.
    /// </summary>
    private static FomDocument Ieee1516Document() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };

        var root = new FomObjectClass { Name = "HLAobjectRoot" };
        var manager = new FomObjectClass { Name = "HLAmanager" };
        manager.Children.Add(new FomObjectClass { Name = "HLAfederate" });
        var vessel = new FomObjectClass { Name = "Vessel" };
        vessel.Children.Add(new FomObjectClass { Name = "Tug" });
        vessel.Children.Add(new FomObjectClass { Name = "Manager" });
        root.Children.Add(manager);
        root.Children.Add(vessel);
        document.ObjectClasses.Add(root);

        var interactionRoot = new FomInteractionClass { Name = "HLAinteractionRoot" };
        var interactionManager = new FomInteractionClass { Name = "Manager" };
        var federate = new FomInteractionClass { Name = "Federate" };
        federate.Children.Add(new FomInteractionClass { Name = "Report" });
        interactionManager.Children.Add(federate);
        interactionRoot.Children.Add(interactionManager);
        interactionRoot.Children.Add(new FomInteractionClass { Name = "BerthRequest" });
        document.InteractionClasses.Add(interactionRoot);

        document.Seal();
        return document;
    }
}
