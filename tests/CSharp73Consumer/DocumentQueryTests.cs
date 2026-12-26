using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// Walks, lookups, inheritance and datatype resolution on a document, in C# 7.3 against the public surface only.
    /// </summary>
    public sealed class DocumentQueryTests {
        [Fact]
        public void AllObjectClasses_AndEffectiveAttributes_KeepDeclarationOrder() {
            FomDocument doc = SampleDocument.Build();

            List<string> tree = doc.AllObjectClasses().Select(c => new string(' ', c.Depth) + c.Name).ToList();
            Assert.Equal(new[] { "HLAobjectRoot", " Vessel", "  Tug", " HLAmanager", "  HLAfederate" }, tree);

            FomObjectClass tug;
            Assert.True(doc.TryGetObjectClass("Vessel.Tug", out tug));
            List<string> members = tug.EffectiveAttributes()
                .Select(m => m.Attribute.Name + (ReferenceEquals(m.DeclaredBy, tug) ? "" : " (" + m.DeclaredBy.Name + ")"))
                .ToList();
            Assert.Equal(
                new[] {
                    "HLAprivilegeToDeleteObject (HLAobjectRoot)", "CallSign (Vessel)", "Draught (Vessel)", "Position (Vessel)",
                    "Mooring (Vessel)", "Hatches (Vessel)", "BollardPull",
                },
                members);

            Assert.False(doc.DataTypes.IsEmpty);
            Assert.Single(doc.DataTypes.BasicDataRepresentations);
            Assert.Equal(new[] { DiagnosticSeverity.Info }, doc.Diagnostics.OrderByDescending(d => d.Severity).Select(d => d.Severity));
        }

        [Fact]
        public void TryResolveDataType_FollowsADatatypeToItsBasicTypes() {
            FomDocument doc = SampleDocument.Build();
            var lines = new List<string>();

            Describe(doc, "MooringState", 0, lines, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

            Assert.Equal(
                new[] {
                    "MooringState VariantRecord Document",
                    " MooringKind Enumerated Document",
                    "  HLAoctet Basic StandardMim 8 Big",
                    " Metres Simple Document",
                    "  HLAfloat64BE Basic StandardMim 64 Big",
                    " Tonnes Simple Document",
                    "  HLAfloat32BE Basic StandardMim 32 Big",
                    " (not applicable)",
                },
                lines);
            Assert.True(StandardDataTypes.IsNotApplicable("N/A"));
        }

        [Fact]
        public void TryResolveDataType_UsesTheHla13PrimitivesForHla13DocumentsOnly() {
            FomDocument hla13 = new FomDocumentBuilder(FomStandard.Hla13).Build();
            FomDocument ieee = new FomDocumentBuilder(FomStandard.Ieee1516_2010).Build();

            FomDataType primitive;
            Assert.True(hla13.TryResolveDataType("unsigned   long", out primitive));
            Assert.Equal(FomDataTypeOrigin.Hla13Primitive, primitive.Origin);
            Assert.Equal(32, ((BasicDataType)primitive).SizeInBits);
            Assert.False(ieee.TryResolveDataType("unsigned long", out primitive));
            Assert.Null(primitive);
        }

        [Fact]
        public void WithoutRoot_AndTypedKinds_AreTheSameInBothHlaGenerations() {
            FomDocument left = FomLoader.Load(TestFiles.Path("Loader", "harbour.fed")).Document;
            FomDocument right = FomLoader.Load(TestFiles.Path("Loader", "harbour-base.xml")).Document;

            var leftByKey = left.AllObjectClasses().ToDictionary(c => HlaWellKnownNames.WithoutRoot(c.QualifiedName), c => c);
            var rightByKey = right.AllObjectClasses().ToDictionary(c => HlaWellKnownNames.WithoutRoot(c.QualifiedName), c => c);

            FomAttribute leftDraught = leftByKey["Vessel"].Attributes.First(a => a.Name == "Draught");
            FomAttribute rightDraught = rightByKey["Vessel"].Attributes.First(a => a.Name == "Draught");
            Assert.Equal("best_effort", leftDraught.Transportation);
            Assert.Equal("HLAbestEffort", rightDraught.Transportation);
            Assert.Equal(leftDraught.TransportationKind, rightDraught.TransportationKind);
            Assert.Equal(leftDraught.OrderKind, rightDraught.OrderKind);
            Assert.Equal("", HlaWellKnownNames.WithoutRoot(HlaWellKnownNames.Hla13ObjectRoot));
        }

        [Fact]
        public void Parent_LeadsToTheRootAndDepthCountsTheSteps() {
            FomDocument doc = SampleDocument.Build();
            FomObjectClass tug = doc.AllObjectClasses().First(c => c.Name == "Tug");

            var path = new List<string>();
            for (FomObjectClass p = tug.Parent; p != null; p = p.Parent) {
                path.Insert(0, p.Name);
            }

            Assert.Equal(new[] { "HLAobjectRoot", "Vessel" }, path);
            Assert.Equal(2, tug.Depth);
            Assert.Equal(7, tug.EffectiveAttributes().Count);
            EffectiveAttribute inherited = tug.EffectiveAttributes()[1];
            Assert.Equal(1, inherited.DeclaredBy.Depth);
            Assert.Equal("HLAobjectRoot.Vessel", inherited.DeclaredBy.QualifiedName);
        }

        [Fact]
        public void DataTypes_SwitchOnKindAndReadTypedValues() {
            FomDocument doc = SampleDocument.Build();
            var types = new List<string>();

            foreach (FomDataType t in doc.DataTypes.AllDataTypes()) {
                switch (t.Kind) {
                    case FomDataTypeKind.Basic: {
                            var b = (BasicDataType)t;
                            types.Add(t.Name + " basic " + (b.SizeInBits.HasValue ? b.SizeInBits.Value / 8 : -1) + " " + b.Endianness);
                            break;
                        }

                    case FomDataTypeKind.Simple:
                        types.Add(t.Name + " simple " + ((SimpleDataType)t).Representation);
                        break;
                    case FomDataTypeKind.Enumerated:
                        types.Add(t.Name + " enum " + ((EnumeratedDataType)t).Representation);
                        break;
                    case FomDataTypeKind.Array: {
                            var a = (ArrayDataType)t;
                            types.Add(t.Name + " array " + a.DataType + " " + a.Cardinality.Kind + " " + a.Cardinality.Maximum + " " + a.EncodingKind);
                            break;
                        }

                    case FomDataTypeKind.FixedRecord:
                        foreach (RecordField f in ((FixedRecordDataType)t).Fields) {
                            types.Add(t.Name + " field " + f.Name + " " + f.DataType + " " + f.Cardinality.Kind);
                        }

                        break;
                    case FomDataTypeKind.VariantRecord: {
                            var v = (VariantRecordDataType)t;
                            foreach (VariantAlternative alt in v.Alternatives) {
                                types.Add(t.Name + " alternative " + string.Join("|", alt.EnumeratorNames) + " " + alt.IsOther + " " + alt.DataType);
                            }

                            break;
                        }
                }
            }

            Assert.Equal(
                new[] {
                    "Octet8Harbour basic 1 Big",
                    "Metres simple HLAfloat64BE",
                    "Tonnes simple HLAfloat32BE",
                    "BerthIndex simple HLAinteger32BE",
                    "MooringKind enum HLAoctet",
                    "HatchArray array HLAboolean Fixed 4 HlaFixedArray",
                    "CallSigns array HLAunicodeString Dynamic  HlaVariableArray",
                    "Position field X Metres Unspecified",
                    "Position field Y Metres Fixed",
                    "MooringState alternative Slack False Metres",
                    "MooringState alternative Taut False Tonnes",
                    "MooringState alternative HLAother True ",
                },
                types);

            FomDataType std;
            Assert.True(StandardDataTypes.Mim.TryGetDataType("HLAinteger32BE", out std));
            Assert.Equal(FomDataTypeKind.Basic, std.Kind);
            Assert.Equal(4, ((BasicDataType)std).SizeInBits.Value / 8);
            Assert.Equal(Endianness.Big, ((BasicDataType)std).Endianness);
            Assert.Equal(PrimitiveKind.SignedInteger, ((BasicDataType)std).PrimitiveKind);
        }

        [Fact]
        public void TryGetObjectClass_AcceptsAnyRootSpellingAndGivesTheRtiName() {
            FomDocument doc = SampleDocument.Build();
            FomObjectClass cls;
            FomInteractionClass ic;

            Assert.True(doc.TryGetObjectClass("ObjectRoot.Vessel.Tug", out cls));
            Assert.Equal("HLAobjectRoot.Vessel.Tug", cls.GetRtiName(doc.Standard));
            Assert.Equal("ObjectRoot.Vessel.Tug", cls.GetRtiName(FomStandard.Hla13));
            Assert.False(doc.TryGetObjectClass("BerthAssigned", out cls));
            Assert.True(doc.TryGetInteractionClass("InteractionRoot.BerthAssigned", out ic));
            Assert.Equal("HLAinteractionRoot.BerthAssigned", ic.GetRtiName(FomStandard.Ieee1516_2025));
            Assert.Throws<ArgumentException>(() => ic.GetRtiName(FomStandard.Unknown));
        }

        [Fact]
        public void CaseRule_ClassLookupsAreOrdinalAndDatatypeLookupsIgnoreCase() {
            FomDocument doc = SampleDocument.Build();
            FomObjectClass cls;
            EffectiveAttribute attribute;
            FomDataType dataType;

            Assert.False(doc.TryGetObjectClass("HLAobjectRoot.vessel", out cls));
            Assert.True(doc.TryGetObjectClass("HLAobjectRoot.Vessel", out cls));
            Assert.False(cls.TryGetAttribute("draught", out attribute));
            Assert.True(doc.TryResolveDataType("metres", out dataType));
            Assert.Equal("Metres", dataType.Name);
            Assert.True(doc.TryResolveDataType("hlafloat64be", out dataType));
            Assert.Equal(FomDataTypeOrigin.StandardMim, dataType.Origin);
        }

        [Fact]
        public void RecordsAndFixedArrays_ExpandToLeafFields() {
            FomDocument doc = SampleDocument.Build();
            FomObjectClass vessel;
            Assert.True(doc.TryGetObjectClass("HLAobjectRoot.Vessel", out vessel));
            var fields = new List<string>();

            foreach (EffectiveAttribute m in vessel.EffectiveAttributes().OrderBy(x => x.Attribute.Name, StringComparer.OrdinalIgnoreCase)) {
                Expand(doc, m.Attribute.Name, m.Attribute.DataType, fields);
            }

            // HLAprivilegeToDeleteObject is an HLAtoken, a fixed array of no elements: it has no leaf field.
            Assert.Equal(
                new[] {
                    "CallSign", "Draught",
                    "Hatches[0]", "Hatches[1]", "Hatches[2]", "Hatches[3]",
                    "Mooring (choose an alternative)", "Position.X", "Position.Y",
                },
                fields);
        }

        [Fact]
        public void IsManagementObjectModel_LeavesOutTheMomClasses() {
            FomDocument fom = SampleDocument.Build();
            var names = new List<string>();

            foreach (FomObjectClass cls in fom.AllObjectClasses()) {
                if (cls.IsManagementObjectModel) {
                    continue;
                }

                names.Add(cls.GetRtiName(fom.Standard) + ": " + string.Join(",", cls.EffectiveAttributes().Select(m => m.Attribute.Name)));
            }

            foreach (FomInteractionClass ic in fom.AllInteractionClasses()) {
                if (!ic.IsManagementObjectModel) {
                    names.Add(ic.GetRtiName(fom.Standard));
                }
            }

            Assert.Equal(
                new[] {
                    "HLAobjectRoot: HLAprivilegeToDeleteObject",
                    "HLAobjectRoot.Vessel: HLAprivilegeToDeleteObject,CallSign,Draught,Position,Mooring,Hatches",
                    "HLAobjectRoot.Vessel.Tug: HLAprivilegeToDeleteObject,CallSign,Draught,Position,Mooring,Hatches,BollardPull",
                    "HLAinteractionRoot",
                    "HLAinteractionRoot.BerthAssigned",
                    "HLAinteractionRoot.BerthAssigned.TugAssigned",
                },
                names);
        }

        [Fact]
        public void Lookups_WorkFromManyThreads() {
            FomDocument fom = SampleDocument.Build();
            var failures = 0;

            Parallel.For(0, 200, i => {
                FomObjectClass cls;
                EffectiveAttribute member;
                FomInteractionClass ic;
                EffectiveParameter parameter;
                bool found = fom.TryGetObjectClass("HLAobjectRoot.Vessel.Tug", out cls)
                    && cls.TryGetAttribute("CallSign", out member)
                    && member.Attribute.DataType == "HLAunicodeString"
                    && !cls.TryGetAttribute("Unknown", out member)
                    && fom.TryGetInteractionClass("BerthAssigned.TugAssigned", out ic)
                    && ic.TryGetParameter("BerthNumber", out parameter)
                    && ReferenceEquals(parameter.DeclaredBy, ic.Parent)
                    && parameter.Parameter.DataType == "BerthIndex"
                    && ic.EffectiveParameters().Count == 3;
                if (!found) {
                    System.Threading.Interlocked.Increment(ref failures);
                }
            });

            Assert.Equal(0, failures);
        }

        [Fact]
        public void DataTypes_PatternMatchOnTheirClass() {
            FomDocument fom = SampleDocument.Build();
            var described = new List<string>();

            foreach (FomDataType t in fom.DataTypes.AllDataTypes()) {
                switch (t) {
                    case EnumeratedDataType e:
                        described.Add("enum " + e.Name + " " + string.Join(";", e.Enumerators.Select(x => x.Name + "=" + string.Join("|", x.NumericValues))));
                        break;
                    case FixedRecordDataType rec:
                        described.Add("struct " + rec.Name + " " + rec.Encoding + " " + rec.Fields.Count);
                        break;
                    case ArrayDataType a:
                        described.Add("array " + a.Name + " " + a.EncodingKind);
                        break;
                    case VariantRecordDataType v:
                        described.Add("union " + v.Name + " " + v.Discriminant + " " + v.Alternatives.Count);
                        break;
                    case BasicDataType b:
                        described.Add("scalar " + b.Name + " " + b.SizeInBits + " " + b.Endianness);
                        break;
                    case SimpleDataType s:
                        described.Add("alias " + s.Name + " " + s.Representation + " " + s.Units);
                        break;
                }
            }

            Assert.Contains("enum MooringKind Slack=0;Taut=1;Parted=2|3", described);
            Assert.Contains("struct Position HLAfixedRecord 2", described);
            Assert.Contains("union MooringState Kind 3", described);
            Assert.Contains("scalar Octet8Harbour 8 Big", described);
            Assert.Contains("alias Metres HLAfloat64BE m", described);
            Assert.Equal(9, described.Count);
            Assert.Equal(53, StandardDataTypes.Mim.AllDataTypes().Count);
            Assert.All(StandardDataTypes.Mim.AllDataTypes(), std => Assert.Equal(FomDataTypeOrigin.StandardMim, std.Origin));
        }

        /// <summary>One line per datatype reached, indented by depth; a visited set stops recursion.</summary>
        private static void Describe(FomDocument doc, string name, int depth, List<string> lines, HashSet<string> seen) {
            string indent = new string(' ', depth);
            FomDataType t;
            if (name == null || !doc.TryResolveDataType(name, out t)) {
                lines.Add(indent + (name == null || StandardDataTypes.IsNotApplicable(name) ? "(not applicable)" : "(undefined " + name + ")"));
                return;
            }

            if (!seen.Add(t.Name)) {
                return;
            }

            var header = indent + t.Name + " " + t.Kind + " " + t.Origin;
            switch (t) {
                case BasicDataType x:
                    lines.Add(header + " " + x.SizeInBits + " " + x.Endianness);
                    break;
                case SimpleDataType x:
                    lines.Add(header);
                    Describe(doc, x.Representation, depth + 1, lines, seen);
                    break;
                case EnumeratedDataType x:
                    lines.Add(header);
                    Describe(doc, x.Representation, depth + 1, lines, seen);
                    break;
                case ArrayDataType x:
                    lines.Add(header + " " + x.Cardinality + " " + x.EncodingKind);
                    Describe(doc, x.DataType, depth + 1, lines, seen);
                    break;
                case FixedRecordDataType x:
                    lines.Add(header);
                    foreach (RecordField f in x.Fields) {
                        Describe(doc, f.DataType, depth + 1, lines, seen);
                    }

                    break;
                case VariantRecordDataType x:
                    lines.Add(header);
                    Describe(doc, x.DataType, depth + 1, lines, seen);
                    foreach (VariantAlternative a in x.Alternatives) {
                        Describe(doc, a.DataType, depth + 1, lines, seen);
                    }

                    break;
            }
        }

        /// <summary>The paths of a member's leaf fields; a variant needs a chosen alternative.</summary>
        private static void Expand(FomDocument doc, string path, string typeName, List<string> fields) {
            FomDataType t;
            if (typeName == null || !doc.TryResolveDataType(typeName, out t)) {
                fields.Add(path + " (undefined)");
                return;
            }

            var rec = t as FixedRecordDataType;
            if (rec != null) {
                foreach (RecordField f in rec.Fields) {
                    Expand(doc, path + "." + f.Name, f.DataType, fields);
                }

                return;
            }

            var arr = t as ArrayDataType;
            if (arr != null && arr.Cardinality.Kind == FomCardinalityKind.Fixed) {
                for (int i = 0; i < arr.Cardinality.Maximum.Value; i++) {
                    Expand(doc, path + "[" + i + "]", arr.DataType, fields);
                }

                return;
            }

            if (t.Kind == FomDataTypeKind.VariantRecord) {
                fields.Add(path + " (choose an alternative)");
                return;
            }

            fields.Add(path);
        }
    }
}
