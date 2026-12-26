using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire;
using Xunit;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// Decoding, layout queries, field paths and building values with Lxn.Hla.Fom.Wire, in C# 7.3 against
    /// the public surface only.
    /// </summary>
    public sealed class WireTests {
        private static readonly Dictionary<string, string> SpatialChoices = new Dictionary<string, string> { { "Spatial", "DRM_FPW" } };

        [Fact]
        public void Rpr1_DecodeADatumSetAndBuildAnObjectIdList() {
            WireModel wire = WireModel.Create(Rpr1Document());
            WireType datums;
            WireType ids;
            Assert.True(wire.TryGetType("VariableDatumSetStruct", out datums));
            Assert.True(wire.TryGetType("RTIObjectIdArrayStruct", out ids));

            // One datum of 24 bits, padded to 64.
            byte[] bytes = EntityDocument.FromHex("00000001" + "00002710" + "00000018" + "0102030000000000");
            WireDecodeResult r = WireDecoder.Decode(datums, bytes, 0, bytes.Length, "VariableDatumSet");
            WireValue value;
            Assert.Empty(r.Findings);
            Assert.True(r.Value.TryFind("VariableDatumSet.VariableDatums[0].DatumValue", out value));
            Assert.Equal(new byte[] { 1, 2, 3 }, value.GetBytes());

            var builder = new WireValueBuilder(ids, "Targets");
            WireFinding error;
            Assert.True(builder.TrySetText("Targets.ID[0]", "A", out error));
            Assert.True(builder.TrySetText("Targets.ID[1]", "BC", out error));
            var built = new List<WireFinding>();
            Assert.Equal(EntityDocument.FromHex("0006" + "4100" + "424300" + "00"), builder.ToBytes(built));
            Assert.Empty(built);
            Assert.Equal(WireArrayLayout.NullTerminatedList, ((WireArrayType)((WireRecordType)ids).Fields[1].Type).Layout);
        }

        [Fact]
        public void Decode_TheSampleHasNoFindingsAndItsValues() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            byte[] bytes = EntityDocument.SpatialSample();

            List<string> report = DecodeAttribute(fom, wire, "BaseEntity", "Spatial", bytes);

            Assert.Empty(report);
            Assert.False(wire.HasErrors);
            WireType type = SpatialType(fom, wire);
            WireDecodeResult r = WireDecoder.Decode(type, bytes, 0, bytes.Length, "Spatial");
            Assert.Equal(60, r.ConsumedLength);
            WireValue x;
            double d;
            Assert.True(r.Value.TryFind("Spatial.WorldLocation.X", out x));
            Assert.True(x.TryGetDouble(out d));
            Assert.Equal(EntityDocument.X, d);
            Assert.Equal(8, x.Offset);
            Assert.Equal("DRM_FPW", r.Value.Alternative.EnumeratorNames[0]);
            WireValue frozen;
            Assert.True(r.Value.TryFind("Spatial.IsFrozen", out frozen));
            Assert.Equal("False 0", frozen.Enumerator.Name + " " + frozen.GetDisplayText());
        }

        [Fact]
        public void Decode_NonZeroPaddingIsAWarningAndDecodingGoesOn() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            byte[] bytes = EntityDocument.SpatialSample();
            bytes[34] = 0x7F;

            List<string> report = DecodeAttribute(fom, wire, "BaseEntity", "Spatial", bytes);

            Assert.Equal(new[] { "HLAobjectRoot.BaseEntity WIRE2003 Warning 33+3 Spatial.Orientation 000000/007f00" }, report);
            WireDecodeResult r = WireDecoder.Decode(SpatialType(fom, wire), bytes, 0, bytes.Length, "Spatial");
            WireValue zVelocity;
            double d;
            Assert.False(r.HasErrors);
            Assert.Equal(60, r.ConsumedLength);
            Assert.True(r.Value.TryFind("Spatial.VelocityVector.ZVelocity", out zVelocity));
            Assert.True(zVelocity.TryGetDouble(out d));
            Assert.Equal(0.25, d);
        }

        [Fact]
        public void Decode_ReportsEachMalformedValueWithOffsetLengthAndPath() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            byte[] sample = EntityDocument.SpatialSample();
            byte[] unknownAlgorithm = (byte[])sample.Clone();
            unknownAlgorithm[0] = 0x0C;

            List<string> shortValue = DecodeAttribute(fom, wire, "BaseEntity", "Spatial", sample.Take(59).ToArray());
            List<string> longValue = DecodeAttribute(fom, wire, "BaseEntity", "Spatial", sample.Concat(new byte[4]).ToArray());
            List<string> noAlternative = DecodeAttribute(fom, wire, "BaseEntity", "Spatial", unknownAlgorithm);

            Assert.Equal(new[] { "HLAobjectRoot.BaseEntity WIRE2001 Error 56+4 Spatial.VelocityVector.ZVelocity 4 octets/3 octets" }, shortValue);
            Assert.Equal(new[] { "HLAobjectRoot.BaseEntity WIRE2002 Warning 60+4 Spatial 60 octets/64 octets" }, longValue);
            Assert.Equal(
                new[] { "WIRE3001 Warning 0+1 Spatial.DeadReckoningAlgorithm", "WIRE3002 Error 0+1 Spatial.DeadReckoningAlgorithm" },
                noAlternative.Select(line => string.Join(" ", line.Split(' ').Skip(1).Take(4))));
            Assert.All(noAlternative, line => Assert.EndsWith("/12", line, StringComparison.Ordinal));
        }

        [Fact]
        public void Decode_AStoppedDecodeLeavesOneOpaqueValueToTheEnd() {
            FomDocument fom = EntityDocument.Build();
            WireType type = SpatialType(fom, WireModel.Create(fom));
            byte[] bytes = EntityDocument.SpatialSample().Take(59).ToArray();

            WireDecodeResult r = WireDecoder.Decode(type, bytes, 0, bytes.Length, "Spatial");

            WireValue last = r.Value;
            while (last.Children.Count > 0) {
                last = last.Children[last.Children.Count - 1];
            }

            Assert.True(r.HasErrors);
            Assert.True(last.IsOpaque);
            Assert.Equal(56, last.Offset);
            Assert.Equal(3, last.Length);
            Assert.Equal(59, r.ConsumedLength);
        }

        [Fact]
        public void Decode_AMemberOfAnotherLoadIsForeign() {
            FomDocument first = EntityDocument.Build();
            FomDocument second = EntityDocument.Build();
            WireModel wire = WireModel.Create(first);
            FomObjectClass cls;
            EffectiveAttribute member;
            Assert.True(second.TryGetObjectClass("BaseEntity", out cls));
            Assert.True(cls.TryGetAttribute("Spatial", out member));

            WireType type;
            Assert.False(wire.TryGetMemberType(member.Attribute, out type));
            Assert.Null(type);
            Assert.Throws<ArgumentNullException>(() => wire.TryGetMemberType((FomAttribute)null, out type));
        }

        [Fact]
        public void TryResolvePath_FindsTheTypeAndOffsetOfEachField() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            WireChoices spatialChoices = WireChoices.FromAlternatives(SpatialChoices);

            Assert.Equal("HLAfloat64BE 8 8", Locate(SpatialType(fom, wire), "Spatial", "Spatial.WorldLocation.X", spatialChoices));
            Assert.Equal("DeadReckoningAlgorithmEnum8 0 1", Locate(SpatialType(fom, wire), "Spatial", "Spatial.DeadReckoningAlgorithm", null));
            Assert.Equal("MarkingArray11 1 11", Locate(MemberType(fom, wire, "Marking", "BaseEntity.PhysicalEntity"), "Marking", "Marking.MarkingData", null));
            Assert.Equal("RPRunsignedInteger16BE 2 2", Locate(MemberType(fom, wire, "EntityType"), "EntityType", "EntityType.CountryCode", null));
        }

        [Fact]
        public void WireTypes_AreToldApartByTheirClass() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);

            Assert.Equal(PrimitiveKind.FloatingPoint, ScalarKind(wire, "HLAfloat64BE"));
            Assert.Equal(PrimitiveKind.UnsignedInteger, ScalarKind(wire, "RPRunsignedInteger16BE"));
            Assert.Equal(PrimitiveKind.Character, ScalarKind(wire, "HLAASCIIchar"));

            WireType type;
            Assert.True(wire.TryGetType("HLAboolean", out type));
            var boolean = type as WireEnumType;
            Assert.NotNull(boolean);
            Assert.Equal(PrimitiveKind.SignedInteger, boolean.Representation.PrimitiveKind);

            Assert.True(MemberType(fom, wire, "Callsign", "Vessel") is WireStringType);

            Assert.True(wire.TryGetType("MarkingArray11", out type));
            Assert.False(type is WireStringType);
            Assert.True(type is WireArrayType array && array.ElementType.Name == "Octet" && array.FixedCount == 11);
        }

        [Fact]
        public void TryResolvePath_AMissingChoiceOrFieldIsAFinding() {
            FomDocument fom = EntityDocument.Build();
            WireType spatial = SpatialType(fom, WireModel.Create(fom));
            WireFieldLocation loc;
            WireFinding error;

            Assert.False(spatial.TryResolvePath("Spatial", "Spatial.WorldLocation.X", null, out loc, out error));
            Assert.Null(loc);
            Assert.Equal(WireFindingKind.VariantChoiceRequired, error.Kind);
            Assert.Equal("Spatial", error.FieldPath);
            Assert.Equal(EntityDocument.SelectableAlgorithms, error.Choices);

            Assert.False(spatial.TryResolvePath("Spatial", "Spatial.Altitude", WireChoices.FromAlternatives(SpatialChoices), out loc, out error));
            Assert.Equal(WireFindingKind.UnknownField, error.Kind);
            Assert.Contains("Altitude", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Sizes_OfAVariantNeedAChoice() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            WireType spatial = SpatialType(fom, wire);
            WireType type;
            WireFinding error;
            int size;

            Assert.Null(spatial.FixedSize);
            Assert.False(spatial.TryGetEncodedSize("Spatial", null, out size, out error));
            Assert.Equal(WireFindingKind.VariantChoiceRequired, error.Kind);
            Assert.True(spatial.TryGetEncodedSize("Spatial", WireChoices.FromAlternatives(SpatialChoices), out size, out error));
            Assert.Equal(60, size);
            Assert.Equal(6, MemberType(fom, wire, "EntityIdentifier").FixedSize);
            Assert.True(wire.TryGetType("SpatialFPStruct", out type));
            Assert.Equal(52, type.FixedSize);
            Assert.True(wire.TryGetType("WorldLocationStruct", out type));
            Assert.Equal("{f64be*3}", type.Signature);
            Assert.False(wire.TryGetType("NoSuchType", out type));
        }

        [Fact]
        public void Builder_FieldsSetByPathGiveTheSampleByteForByte() {
            FomDocument fom = EntityDocument.Build();
            WireType memberType = SpatialType(fom, WireModel.Create(fom));
            var builder = new WireValueBuilder(memberType, "Spatial", WireChoices.FromAlternatives(SpatialChoices));   // writes the discriminant
            WireFinding error;
            Assert.True(builder.TrySet("Spatial.WorldLocation.X", EntityDocument.X, out error));
            Assert.True(builder.TrySet("Spatial.WorldLocation.Y", EntityDocument.Y, out error));
            Assert.True(builder.TrySet("Spatial.WorldLocation.Z", EntityDocument.Z, out error));
            Assert.True(builder.TrySet("Spatial.IsFrozen", false, out error));
            Assert.True(builder.TrySet("Spatial.Orientation.Psi", 0.5, out error));
            Assert.True(builder.TrySet("Spatial.Orientation.Theta", -1.25, out error));
            Assert.True(builder.TrySet("Spatial.Orientation.Phi", 3.0, out error));
            Assert.True(builder.TrySet("Spatial.VelocityVector.XVelocity", 10.0, out error));
            Assert.True(builder.TrySet("Spatial.VelocityVector.YVelocity", -2.5, out error));
            Assert.True(builder.TrySet("Spatial.VelocityVector.ZVelocity", 0.25, out error));

            var built = new List<WireFinding>();
            byte[] value = builder.ToBytes(built);

            Assert.Equal(EntityDocument.SpatialSample(), value);
            Assert.Empty(built);
            Assert.Empty(WireDecoder.Decode(memberType, value, 0, value.Length, "Spatial").Findings);
        }

        [Fact]
        public void Builder_UnsetFieldsAreZerosWithOneInfoEach() {
            FomDocument fom = EntityDocument.Build();
            var builder = new WireValueBuilder(SpatialType(fom, WireModel.Create(fom)), "Spatial", WireChoices.FromAlternatives(SpatialChoices));
            WireFinding error;
            Assert.True(builder.TrySet("Spatial.WorldLocation.X", EntityDocument.X, out error));
            Assert.True(builder.TrySet("Spatial.WorldLocation.Y", EntityDocument.Y, out error));
            Assert.True(builder.TrySet("Spatial.WorldLocation.Z", EntityDocument.Z, out error));

            var built = new List<WireFinding>();
            byte[] value = builder.ToBytes(built);

            Assert.Equal(60, value.Length);
            Assert.Equal(EntityDocument.SpatialSample().Take(32), value.Take(32));
            Assert.All(value.Skip(32), octet => Assert.Equal(0, octet));
            Assert.Equal(7, built.Count);
            Assert.All(built, f => Assert.Equal(WireFindingKind.ValueNotSet, f.Kind));
            Assert.All(built, f => Assert.Equal(DiagnosticSeverity.Info, f.Severity));
        }

        [Fact]
        public void Builder_WritesIntegersOctetsAndText() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            WireFinding error;

            var identifier = new WireValueBuilder(MemberType(fom, wire, "EntityIdentifier"), "EntityIdentifier");
            Assert.True(identifier.TrySet("EntityIdentifier.FederateIdentifier.SiteID", 1, out error));
            Assert.True(identifier.TrySet("EntityIdentifier.FederateIdentifier.ApplicationID", 1, out error));
            Assert.True(identifier.TrySet("EntityIdentifier.EntityNumber", 101, out error));

            var entityType = new WireValueBuilder(MemberType(fom, wire, "EntityType"), "EntityType");
            Assert.True(entityType.TrySet("EntityType.EntityKind", 1, out error));
            Assert.True(entityType.TrySet("EntityType.Domain", 1, out error));
            Assert.True(entityType.TrySet("EntityType.CountryCode", 225, out error));
            Assert.True(entityType.TrySet("EntityType.Category", 1, out error));
            Assert.True(entityType.TrySet("EntityType.Subcategory", 1, out error));

            var marking = new WireValueBuilder(MemberType(fom, wire, "Marking", "BaseEntity.PhysicalEntity"), "Marking");
            Assert.True(marking.TrySetEnumerator("Marking.MarkingEncodingType", "ASCII", out error));
            Assert.True(marking.TrySetBytes("Marking.MarkingData", EntityDocument.FromHex("484152424f55522d303031"), out error));

            var callsign = new WireValueBuilder(MemberType(fom, wire, "Callsign", "Vessel"), "Callsign");
            Assert.True(callsign.TrySetText("Callsign", "SEA", out error));

            Assert.Equal(EntityDocument.FromHex("000100010065"), identifier.ToBytes(null));
            Assert.Equal(EntityDocument.FromHex("010100e101010000"), entityType.ToBytes(null));
            Assert.Equal(EntityDocument.FromHex("01484152424f55522d303031"), marking.ToBytes(null));
            Assert.Equal(EntityDocument.FromHex("00000003" + "534541"), callsign.ToBytes(null));
        }

        [Fact]
        public void Builder_AValueThatDoesNotFitIsAFinding() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            WireFinding error;

            Assert.False(new WireValueBuilder(MemberType(fom, wire, "EntityType"), "EntityType").TrySet("EntityType.EntityKind", 300, out error));
            Assert.Equal(WireFindingKind.ValueOutOfRange, error.Kind);
            Assert.False(new WireValueBuilder(MemberType(fom, wire, "Holds", "Vessel"), "Holds").TrySetBytes("Holds[0].Tonnes", new byte[4], out error));
            Assert.Equal(WireFindingKind.WrongByteCount, error.Kind);
        }

        [Fact]
        public void Builder_ACountGivesTheCountedArray() {
            FomDocument fom = EntityDocument.Build();
            WireType memberType = MemberType(fom, WireModel.Create(fom), "Holds", "Vessel");
            var builder = new WireValueBuilder(memberType, "Holds");
            WireFinding error;
            Assert.True(builder.TrySet("Holds[0].Bay", 1, out error));
            Assert.True(builder.TrySet("Holds[0].Tonnes", 100.0, out error));
            Assert.True(builder.TrySet("Holds[1].Bay", 2, out error));
            Assert.True(builder.TrySet("Holds[1].Tonnes", 125.0, out error));
            Assert.True(builder.TrySetCount("Holds", 3, out error));

            var built = new List<WireFinding>();
            byte[] value = builder.ToBytes(built);

            string expected = "00000003" + "00000000"                    // the count 3, then padding to the element boundary 8
                + "0100000000000000" + "4059000000000000"                // Holds[0]: Bay 1, padding, Tonnes 100.0
                + "0200000000000000" + "405f400000000000"                // Holds[1]: Bay 2, padding, Tonnes 125.0
                + "0000000000000000" + "0000000000000000";               // Holds[2]: counted but unset, so zeros
            Assert.Equal(EntityDocument.FromHex(expected), value);
            Assert.Equal(new[] { "Holds[2].Bay", "Holds[2].Tonnes" }, built.Select(f => f.FieldPath));
            Assert.All(built, f => Assert.Equal(WireFindingKind.ValueNotSet, f.Kind));
            Assert.Empty(WireDecoder.Decode(memberType, value, 0, value.Length, "Holds").Findings);
        }

        [Fact]
        public void TryResolvePath_GivesOffsetSizeAndByteOrder() {
            FomDocument doc = EntityDocument.Build();
            WireModel wire = WireModel.Create(doc);   // built once; read-only
            FomObjectClass cls;
            EffectiveAttribute attr;
            WireType type;
            Assert.True(doc.TryGetObjectClass("BaseEntity", out cls));
            Assert.True(cls.TryGetAttribute("Spatial", out attr));
            Assert.True(wire.TryGetMemberType(attr.Attribute, out type));

            WireChoices variantChoices = WireChoices.FromAlternatives(SpatialChoices);
            WireFieldLocation loc;
            WireFinding error;
            Assert.True(type.TryResolvePath("Spatial", "Spatial.WorldLocation.X", variantChoices, out loc, out error));
            var scalar = (WireScalarType)loc.Type;

            Assert.Equal("Spatial.WorldLocation.X 8 8 Big", loc.Path + " " + loc.Offset + " " + loc.Type.FixedSize + " " + scalar.Endianness);
            Assert.Null(error);
        }

        [Fact]
        public void TryResolvePath_RelativePathsKeyTheRootChoiceByTheEmptyPath() {
            FomDocument doc = EntityDocument.Build();
            WireType type = SpatialType(doc, WireModel.Create(doc));
            WireFieldLocation loc;
            WireFinding error;

            Assert.True(type.TryResolvePath(null, "VelocityVector.ZVelocity", WireChoices.Empty.WithAlternative("", "DRM_FPB"), out loc, out error));
            Assert.Equal(56, loc.Offset);
            Assert.False(type.TryResolvePath(null, "VelocityVector.ZVelocity", WireChoices.Empty, out loc, out error));
            Assert.Equal(WireFindingKind.VariantChoiceRequired, error.Kind);
            Assert.Null(error.Offset);
            Assert.Equal(EntityDocument.SelectableAlgorithms, error.Choices);
            Assert.Throws<ArgumentNullException>(() => type.TryResolvePath(null, null, WireChoices.Empty, out loc, out error));
        }

        [Fact]
        public void Signature_ComparesResolvedMembersOfTwoDocuments() {
            FomDocument oldFom = EntityDocument.Build();
            FomDocument newFom = EntityDocument.Build();
            FomLoadResult harbour = FomLoader.Load(new[] { TestFiles.Path("Loader", "harbour-base.xml"), TestFiles.Path("Loader", "harbour-tugs.xml") });
            WireModel oldWire = WireModel.Create(oldFom);
            WireModel newWire = WireModel.Create(newFom);
            WireModel harbourWire = WireModel.Create(harbour.Document);

            Assert.True(SameShape(oldWire, Attribute(oldFom, "BaseEntity", "Spatial"), newWire, Attribute(newFom, "BaseEntity", "Spatial")));
            Assert.False(SameShape(oldWire, Attribute(oldFom, "BaseEntity", "Spatial"), newWire, Attribute(newFom, "BaseEntity.PhysicalEntity", "Marking")));
            Assert.False(SameShape(oldWire, Attribute(newFom, "BaseEntity", "Spatial"), newWire, Attribute(newFom, "BaseEntity", "Spatial")));
            FomAttribute pull = Attribute(harbour.Document, "Vessel.Tug", "BollardPull");
            Assert.False(SameShape(harbourWire, pull, harbourWire, pull));
        }

        [Fact]
        public void Create_ReportsEveryFindingInAFixedOrder() {
            FomLoadResult result = FomLoader.Load(new[] { TestFiles.Path("Loader", "harbour-base.xml"), TestFiles.Path("Loader", "harbour-tugs.xml") });
            Assert.False(result.HasErrors);
            FomDocument fom = result.Document;

            WireModel wire = WireModel.Create(fom);   // unresolved types become findings, not exceptions
            var found = new List<string>();
            foreach (WireFinding f in wire.Findings) {
                found.Add(f.Severity + " " + f.Code + " " + f.TypeName + " " + f.FieldPath);
            }

            Assert.Equal(found, WireModel.Create(fom).Findings.Select(f => f.Severity + " " + f.Code + " " + f.TypeName + " " + f.FieldPath));
            Assert.Equal(new[] { "Error WIRE1001 BollardPullTonnes " }, found);
            Assert.True(wire.HasErrors);
            Assert.Throws<ArgumentNullException>(() => WireModel.Create(null));
        }

        [Fact]
        public void Decode_AnUnresolvedMemberDecodesAsOpaque() {
            FomLoadResult result = FomLoader.Load(new[] { TestFiles.Path("Loader", "harbour-base.xml"), TestFiles.Path("Loader", "harbour-tugs.xml") });
            WireModel wire = WireModel.Create(result.Document);
            FomObjectClass tug;
            EffectiveAttribute pull;
            WireType type;
            Assert.True(result.Document.TryGetObjectClass("Vessel.Tug", out tug));
            Assert.True(tug.TryGetAttribute("BollardPull", out pull));
            Assert.True(wire.TryGetMemberType(pull.Attribute, out type));

            WireDecodeResult r = WireDecoder.Decode(type, new byte[] { 1, 2, 3, 4 }, 0, 4, "BollardPull");

            Assert.Equal(WireTypeKind.Unresolved, type.Kind);
            Assert.True(r.Value.IsOpaque);
            Assert.Equal("01020304", r.Value.GetDisplayText());
            Assert.Equal(new[] { "WIRE2009" }, r.Findings.Select(f => f.Code));
        }

        [Fact]
        public void Validate_AndDecode_WorkFromManyThreads() {
            FomDocument fom = EntityDocument.Build();
            WireModel wire = WireModel.Create(fom);
            byte[] clean = EntityDocument.SpatialSample();
            byte[] cut = clean.Take(59).ToArray();
            var typeCache = new ConcurrentDictionary<string, WireType>(StringComparer.Ordinal);
            var failures = 0;

            Parallel.For(0, 400, i => {
                byte[] bytes = i % 2 == 0 ? clean : cut;
                var findings = new List<WireFinding>();
                WireType type = typeCache.GetOrAdd("BaseEntity/Spatial", key => ResolveOnce(fom, wire, "BaseEntity", "Spatial"));
                bool valid = WireDecoder.Validate(type, bytes, 0, bytes.Length, "Spatial", findings);
                WireDecodeResult detail = valid ? null : WireDecoder.Decode(type, bytes, 0, bytes.Length, "Spatial");

                FomInteractionClass ic;
                EffectiveParameter parameter;
                WireType draughtType;
                bool ok = valid == (i % 2 == 0)
                    && (valid ? findings.Count == 0 : findings.Single().Kind == WireFindingKind.TooShort && detail.Findings.Single().Offset == 56)
                    && fom.TryGetInteractionClass("BerthRequest", out ic)
                    && ic.TryGetParameter("Draught", out parameter)
                    && wire.TryGetMemberType(parameter.Parameter, out draughtType)
                    && draughtType.Signature == "f32be";
                if (!ok) {
                    Interlocked.Increment(ref failures);
                }
            });

            Assert.Equal(0, failures);
        }

        [Fact]
        public void Validate_RejectsProgrammerErrors() {
            FomDocument fom = EntityDocument.Build();
            WireType type = SpatialType(fom, WireModel.Create(fom));
            byte[] bytes = EntityDocument.SpatialSample();
            var findings = new List<WireFinding>();

            Assert.Throws<ArgumentNullException>(() => WireDecoder.Validate(type, bytes, 0, bytes.Length, "Spatial", null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WireDecoder.Validate(type, bytes, 10, bytes.Length, "Spatial", findings));
            Assert.Throws<ArgumentNullException>(() => WireDecoder.Decode(null, bytes));
            Assert.Empty(findings);
        }

        /// <summary>Decodes one attribute value and gives a line per finding.</summary>
        private static List<string> DecodeAttribute(FomDocument fom, WireModel wire, string className, string attributeName, byte[] bytes) {
            var report = new List<string>();
            FomObjectClass cls;
            EffectiveAttribute member;
            WireType type;
            if (!fom.TryGetObjectClass(className, out cls) || !cls.TryGetAttribute(attributeName, out member)) {
                report.Add("unknown member");
                return report;
            }

            if (!wire.TryGetMemberType(member.Attribute, out type)) {
                report.Add("foreign member");
                return report;
            }

            WireDecodeResult r = WireDecoder.Decode(type, bytes, 0, bytes.Length, member.Attribute.Name);   // paths start with the attribute name
            foreach (WireFinding f in r.Findings) {
                report.Add(cls.QualifiedName + " " + f.Code + " " + f.Severity + " " + f.Offset + "+" + f.Length + " " + f.FieldPath + " " + f.Expected + "/" + f.Actual);
            }

            return report;
        }

        /// <summary>Whether two members are laid out alike: both resolved, with equal signatures.</summary>
        private static bool SameShape(WireModel oldWire, FomAttribute oldMember, WireModel newWire, FomAttribute newMember) {
            WireType before, after;
            return oldWire.TryGetMemberType(oldMember, out before)
                && newWire.TryGetMemberType(newMember, out after)
                && before.IsResolved && after.IsResolved
                && before.Signature == after.Signature;
        }

        private static FomAttribute Attribute(FomDocument fom, string className, string attributeName) {
            FomObjectClass cls;
            EffectiveAttribute member;
            Assert.True(fom.TryGetObjectClass(className, out cls));
            Assert.True(cls.TryGetAttribute(attributeName, out member));
            return member.Attribute;
        }

        /// <summary>A hand-built HLA 1.3 document with the RPR FOM 1.0 variable datums and object ID list.</summary>
        private static FomDocument Rpr1Document() {
            var builder = new FomDocumentBuilder(FomStandard.Hla13);
            builder.AddDataType(new FixedRecordDataType("RTIObjectIdStruct", null, null, fields: new[] { Component("ID", "string", "1") }));
            builder.AddDataType(new FixedRecordDataType("RTIObjectIdArrayStruct", null, null, fields: new[] {
                Component("Length", "unsigned short", "1"),
                Component("ID", "RTIObjectIdStruct", "1+ (Length)"),
            }));
            builder.AddDataType(new EnumeratedDataType("DatumIdentifierEnum32", null, enumerators: new[] { new EnumeratorValue("Entity_Identification", "10000") }));
            builder.AddDataType(new FixedRecordDataType("VariableDatumStruct", null, null, fields: new[] {
                Component("DatumID", "DatumIdentifierEnum32", "1"),
                Component("DatumLength", "unsigned long", "1"),
                Component("DatumValue", "any", "1"),
                Component("Padding", "octet", "0+"),
            }));
            builder.AddDataType(new FixedRecordDataType("VariableDatumSetStruct", null, null, fields: new[] {
                Component("NumberOfVariableDatums", "unsigned long", "1"),
                Component("VariableDatums", "VariableDatumStruct", "1+ (NumberOfVariableDatums)"),
            }));
            return builder.Build();
        }

        private static RecordField Component(string name, string dataType, string cardinality) =>
            new RecordField(name, dataType, cardinality, null, null, null, null);

        private static WireType ResolveOnce(FomDocument fom, WireModel wire, string className, string attributeName) {
            FomObjectClass cls;
            EffectiveAttribute member;
            WireType type;
            return fom.TryGetObjectClass(className, out cls) && cls.TryGetAttribute(attributeName, out member) && wire.TryGetMemberType(member.Attribute, out type)
                ? type
                : null;
        }

        private static WireType MemberType(FomDocument fom, WireModel wire, string attributeName, string className = "BaseEntity") {
            WireType type = ResolveOnce(fom, wire, className, attributeName);
            Assert.NotNull(type);
            return type;
        }

        private static PrimitiveKind? ScalarKind(WireModel wire, string dataTypeName) {
            WireType type;
            Assert.True(wire.TryGetType(dataTypeName, out type));
            var scalar = type as WireScalarType;
            Assert.NotNull(scalar);
            return scalar.PrimitiveKind;
        }

        private static WireType SpatialType(FomDocument fom, WireModel wire) => MemberType(fom, wire, "Spatial");

        /// <summary>The type name, offset and fixed size of the field at a path.</summary>
        private static string Locate(WireType type, string rootName, string path, WireChoices choices) {
            WireFieldLocation loc;
            WireFinding error;
            Assert.True(type.TryResolvePath(rootName, path, choices, out loc, out error));
            return loc.Type.Name + " " + loc.Offset + " " + loc.Type.FixedSize;
        }
    }
}
