using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// Correctness fixes: class-tree walking that survives cycles, a completeness check that
/// stays silent when it does not run, and datatype references reached through other datatypes.
/// </summary>
public sealed class CompletenessCorrectnessTests {
    // ---- TreeWalk.PreOrder ---------------------------------------------------------------------

    [Fact]
    public void ObjectPreOrder_IsPreOrderWithChildrenInListOrder() {
        var root = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(root, "Vessel");
        AddChild(vessel, "Tug");
        AddChild(vessel, "Ferry");
        var berth = AddChild(root, "Berth");
        AddChild(berth, "Quay");

        Assert.Equal(
            new[] { "HLAobjectRoot", "Vessel", "Tug", "Ferry", "Berth", "Quay" },
            TreeWalk.PreOrder(root, c => c.Children).Select(c => c.Name));
    }

    [Fact]
    public void InteractionPreOrder_IsPreOrderWithChildrenInListOrder() {
        var root = new FomInteractionClass { Name = "HLAinteractionRoot" };
        var berthing = new FomInteractionClass { Name = "Berthing" };
        var assigned = new FomInteractionClass { Name = "BerthAssigned" };
        var released = new FomInteractionClass { Name = "BerthReleased" };
        var tide = new FomInteractionClass { Name = "TideReport" };
        berthing.Children.Add(assigned);
        berthing.Children.Add(released);
        root.Children.Add(berthing);
        root.Children.Add(tide);

        Assert.Equal(
            new[] { "HLAinteractionRoot", "Berthing", "BerthAssigned", "BerthReleased", "TideReport" },
            TreeWalk.PreOrder(root, c => c.Children).Select(c => c.Name));
    }

    [Fact]
    public void PreOrder_OfALeaf_IsOnlyTheLeaf() {
        var leaf = ObjectClass("Buoy");

        Assert.Same(leaf, Assert.Single(TreeWalk.PreOrder(leaf, c => c.Children)));
    }

    [Fact]
    public void ObjectPreOrder_TerminatesWhenAChildLoopsBackToAnAncestor() {
        var root = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(root, "Vessel");
        var tug = AddChild(vessel, "Tug");
        tug.Children.Add(root);

        Assert.Equal(new[] { root, vessel, tug }, TreeWalk.PreOrder(root, c => c.Children).Take(10).ToArray());
    }

    [Fact]
    public void InteractionPreOrder_TerminatesWhenAClassIsItsOwnChild() {
        var root = new FomInteractionClass { Name = "HLAinteractionRoot" };
        root.Children.Add(root);

        Assert.Equal(new[] { root }, TreeWalk.PreOrder(root, c => c.Children).Take(10).ToArray());
    }

    [Fact]
    public void PreOrder_YieldsAClassReachedTwiceOnlyOnce() {
        var root = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(root, "Vessel");
        var berth = AddChild(root, "Berth");
        var shared = ObjectClass("Pontoon");
        vessel.Children.Add(shared);
        berth.Children.Add(shared);

        Assert.Equal(new[] { root, vessel, shared, berth }, TreeWalk.PreOrder(root, c => c.Children).Take(10).ToArray());
    }

    /// <summary>
    /// A very deep chain is walked without recursion. The walk runs on a thread with a small fixed
    /// stack, so a recursive walk would overflow deterministically rather than depending on the
    /// test host's stack size.
    /// </summary>
    [Fact]
    public void PreOrder_WalksAVeryDeepChain() {
        const int depth = 20_000;
        var root = ObjectClass("Level0");
        var current = root;
        for (var level = 1; level < depth; level++) {
            current = AddChild(current, "Level" + level);
        }

        var walked = new List<FomObjectClass>();
        Exception? failure = null;
        var walker = new Thread(
            () => {
                // Caught here so a regression fails this test instead of crashing the test host.
                try {
                    walked.AddRange(TreeWalk.PreOrder(root, c => c.Children));
                } catch (Exception ex) {
                    failure = ex;
                }
            },
            256 * 1024);
        walker.Start();
        Assert.True(walker.Join(TimeSpan.FromSeconds(30)), "The walk did not finish.");

        Assert.Null(failure);
        Assert.Equal(depth, walked.Count);
        Assert.Same(current, walked[walked.Count - 1]);
    }

