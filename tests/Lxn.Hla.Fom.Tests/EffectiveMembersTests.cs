using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The one statement of what a class actually has: <see cref="FomObjectClass.EffectiveAttributes"/>,
/// <see cref="FomInteractionClass.EffectiveParameters"/> and the Try lookups over them.
/// </summary>
/// <remarks>
/// Worth its own tests because it is shared. A rule with four callers that disagree is four bugs;
/// a rule with four callers that agree is one place to fix.
/// </remarks>
public sealed class EffectiveMembersTests {
    // ---- the inheritance rule ------------------------------------------------------------------

    /// <summary>A class has its own members and every ancestor's, ancestors first.</summary>
    [Fact]
    public void InheritedMembersComeFirstAndInDeclarationOrder() {
        var (_, _, tug) = Chain();

        Assert.Equal(
            new[] { "privilegeToDelete", "Draught", "BollardPull" },
            tug.EffectiveAttributes().Select(e => e.Attribute.Name).ToArray());

        Assert.Equal(
            new[] { "ObjectRoot", "Vessel", "Tug" },
            tug.EffectiveAttributes().Select(e => e.DeclaredBy.Name).ToArray());
    }

    /// <summary>A member redeclared on a subclass stays with the ancestor that introduced it.</summary>
    /// <remarks>
    /// Inheritance in the OMT is by name, so a subclass redeclaring an attribute has not gained one.
    /// Listing it twice would give the class a member it does not have.
    /// </remarks>
    [Fact]
    public void ARedeclaredMemberIsCountedOnceAgainstItsOriginalOwner() {
        var (_, vessel, tug) = Chain();
        tug.Attributes.Add(new FomAttribute { Name = "Draught" });

        var effective = tug.EffectiveAttributes();

        Assert.Equal(3, effective.Count);
        Assert.Equal(1, effective.ToList().FindIndex(e => e.Attribute.Name == "Draught"));
        Assert.Same(vessel, Assert.Single(effective, e => e.Attribute.Name == "Draught").DeclaredBy);
        Assert.True(tug.TryGetAttribute("Draught", out var draught));
        Assert.Same(vessel, draught.DeclaredBy);
        Assert.Same(vessel.Attributes[0], draught.Attribute);
    }

    /// <summary>Names are matched ordinally: a different case is a different member.</summary>
    [Fact]
    public void MembersDifferingOnlyInCaseAreDistinct() {
        var (_, _, tug) = Chain();
        tug.Attributes.Add(new FomAttribute { Name = "draught" });

        Assert.Equal(4, tug.EffectiveAttributes().Count);
        Assert.True(tug.TryGetAttribute("draught", out var lower));
        Assert.Same(tug, lower.DeclaredBy);
        Assert.False(tug.TryGetAttribute("BOLLARDPULL", out _));
    }

