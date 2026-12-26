using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// A hand-built IEEE 1516-2010 document with the entity and spatial datatypes of RPR FOM 2.0, for the
    /// Wire tests. Object class <c>BaseEntity</c>
    /// declares <c>EntityIdentifier</c>, <c>EntityType</c> and <c>Spatial</c>, and its subclass
    /// <c>PhysicalEntity</c> declares <c>Marking</c>; the invented object class <c>Vessel</c> declares
    /// <c>Holds</c> and <c>Callsign</c>, and the invented interaction class <c>BerthRequest</c> declares
    /// <c>Draught</c>. Where the FOM names a simple type of its own, such as one for metres, a field here has
    /// the basic type that represents it, which encodes the same. The spatial variant has no <c>HLAother</c>
    /// alternative, so an unknown dead-reckoning algorithm selects nothing. <c>IsFrozen</c> is the
    /// 1-octet <c>RPRboolean</c> over <c>HLAoctet</c>, so three padding octets precede the orientation.
    /// <c>Holds</c> is a counted array of 16-octet records with boundary 8, so four padding octets
    /// follow its count.
    /// </summary>
    internal static class EntityDocument {
        /// <summary>The world location of <see cref="SpatialSample"/>, in metres.</summary>
        public const double X = -2500000.0;

        public const double Y = 1234.5;

        public const double Z = 5500000.0;

        /// <summary>
        /// The enumerators of the dead-reckoning algorithm that select an alternative, in declaration order:
        /// Other selects none, as the spatial variant has no HLAother.
        /// </summary>
        public static readonly string[] SelectableAlgorithms = {
            "Static", "DRM_FPW", "DRM_RPW", "DRM_RVW", "DRM_FVW", "DRM_FPB", "DRM_RPB", "DRM_RVB", "DRM_FVB",
        };

        /// <summary>A new sealed document each call.</summary>
        public static FomDocument Build() {
            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010) { SourcePath = "entity.xml" };
            AddDataTypes(builder);

            var objectRoot = new FomObjectClass(HlaWellKnownNames.ObjectRoot);
            var baseEntity = new FomObjectClass(
                "BaseEntity",
                attributes: new[] {
                    new FomAttribute("EntityIdentifier", dataType: "EntityIdentifierStruct"),
                    new FomAttribute("EntityType", dataType: "EntityTypeStruct"),
                    new FomAttribute("Spatial", dataType: "SpatialVariantStruct"),
                });
            var physicalEntity = new FomObjectClass("PhysicalEntity", attributes: new[] { new FomAttribute("Marking", dataType: "MarkingStruct") });
            var vessel = new FomObjectClass("Vessel", attributes: new[] { new FomAttribute("Holds", dataType: "HoldArray"), new FomAttribute("Callsign", dataType: "HLAASCIIstring") });
            builder.AddObjectClass(objectRoot);
            builder.AddObjectClass(baseEntity, objectRoot);
            builder.AddObjectClass(physicalEntity, baseEntity);
            builder.AddObjectClass(vessel, objectRoot);

            var interactionRoot = new FomInteractionClass(HlaWellKnownNames.InteractionRoot);
            var berthRequest = new FomInteractionClass(
                "BerthRequest",
                parameters: new[] { new FomParameter("Draught", dataType: "HLAfloat32BE") });
            builder.AddInteractionClass(interactionRoot);
            builder.AddInteractionClass(berthRequest, interactionRoot);

            return builder.Build();
        }

        /// <summary>
        /// A 60-octet <c>Spatial</c> value with DRM_FPW chosen: the discriminant 2, seven octets of
        /// padding, then the 52-octet <c>SpatialFPStruct</c> (world location, IsFrozen false and three
        /// octets of padding, orientation 0.5, -1.25, 3.0 and velocity 10.0, -2.5, 0.25).
        /// </summary>
        public static byte[] SpatialSample() {
            var octets = new List<byte> { 2, 0, 0, 0, 0, 0, 0, 0 };
            octets.AddRange(BigEndian(BitConverter.GetBytes(X)));
            octets.AddRange(BigEndian(BitConverter.GetBytes(Y)));
            octets.AddRange(BigEndian(BitConverter.GetBytes(Z)));
            octets.AddRange(new byte[4]);
            foreach (float value in new[] { 0.5f, -1.25f, 3.0f, 10.0f, -2.5f, 0.25f }) {
                octets.AddRange(BigEndian(BitConverter.GetBytes(value)));
            }

            return octets.ToArray();
        }

        /// <summary>Octets from lowercase hex text without separators, e.g. <c>"0a01"</c>.</summary>
        public static byte[] FromHex(string hex) {
            var octets = new byte[hex.Length / 2];
            for (int i = 0; i < octets.Length; i++) {
                octets[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
            }

            return octets;
        }

        private static byte[] BigEndian(byte[] octets) {
            if (BitConverter.IsLittleEndian) {
                Array.Reverse(octets);
            }

            return octets;
        }

        private static void AddDataTypes(FomDocumentBuilder builder) {
            builder.AddDataType(new EnumeratedDataType(
                "RPRboolean",
                "HLAoctet",
                enumerators: new[] { new EnumeratorValue("False", "0"), new EnumeratorValue("True", "1") }));
            builder.AddDataType(new EnumeratedDataType(
                "DeadReckoningAlgorithmEnum8",
                "HLAoctet",
                enumerators: new[] {
                    new EnumeratorValue("Other", "0"),
                    new EnumeratorValue("Static", "1"),
                    new EnumeratorValue("DRM_FPW", "2"),
                    new EnumeratorValue("DRM_RPW", "3"),
                    new EnumeratorValue("DRM_RVW", "4"),
                    new EnumeratorValue("DRM_FVW", "5"),
                    new EnumeratorValue("DRM_FPB", "6"),
                    new EnumeratorValue("DRM_RPB", "7"),
                    new EnumeratorValue("DRM_RVB", "8"),
                    new EnumeratorValue("DRM_FVB", "9"),
                }));
            builder.AddDataType(Record("WorldLocationStruct", "X", "HLAfloat64BE", "Y", "HLAfloat64BE", "Z", "HLAfloat64BE"));
            builder.AddDataType(Record("OrientationStruct", "Psi", "HLAfloat32BE", "Theta", "HLAfloat32BE", "Phi", "HLAfloat32BE"));
            builder.AddDataType(Record("VelocityVectorStruct", "XVelocity", "HLAfloat32BE", "YVelocity", "HLAfloat32BE", "ZVelocity", "HLAfloat32BE"));
            builder.AddDataType(Record("AccelerationVectorStruct", "XAcceleration", "HLAfloat32BE", "YAcceleration", "HLAfloat32BE", "ZAcceleration", "HLAfloat32BE"));
            builder.AddDataType(Record("AngularVelocityVectorStruct", "XAngularVelocity", "HLAfloat32BE", "YAngularVelocity", "HLAfloat32BE", "ZAngularVelocity", "HLAfloat32BE"));
            builder.AddDataType(SpatialRecord("SpatialStaticStruct"));
            builder.AddDataType(SpatialRecord("SpatialFPStruct", "VelocityVector", "VelocityVectorStruct"));
            builder.AddDataType(SpatialRecord("SpatialRPStruct", "VelocityVector", "VelocityVectorStruct", "AngularVelocity", "AngularVelocityVectorStruct"));
            builder.AddDataType(SpatialRecord(
                "SpatialRVStruct",
                "VelocityVector", "VelocityVectorStruct",
                "AccelerationVector", "AccelerationVectorStruct",
                "AngularVelocity", "AngularVelocityVectorStruct"));
            builder.AddDataType(SpatialRecord("SpatialFVStruct", "VelocityVector", "VelocityVectorStruct", "AccelerationVector", "AccelerationVectorStruct"));
            builder.AddDataType(new VariantRecordDataType(
                "SpatialVariantStruct",
                "DeadReckoningAlgorithm",
                "DeadReckoningAlgorithmEnum8",
                "HLAvariantRecord",
                alternatives: new[] {
                    new VariantAlternative("SpatialStatic", "Static", "SpatialStaticStruct"),
                    new VariantAlternative("SpatialFPW", "DRM_FPW", "SpatialFPStruct"),
                    new VariantAlternative("SpatialRPW", "DRM_RPW", "SpatialRPStruct"),
                    new VariantAlternative("SpatialRVW", "DRM_RVW", "SpatialRVStruct"),
                    new VariantAlternative("SpatialFVW", "DRM_FVW", "SpatialFVStruct"),
                    new VariantAlternative("SpatialFPB", "DRM_FPB", "SpatialFPStruct"),
                    new VariantAlternative("SpatialRPB", "DRM_RPB", "SpatialRPStruct"),
                    new VariantAlternative("SpatialRVB", "DRM_RVB", "SpatialRVStruct"),
                    new VariantAlternative("SpatialFVB", "DRM_FVB", "SpatialFVStruct"),
                }));

            builder.AddDataType(new SimpleDataType("Octet", "HLAoctet", "NA", "1", "perfect"));
            builder.AddDataType(new BasicDataType("RPRunsignedInteger16BE", "16", "Integer in the range [0, 2^16 - 1].", "Big", "16-bit unsigned integer, big-endian."));
            builder.AddDataType(Record("FederateIdentifierStruct", "SiteID", "RPRunsignedInteger16BE", "ApplicationID", "RPRunsignedInteger16BE"));
            builder.AddDataType(Record("EntityIdentifierStruct", "FederateIdentifier", "FederateIdentifierStruct", "EntityNumber", "RPRunsignedInteger16BE"));
            builder.AddDataType(Record(
                "EntityTypeStruct",
                "EntityKind", "Octet",
                "Domain", "Octet",
                "CountryCode", "RPRunsignedInteger16BE",
                "Category", "Octet",
                "Subcategory", "Octet",
                "Specific", "Octet",
                "Extra", "Octet"));
            builder.AddDataType(new EnumeratedDataType(
                "MarkingEncodingEnum8",
                "HLAoctet",
                enumerators: new[] {
                    new EnumeratorValue("Other", "0"),
                    new EnumeratorValue("ASCII", "1"),
                    new EnumeratorValue("ArmyMarkingCCTT", "2"),
                    new EnumeratorValue("DigitChevron", "3"),
                }));
            builder.AddDataType(new ArrayDataType("MarkingArray11", "Octet", "11", "HLAfixedArray"));
            builder.AddDataType(Record("MarkingStruct", "MarkingEncodingType", "MarkingEncodingEnum8", "MarkingData", "MarkingArray11"));

            builder.AddDataType(Record("HoldStruct", "Bay", "HLAoctet", "Tonnes", "HLAfloat64BE"));
            builder.AddDataType(new ArrayDataType("HoldArray", "HoldStruct", "Dynamic", "HLAvariableArray"));
        }

        /// <summary>One of the spatial records: the three fields they all start with, then its own.</summary>
        private static FixedRecordDataType SpatialRecord(string name, params string[] namesAndTypes) {
            var common = new[] { "WorldLocation", "WorldLocationStruct", "IsFrozen", "RPRboolean", "Orientation", "OrientationStruct" };
            return Record(name, common.Concat(namesAndTypes).ToArray());
        }

        /// <summary>A fixed record with the standard encoding from alternating field names and datatypes.</summary>
        private static FixedRecordDataType Record(string name, params string[] namesAndTypes) {
            var fields = new List<RecordField>();
            for (int i = 0; i < namesAndTypes.Length; i += 2) {
                fields.Add(new RecordField(namesAndTypes[i], namesAndTypes[i + 1], null, null, null, null, null));
            }

            return new FixedRecordDataType(name, "HLAfixedRecord", null, fields: fields);
        }
    }
}
