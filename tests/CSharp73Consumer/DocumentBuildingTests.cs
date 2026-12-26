using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// Walking a document parents first, building one in any order, every public constructor, the
    /// identification builder, diagnostics and the builder's documented exceptions, in C# 7.3.
    /// </summary>
    public sealed class DocumentBuildingTests {
        [Fact]
        public void AllObjectClasses_ListParentsBeforeTheirChildren() {
            FomDocument doc = SampleDocument.Build();
            var seen = new HashSet<FomObjectClass>();

            foreach (FomObjectClass cls in doc.AllObjectClasses()) {
                Assert.True(cls.Parent == null || seen.Contains(cls.Parent), cls.QualifiedName);
                Assert.True(seen.Add(cls), cls.QualifiedName);
            }

            FomObjectClass vessel;
            Assert.True(doc.TryGetObjectClass("HLAobjectRoot.Vessel", out vessel));
            Assert.Equal(new[] { "CallSign", "Draught", "Position", "Mooring", "Hatches" }, vessel.Attributes.Select(a => a.Name));
            Assert.Equal(new[] { "BerthZone" }, vessel.Attributes[1].Dimensions);
            Assert.Equal("4", vessel.Attributes[4].Cardinality.Text);
            Assert.Equal(new[] { "Dependency: HarbourBase", "Port handbook" }, doc.Identification.References.Select(r => r.ToString()));
            Assert.Equal(9, doc.AttributeCount);
            Assert.Equal(3, doc.ParameterCount);
            Assert.Equal(9, doc.DataTypes.AllDataTypes().Count);
            Assert.Single(doc.Dimensions);
        }

        [Fact]
        public void AddObjectClass_LinksClassesInAnyOrderAndComputesQualifiedNames() {
            var root = new FomObjectClass("HLAobjectRoot");
            var vessel = new FomObjectClass("Vessel", attributes: new[] { new FomAttribute("Draught", dataType: "Metres", cardinality: "1") });
            var tug = new FomObjectClass("Tug", attributes: new[] { new FomAttribute("BollardPull", dataType: "Tonnes") });
            var id = new ModelIdentificationBuilder { Name = "Harbour" };
            id.References.Add(new ModelReference(null, "Dependency: HarbourBase"));

            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010) { SourcePath = "harbour.xml", SourceNamespace = null, Identification = id.Build() };
            builder.AddObjectClass(tug, vessel);
            builder.AddObjectClass(root);
            builder.AddObjectClass(vessel, root);
            builder.AddDiagnostic(new FomDiagnostic(DiagnosticSeverity.Warning, FomDiagnosticCategory.Completeness, "Datatype 'Tonnes' is used by 1 element but defined nowhere.", code: "FOM8001", subject: "Tonnes", relatedElements: new[] { "HLAobjectRoot.Vessel.Tug.BollardPull" }));
            FomDocument doc = builder.Build();

            Assert.Equal(new[] { "HLAobjectRoot", "HLAobjectRoot.Vessel", "HLAobjectRoot.Vessel.Tug" }, doc.AllObjectClasses().Select(c => c.QualifiedName));
            Assert.Equal("HLAobjectRoot.Vessel.Draught", vessel.Attributes[0].QualifiedName);
            Assert.Equal(FomCardinalityKind.Fixed, vessel.Attributes[0].Cardinality.Kind);
            Assert.Equal("Dependency: HarbourBase", doc.Identification.References[0].ToString());
            Assert.Equal("FOM8001", Assert.Single(doc.Diagnostics).Code);
            Assert.False(doc.HasErrors);
            Assert.Equal(2, tug.Depth);
        }

        [Fact]
        public void EveryConstructor_KeepsItsValuesAndBuildComputesQualifiedNames() {
            FomDocument doc = SampleDocument.Build();

            Assert.Equal(FomStandard.Ieee1516_2010, doc.Standard);
            Assert.Equal(SampleDocument.SourcePath, doc.SourcePath);
            Assert.Equal("Seconds.", doc.Time.LookaheadSemantics);
            Assert.False(doc.Time.IsEmpty);
            Assert.True(new FomTime().IsEmpty);

            FomObjectClass vessel;
            Assert.True(doc.TryGetObjectClass("HLAobjectRoot.Vessel", out vessel));
            FomAttribute draught = vessel.Attributes[1];
            Assert.Equal("HLAobjectRoot.Vessel.Draught", draught.QualifiedName);
            Assert.Equal("On change", draught.UpdateCondition);
            Assert.Equal("Perfect", draught.AccuracyCondition);
            Assert.Equal(FomTransportationKind.BestEffort, draught.TransportationKind);
            Assert.Equal(FomOrderKind.Receive, draught.OrderKind);
            Assert.Equal(FomCardinalityKind.Unspecified, draught.Cardinality.Kind);

            FomInteractionClass berthAssigned;
            Assert.True(doc.TryGetInteractionClass("BerthAssigned", out berthAssigned));
            Assert.Equal("HLAinteractionRoot.BerthAssigned.Vessel", berthAssigned.Parameters[1].QualifiedName);
            Assert.Equal(new[] { "BerthZone" }, berthAssigned.Dimensions);
            Assert.Equal("Quay", berthAssigned.RoutingSpace);

            Assert.Equal("MooringKind.Parted", doc.DataTypes.EnumeratedDataTypes[0].Enumerators[2].QualifiedName);
            Assert.Equal("Position.Y", doc.DataTypes.FixedRecordDataTypes[0].Fields[1].QualifiedName);
            Assert.Equal("MooringState.Unknown", doc.DataTypes.VariantRecordDataTypes[0].Alternatives[2].QualifiedName);
            Assert.Equal("Octet8Harbour", doc.DataTypes.BasicDataRepresentations[0].QualifiedName);
            Assert.Equal(FomDataTypeOrigin.Document, doc.DataTypes.BasicDataRepresentations[0].Origin);

            Assert.Equal("[0..16)", doc.Dimensions[0].Value);
            Assert.Equal(new[] { "BerthZone" }, doc.RoutingSpaces[0].Dimensions);
            Assert.Equal("Yes", doc.Transportations[0].Reliable);
            Assert.Equal("Achieve", doc.Synchronizations[0].Capability);
            Assert.Equal("1", doc.UpdateRates[0].Rate);
            Assert.Equal("Enabled", doc.Switches[0].IsEnabled);
            Assert.Equal("HLAunicodeString", doc.Tags[0].DataType);
            Assert.Equal("N1", doc.Notes[0].Label);
            Assert.Equal("Note1", doc.Notes[0].QualifiedName);
        }

        [Fact]
        public void ConstructorChildLists_AreCopiedInOrder() {
            var attributes = new List<FomAttribute> { new FomAttribute("A"), new FomAttribute("B") };

            var cls = new FomObjectClass("Owner", attributes: attributes);
            attributes.Add(new FomAttribute("C"));

            Assert.Equal(new[] { "A", "B" }, cls.Attributes.Select(a => a.Name));
        }

        [Fact]
        public void AChildGivenToTwoOwners_Throws() {
            var shared = new FomAttribute("Shared");
            var first = new FomObjectClass("First", attributes: new[] { shared });

            Assert.Throws<ArgumentException>(() => new FomObjectClass("Second", attributes: new[] { shared }));
            Assert.Single(first.Attributes);

            var enumerator = new EnumeratorValue("On", "1");
            var owner = new EnumeratedDataType("Switch", "HLAoctet", enumerators: new[] { enumerator });
            Assert.Throws<ArgumentException>(() => new EnumeratedDataType("Other", "HLAoctet", enumerators: new[] { enumerator }));
            Assert.Same(enumerator, owner.Enumerators[0]);
        }

        [Fact]
        public void Builder_ThrowsForEachDocumentedMisuse() {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FomDocumentBuilder((FomStandard)99));

            var builder = new FomDocumentBuilder(FomStandard.Hla13);
            Assert.Throws<ArgumentNullException>(() => builder.AddObjectClass(null));
            Assert.Throws<ArgumentNullException>(() => builder.AddDataType(null));
            Assert.Throws<ArgumentNullException>(() => builder.Identification = null);
            Assert.Throws<ArgumentNullException>(() => builder.Time = null);

            var root = new FomObjectClass("ObjectRoot");
            builder.AddObjectClass(root);
            Assert.Throws<ArgumentException>(() => builder.AddObjectClass(root));
            Assert.Throws<ArgumentException>(() => new FomDocumentBuilder(FomStandard.Hla13).AddObjectClass(root));

            builder.Build();
            Assert.Throws<InvalidOperationException>(() => builder.Build());
            Assert.Throws<InvalidOperationException>(() => builder.AddNote(new FomNote("Late")));
            Assert.Throws<InvalidOperationException>(() => builder.SourcePath = "late.fed");
        }

        [Fact]
        public void Builder_ThrowsAtBuildForAParentThatWasNeverAdded() {
            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
            builder.AddObjectClass(new FomObjectClass("Child"), new FomObjectClass("NeverAdded"));

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Fact]
        public void Builder_ReportsAParentLoopAsAStructureError() {
            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
            var a = new FomObjectClass("A");
            var b = new FomObjectClass("B");
            builder.AddObjectClass(a, b);
            builder.AddObjectClass(b, a);

            FomDocument doc = builder.Build();

            FomDiagnostic cycle = Assert.Single(doc.Diagnostics);
            Assert.Equal("FOM7002", cycle.Code);
            Assert.Equal(FomDiagnosticCategory.Structure, cycle.Category);
            Assert.True(doc.HasErrors);
            Assert.Null(doc.ObjectClasses[0].Parent);
        }

        [Fact]
        public void ModelIdentificationBuilder_RoundTripsThroughToBuilder() {
            ModelIdentification original = SampleDocument.Build().Identification;

            ModelIdentificationBuilder copy = original.ToBuilder();
            copy.Keywords.Add("tugs");
            ModelIdentification edited = copy.Build();

            Assert.Equal(new[] { "harbour" }, original.Keywords);
            Assert.Equal(new[] { "harbour", "tugs" }, edited.Keywords);
            Assert.Equal(original.Glyph, edited.Glyph);
            Assert.Equal(original.References.Select(r => r.ToString()), edited.References.Select(r => r.ToString()));
            Assert.Empty(new ModelIdentificationBuilder().Build().References);
            Assert.Throws<ArgumentNullException>(() => copy.Keywords.Add(null));
        }

        [Theory]
        [InlineData("Dependency", "HarbourBase", "Dependency: HarbourBase")]
        [InlineData(null, "HarbourBase", "HarbourBase")]
        [InlineData("  ", "HarbourBase", "HarbourBase")]
        public void ModelReference_ToStringJoinsTheStatedParts(string type, string identification, string expected) {
            Assert.Equal(expected, new ModelReference(type, identification).ToString());
        }

        [Fact]
        public void FomDiagnostic_IsImmutableDataWithNamedOptionalArguments() {
            var related = new List<string> { "ModuleA.xml", "ModuleB.xml" };

            var diagnostic = new FomDiagnostic(
                DiagnosticSeverity.Error,
                FomDiagnosticCategory.Reading,
                "The harbour file could not be read.",
                sourceFile: "harbour.xml",
                line: 12,
                subject: "HLAobjectRoot.Vessel",
                relatedElements: related);
            related.Add("ModuleC.xml");

            Assert.Null(diagnostic.Code);
            Assert.Equal(12, diagnostic.Line);
            Assert.Null(diagnostic.Column);
            Assert.Null(diagnostic.Snippet);
            Assert.Equal(new[] { "ModuleA.xml", "ModuleB.xml" }, diagnostic.RelatedElements);
            Assert.Empty(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Loader, "Note.").RelatedElements);
            Assert.Contains("harbour.xml(12)", diagnostic.ToString());

            Assert.Throws<ArgumentNullException>(() => new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Loader, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FomDiagnostic((DiagnosticSeverity)7, FomDiagnosticCategory.Loader, "x"));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FomDiagnostic(DiagnosticSeverity.Info, (FomDiagnosticCategory)70, "x"));
        }

        [Fact]
        public void DiagnosticSnippet_KeepsTheMarkedSpan() {
            FomDiagnostic diagnostic = SampleDocument.Build().Diagnostics[0];

            DiagnosticSnippet snippet = diagnostic.Snippet;
            Assert.Equal(1, snippet.FirstLineNumber);
            Assert.Equal("  <objects>", snippet.Lines[snippet.MarkLine - snippet.FirstLineNumber]);
            Assert.Equal(3, snippet.MarkColumn);
            Assert.Equal(9, snippet.MarkLength);
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(1, new[] { "one" }, 2, 1, 1));
        }
    }
}