    /// <summary>
    /// A class that is somehow its own ancestor terminates.
    /// </summary>
    /// <remarks>
    /// A sealed document has no cycles, but a class still being assembled may: the walk must stop
    /// rather than climb <c>Parent</c> for ever.
    /// </remarks>
    [Fact]
    public void ACycleInTheParentChainOfAnUnsealedClassTerminates() {
        var (root, _, tug) = Chain();

        // The malformed part: the root's parent is its own grandchild.
        root.Parent = tug;

        var names = tug.EffectiveAttributes().Select(e => e.Attribute.Name).ToList();

        Assert.Contains("BollardPull", names);
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>An interaction with no parameters anywhere in its chain has none.</summary>
    [Fact]
    public void AnInteractionWithNoParametersHasNone() {
        var root = new FomInteractionClass { Name = "InteractionRoot", QualifiedName = "InteractionRoot" };
        var order = new FomInteractionClass { Name = "Order", QualifiedName = "InteractionRoot.Order", Parent = root };
        root.Children.Add(order);

        Assert.Empty(order.EffectiveParameters());
        Assert.False(order.TryGetParameter("Table", out var missing));
        Assert.Null(missing);
    }

    /// <summary>Parameters are inherited the same way attributes are.</summary>
    [Fact]
    public void ParametersAreInheritedTheSameWay() {
        var root = new FomInteractionClass { Name = "InteractionRoot", QualifiedName = "InteractionRoot" };
        root.Parameters.Add(new FomParameter { Name = "Sender" });

        var order = new FomInteractionClass { Name = "Order", QualifiedName = "InteractionRoot.Order", Parent = root };
        order.Parameters.Add(new FomParameter { Name = "Table" });
        order.Parameters.Add(new FomParameter { Name = "Sender" });
        root.Children.Add(order);

        Assert.Equal(
            new[] { "Sender", "Table" },
            order.EffectiveParameters().Select(e => e.Parameter.Name).ToArray());
        Assert.Equal(new[] { root, order }, order.EffectiveParameters().Select(e => e.DeclaredBy));
        Assert.True(order.TryGetParameter("Sender", out var sender));
        Assert.Same(root, sender.DeclaredBy);
        Assert.True(order.TryGetParameter("Table", out var table));
        Assert.Same(order, table.DeclaredBy);
    }

    // ---- lookups ---------------------------------------------------------------------------------

    [Fact]
    public void TryGetAttribute_FindsDeclaredAndInheritedAttributes() {
        var document = LoadHarbourFed();
        Assert.True(document.TryGetObjectClass("ObjectRoot.Vessel.Tug", out var tug));

        Assert.True(tug.TryGetAttribute("BollardPull", out var own));
        Assert.Same(tug, own.DeclaredBy);
        Assert.True(tug.TryGetAttribute("Draught", out var inherited));
        Assert.Equal("Vessel", inherited.DeclaredBy.Name);
        Assert.Equal("ObjectRoot.Vessel.Draught", inherited.Attribute.QualifiedName);
        Assert.True(tug.TryGetAttribute("privilegeToDelete", out var fromRoot));
        Assert.Null(fromRoot.DeclaredBy.Parent);
    }

    [Fact]
    public void TryGetAttribute_ReturnsFalseForAnUnknownOrEmptyName() {
        var document = LoadHarbourFed();
        Assert.True(document.TryGetObjectClass("Crane", out var crane));

        Assert.False(crane.TryGetAttribute("BollardPull", out var missing));
        Assert.Null(missing);
        Assert.False(crane.TryGetAttribute("", out _));
    }

    [Fact]
    public void TryGetAttribute_ThrowsForANullName() {
        var (_, _, tug) = Chain();

        var error = Assert.Throws<ArgumentNullException>(() => tug.TryGetAttribute(null!, out _));
        Assert.Equal("name", error.ParamName);
    }

    [Fact]
    public void TryGetParameter_ThrowsForANullName() {
        var interaction = new FomInteractionClass { Name = "InteractionRoot" };

        var error = Assert.Throws<ArgumentNullException>(() => interaction.TryGetParameter(null!, out _));
        Assert.Equal("name", error.ParamName);
    }

    [Fact]
    public void ALoadedDocumentGivesEffectiveMembersForEveryClass() {
        var document = LoadHarbourFed();

        Assert.Equal(
            new[] { "privilegeToDelete", "Name", "Draught", "BollardPull" },
            document.AllObjectClasses().Single(c => c.Name == "Tug").EffectiveAttributes().Select(e => e.Attribute.Name));
        Assert.Equal(
            new[] { "VesselName", "BerthNumber" },
            document.AllInteractionClasses().Single(c => c.Name == "BerthRequest").EffectiveParameters().Select(e => e.Parameter.Name));
    }

    // ---- caching ---------------------------------------------------------------------------------

    [Fact]
    public void ASealedClassCachesItsEffectiveMembers() {
        var document = LoadHarbourFed();
        var tug = document.AllObjectClasses().Single(c => c.Name == "Tug");
        var request = document.AllInteractionClasses().Single(c => c.Name == "BerthRequest");

        Assert.Same(tug.EffectiveAttributes(), tug.EffectiveAttributes());
        Assert.Same(request.EffectiveParameters(), request.EffectiveParameters());
        Assert.True(tug.TryGetAttribute("Name", out var first));
        Assert.True(tug.TryGetAttribute("Name", out var second));
        Assert.Same(first, second);
        Assert.Same(tug.EffectiveAttributes()[1], first);
    }

    [Fact]
    public void AnUnsealedClassSeesMembersAddedAfterAnEarlierCall() {
        var (_, _, tug) = Chain();
        Assert.Equal(3, tug.EffectiveAttributes().Count);

        tug.Attributes.Add(new FomAttribute { Name = "Fenders" });

        Assert.Equal(4, tug.EffectiveAttributes().Count);
        Assert.True(tug.TryGetAttribute("Fenders", out _));
    }

    [Fact]
    public void TheEffectiveListCannotBeChangedThroughACast() {
        var document = LoadHarbourFed();
        var tug = document.AllObjectClasses().Single(c => c.Name == "Tug");

        Assert.Throws<NotSupportedException>(() => ((IList<EffectiveAttribute>)tug.EffectiveAttributes()).Clear());
    }

    private static FomDocument LoadHarbourFed() =>
        FomLoader.Load(TestFiles.Path("Loader", "harbour.fed")).Document;

    /// <summary>A three-deep chain with one attribute declared at each level.</summary>
    private static (FomObjectClass Root, FomObjectClass Vessel, FomObjectClass Tug) Chain() {
        var root = new FomObjectClass { Name = "ObjectRoot", QualifiedName = "ObjectRoot" };
        root.Attributes.Add(new FomAttribute { Name = "privilegeToDelete" });

        var vessel = new FomObjectClass { Name = "Vessel", QualifiedName = "ObjectRoot.Vessel", Parent = root };
        vessel.Attributes.Add(new FomAttribute { Name = "Draught" });

        var tug = new FomObjectClass { Name = "Tug", QualifiedName = "ObjectRoot.Vessel.Tug", Parent = vessel };
        tug.Attributes.Add(new FomAttribute { Name = "BollardPull" });

        root.Children.Add(vessel);
        vessel.Children.Add(tug);

        return (root, vessel, tug);
    }
}