    [Fact]
    public void AllObjectClasses_KeepsDocumentOrderAcrossRoots() {
        var document = Module();
        var first = ObjectClass("HLAobjectRoot");
        AddChild(first, "Vessel");
        var second = ObjectClass("OtherRoot");
        AddChild(second, "Crane");
        document.ObjectClasses.Add(first);
        document.ObjectClasses.Add(second);

        Assert.Equal(
            new[] { "HLAobjectRoot", "Vessel", "OtherRoot", "Crane" },
            document.AllObjectClasses().Select(c => c.Name));
    }

    // ---- whether the check runs --------------------------------------------------------------

    [Fact]
    public void ACheckedCompleteDocument_GetsNoCompletenessDiagnostics() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "CallSign", DataType = "HLAunicodeString" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    [Fact]
    public void ACheckedIncompleteDocument_GetsAWarningForTheMissingType() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Draught", DataType = "Metres" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal(DiagnosticSeverity.Warning, missing.Severity);
        Assert.Equal(FomDiagnosticCategory.Completeness, missing.Category);
        Assert.Equal(FomDiagnosticCodes.DataTypeNotDefined, missing.Code);
        Assert.Equal("Metres", missing.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.Vessel.Draught" }, missing.RelatedElements);
        Assert.Equal("Datatype 'Metres' is used by 1 element but defined nowhere.", missing.Message);
        Assert.Null(missing.SourceFile);
        Assert.Null(missing.Line);
        Assert.Null(missing.Snippet);
    }

    [Theory]
    [InlineData(FomStandard.Hla13)]
    [InlineData(FomStandard.Unknown)]
    public void AnUncheckedStandard_GetsNoCompletenessDiagnostics(FomStandard standard) {
        var document = new FomDocument { Standard = standard };
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Draught", DataType = "Metres" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    [Fact]
    public void AFailedLoad_HasNoCompletenessDiagnostics() {
        var missing = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-completeness-missing-" + Guid.NewGuid().ToString("N") + ".xml");

        var result = FomLoader.Load(missing);

        Assert.True(result.HasErrors);
        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
    }

    [Fact]
    public void AFileFollowingNoStandard_HasNoCompletenessDiagnostics() {
        var result = FomLoader.Load(TestFiles.Path("Loader", "not-a-fom.txt"));

        Assert.True(result.HasErrors);
        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
    }

    // ---- references reached through datatypes ------------------------------------------------

    [Fact]
    public void AMissingSimpleRepresentation_IsReportedAgainstTheSimpleType() {
        var document = Module();
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Knots", Representation = "Float32Harbour" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("Float32Harbour", missing.Subject);
        Assert.Equal("Knots", Assert.Single(missing.RelatedElements));
    }

    [Fact]
    public void AMissingEnumeratedRepresentation_IsReportedAgainstTheEnumeratedType() {
        var document = Module();
        document.DataTypes.EnumeratedDataTypes.Add(new EnumeratedDataType { Name = "TideEnum", Representation = "Octet8Harbour" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("Octet8Harbour", missing.Subject);
        Assert.Equal("TideEnum", Assert.Single(missing.RelatedElements));
    }

    [Fact]
    public void AMissingDiscriminantType_IsReportedAgainstTheVariant() {
        var document = Module();
        document.DataTypes.VariantRecordDataTypes.Add(new VariantRecordDataType {
            Name = "BerthStateVariant",
            Discriminant = "Kind",
            DataType = "BerthKindEnum",
        });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("BerthKindEnum", missing.Subject);
        Assert.Equal("BerthStateVariant", Assert.Single(missing.RelatedElements));
    }

    [Fact]
    public void AMissingAlternativeType_IsReportedAgainstTheVariantAndAlternative() {
        var document = Module();
        var variant = new VariantRecordDataType { Name = "BerthStateVariant", DataType = "HLAinteger32BE" };
        variant.Alternatives.Add(new VariantAlternative { Name = "Occupied", DataType = "VesselRef" });
        variant.Alternatives.Add(new VariantAlternative { Name = "Free", DataType = "NA" });
        variant.Alternatives.Add(new VariantAlternative { Name = "Closed" });
        document.DataTypes.VariantRecordDataTypes.Add(variant);

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("VesselRef", missing.Subject);
        Assert.Equal("BerthStateVariant.Occupied", Assert.Single(missing.RelatedElements));
    }

    [Fact]
    public void RepresentationsTheDocumentOrTheMimDefine_AreNotMissing() {
        var document = Module();
        document.DataTypes.BasicDataRepresentations.Add(new BasicDataType { Name = "Float32Harbour" });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Knots", Representation = "Float32Harbour" });
        document.DataTypes.EnumeratedDataTypes.Add(new EnumeratedDataType { Name = "TideEnum", Representation = "HLAoctet" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    [Fact]
    public void ABlankRepresentation_IsNotAReference_AndPaddingIsTrimmed() {
        var document = Module();
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Blank", Representation = "   " });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Unset" });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Padded", Representation = " Float32Harbour " });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("Float32Harbour", missing.Subject);
        Assert.Equal("Padded", Assert.Single(missing.RelatedElements));
    }

    /// <summary>Every user is listed by qualified name, in document order, and the count is the use count.</summary>
    [Fact]
    public void UsersAreListedCompletelyByQualifiedName() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Ref", DataType = "VesselRef" });

        var interaction = new FomInteractionClass { Name = "Arrival", QualifiedName = "HLAinteractionRoot.Arrival" };
        interaction.Parameters.Add(new FomParameter { Name = "Who", DataType = "VesselRef" });
        document.InteractionClasses.Add(interaction);

        var record = new FixedRecordDataType { Name = "BerthingStruct" };
        record.Fields.Add(new RecordField { Name = "Vessel", DataType = "VesselRef" });
        document.DataTypes.FixedRecordDataTypes.Add(record);
        document.DataTypes.ArrayDataTypes.Add(new ArrayDataType { Name = "VesselRefArray", DataType = "VesselRef" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal(
            new[] { "HLAobjectRoot.Vessel.Ref", "HLAinteractionRoot.Arrival.Who", "BerthingStruct.Vessel", "VesselRefArray" },
            missing.RelatedElements);
        Assert.Equal("Datatype 'VesselRef' is used by 4 elements but defined nowhere.", missing.Message);
    }

    [Fact]
    public void ALoadedModule_ReportsTypesReachedThroughItsDatatypes() {
        var result = FomLoader.Load(TestFiles.Path("Completeness", "harbour-moorings.xml"));

        Assert.False(result.HasErrors);

        var usedBy = result.Diagnostics
            .Where(d => d.Category == FomDiagnosticCategory.Completeness)
            .ToDictionary(d => d.Subject!, d => Assert.Single(d.RelatedElements));
        Assert.Equal(4, usedBy.Count);
        Assert.Equal("Kilonewtons", usedBy["Float32Harbour"]);
        Assert.Equal("MooringKindEnum", usedBy["Octet8Harbour"]);
        Assert.Equal("MooringStateVariant", usedBy["MooringStateKind"]);
        Assert.Equal("MooringStateVariant.TautLoad", usedBy["LoadCellReading"]);
    }

    // ---- documents with errors, and classes met twice ------------------------------------------

    [Theory]
    [InlineData("<objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\"><objectClasses>")]
    [InlineData("<objectModel><objectClasses>")]
    public void AMalformed1516File_HasNoCompletenessDiagnostics(string content) {
        var path = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-completeness-malformed-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, content);
        try {
            var result = FomLoader.Load(path);

            Assert.True(result.HasErrors);
            Assert.Equal(FomStandard.Ieee1516_2010, result.Document.Standard);
            Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ADocumentWithErrorsButContent_IsStillChecked() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Draught", DataType = "Metres" });
        document.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Error, FomDiagnosticCategory.Content, "Unexpected element."));

        Assert.Equal("Metres", Assert.Single(FomCompleteness.Check(document)).Subject);
    }

    [Fact]
    public void AllObjectClasses_YieldsAClassSharedBetweenRootsOnce() {
        var document = Module();
        var first = ObjectClass("HLAobjectRoot");
        var second = ObjectClass("OtherRoot");
        var shared = ObjectClass("Pontoon");
        first.Children.Add(shared);
        second.Children.Add(shared);
        document.ObjectClasses.Add(first);
        document.ObjectClasses.Add(second);

        Assert.Equal(new[] { first, shared, second }, document.AllObjectClasses().Take(10).ToArray());
        Assert.Equal(3, document.AllObjectClasses().Count);
    }

    [Fact]
    public void AllObjectClasses_YieldsARootAlsoListedAsAChildOnce() {
        var document = Module();
        var root = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(root, "Vessel");
        document.ObjectClasses.Add(root);
        document.ObjectClasses.Add(vessel);

        Assert.Equal(new[] { root, vessel }, document.AllObjectClasses().Take(10).ToArray());
    }

    [Fact]
    public void AllInteractionClasses_YieldsAClassSharedBetweenRootsOnce() {
        var document = Module();
        var first = new FomInteractionClass { Name = "HLAinteractionRoot" };
        var second = new FomInteractionClass { Name = "OtherRoot" };
        var shared = new FomInteractionClass { Name = "TideReport" };
        shared.Parameters.Add(new FomParameter { Name = "Height", DataType = "Metres" });
        first.Children.Add(shared);
        second.Children.Add(shared);
        document.InteractionClasses.Add(first);
        document.InteractionClasses.Add(second);

        Assert.Equal(new[] { first, shared, second }, document.AllInteractionClasses().Take(10).ToArray());
        Assert.Equal(1, document.ParameterCount);
        Assert.Single(Assert.Single(FomCompleteness.Check(document)).RelatedElements);
    }

    [Fact]
    public void PreOrder_SkipsNullChildren() {
        var root = ObjectClass("HLAobjectRoot");
        root.Children.Add(null!);
        var vessel = AddChild(root, "Vessel");

        Assert.Equal(new[] { root, vessel }, TreeWalk.PreOrder(root, c => c.Children).Take(10).ToArray());
    }

    [Fact]
    public void AllObjectClasses_SkipsNullRoots() {
        var document = Module();
        var first = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(first, "Vessel");
        var second = ObjectClass("OtherRoot");
        document.ObjectClasses.Add(first);
        document.ObjectClasses.Add(null!);
        document.ObjectClasses.Add(second);

        Assert.Equal(new[] { first, vessel, second }, document.AllObjectClasses().Take(10).ToArray());
        Assert.Equal(3, document.AllObjectClasses().Count);
    }

    [Fact]
    public void PreOrder_ToleratesChildrenChangedMidWalk() {
        var root = ObjectClass("HLAobjectRoot");
        var vessel = AddChild(root, "Vessel");
        var berth = AddChild(root, "Berth");

        var walked = new List<FomObjectClass>();
        foreach (var node in TreeWalk.PreOrder(root, c => c.Children)) {
            walked.Add(node);
            if (ReferenceEquals(node, vessel)) {
                while (root.Children.Count > 0) {
                    root.Children.RemoveAt(0);
                }
            }
        }

        Assert.Equal(new[] { root, vessel, berth }, walked);
    }

    // ---- builders ----------------------------------------------------------------------------

    private static FomDocument Module() => new() { Standard = FomStandard.Ieee1516_2010 };

    private static FomObjectClass ObjectClass(string name) => new() { Name = name, QualifiedName = name };

    private static FomObjectClass AddChild(FomObjectClass parent, string name) {
        var child = new FomObjectClass { Name = name, QualifiedName = parent.QualifiedName + "." + name, Parent = parent };
        parent.Children.Add(child);
        return child;
    }

    private static FomObjectClass Vessel(FomDocument document) {
        var root = ObjectClass("HLAobjectRoot");
        document.ObjectClasses.Add(root);
        return AddChild(root, "Vessel");
    }
}
