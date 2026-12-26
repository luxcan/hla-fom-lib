using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// A small harbour FOM made only through public constructors and <see cref="FomDocumentBuilder"/>,
    /// without a file. Every element constructor of
    /// the public model is called here, with named optional arguments.
    /// </summary>
    internal static class SampleDocument {
        public const string SourcePath = "harbour.xml";

        public static FomDocument Build() {
            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010) {
                SourcePath = SourcePath,
                SourceNamespace = "http://standards.ieee.org/IEEE1516-2010",
                Identification = Identification(),
                Time = new FomTime(
                    timeStampDataType: "HLAfloat64Time",
                    timeStampSemantics: "Seconds since the start of the exercise.",
                    lookaheadDataType: "HLAfloat64Time",
                    lookaheadSemantics: "Seconds."),
            };

            AddObjectClasses(builder);
            AddInteractionClasses(builder);
            AddDataTypes(builder);
            AddTables(builder);

            builder.AddDiagnostic(new FomDiagnostic(
                DiagnosticSeverity.Info,
                FomDiagnosticCategory.Content,
                "The harbour model has one class table.",
                line: 2,
                column: 3,
                path: "objectModel/objects",
                sourceFile: SourcePath,
                snippet: new DiagnosticSnippet(1, new[] { "<objectModel>", "  <objects>" }, markLine: 2, markColumn: 3, markLength: 9),
                subject: "HLAobjectRoot.Vessel",
                relatedElements: new[] { "HLAobjectRoot.Vessel.Tug" }));

            return builder.Build();
        }

        private static ModelIdentification Identification() {
            var identification = new ModelIdentificationBuilder {
                Name = "Harbour",
                Type = "FOM",
                Version = "1.0",
                ModificationDate = "2026-12-19",
                SecurityClassification = "Unclassified",
                ReleaseRestriction = "None",
                Purpose = "Consumer proof",
                ApplicationDomain = "Test",
                Description = "A harbour with vessels and tugs.",
                UseLimitation = "Tests only",
                Other = "Built in C# 7.3",
                Glyph = "harbour.png",
            };
            identification.Keywords.Add("harbour");
            identification.PointsOfContact.Add("Harbour office");
            identification.UseHistory.Add("Written for the consumer proof");
            identification.References.Add(new ModelReference("Dependency", "HarbourBase"));
            identification.References.Add(new ModelReference(null, "Port handbook"));
            return identification.Build();
        }

        private static void AddObjectClasses(FomDocumentBuilder builder) {
            var root = new FomObjectClass(
                HlaWellKnownNames.ObjectRoot,
                attributes: new[] {
                    new FomAttribute(HlaWellKnownNames.PrivilegeToDelete, dataType: "HLAtoken", updateType: "Static", ownership: "DivestAcquire", sharing: "PublishSubscribe", transportation: "HLAreliable", order: "TimeStamp"),
                });
            var vessel = new FomObjectClass(
                "Vessel",
                sharing: "PublishSubscribe",
                semantics: "A ship in the harbour.",
                notes: "Note1",
                attributes: new[] {
                    new FomAttribute("CallSign", dataType: "HLAunicodeString", updateType: "Static", transportation: "HLAreliable", order: "TimeStamp"),
                    new FomAttribute(
                        "Draught",
                        dataType: "Metres",
                        updateType: "Conditional",
                        updateCondition: "On change",
                        ownership: "NoTransfer",
                        sharing: "PublishSubscribe",
                        transportation: "HLAbestEffort",
                        order: "Receive",
                        routingSpace: "Quay",
                        units: "m",
                        resolution: "0.01",
                        accuracy: "0.1",
                        accuracyCondition: "Perfect",
                        semantics: "Depth below the waterline.",
                        notes: "Note1",
                        dimensions: new[] { "BerthZone" }),
                    new FomAttribute("Position", dataType: "Position"),
                    new FomAttribute("Mooring", dataType: "MooringState"),
                    new FomAttribute("Hatches", dataType: "HatchArray", cardinality: "4"),
                });
            var tug = new FomObjectClass(
                "Tug",
                attributes: new[] {
                    new FomAttribute("BollardPull", dataType: "Tonnes"),
                    new FomAttribute("Draught", dataType: "Metres"),
                });
            var manager = new FomObjectClass(HlaWellKnownNames.Manager);
            var federate = new FomObjectClass("HLAfederate", attributes: new[] { new FomAttribute("HLAfederateName", dataType: "HLAunicodeString") });

            // A child may be added before its parent; the builder links them at Build.
            builder.AddObjectClass(tug, vessel);
            builder.AddObjectClass(root);
            builder.AddObjectClass(vessel, root);
            builder.AddObjectClass(manager, root);
            builder.AddObjectClass(federate, manager);
        }

        private static void AddInteractionClasses(FomDocumentBuilder builder) {
            var root = new FomInteractionClass(HlaWellKnownNames.InteractionRoot);
            var berthAssigned = new FomInteractionClass(
                "BerthAssigned",
                sharing: "PublishSubscribe",
                transportation: "HLAreliable",
                order: "TimeStamp",
                routingSpace: "Quay",
                semantics: "A vessel was given a berth.",
                notes: "Note1",
                parameters: new[] {
                    new FomParameter("BerthNumber", dataType: "BerthIndex"),
                    new FomParameter(
                        "Vessel",
                        dataType: "HLAunicodeString",
                        cardinality: "1",
                        units: "NA",
                        resolution: "NA",
                        accuracy: "NA",
                        accuracyCondition: "NA",
                        semantics: "The call sign.",
                        notes: "Note1"),
                },
                dimensions: new[] { "BerthZone" });
            var tugAssigned = new FomInteractionClass("TugAssigned", parameters: new[] { new FomParameter("Tug", dataType: "HLAunicodeString") });

            builder.AddInteractionClass(root);
            builder.AddInteractionClass(berthAssigned, root);
            builder.AddInteractionClass(tugAssigned, berthAssigned);
        }

        private static void AddDataTypes(FomDocumentBuilder builder) {
            builder.AddDataType(new BasicDataType("Octet8Harbour", "8", "Unsigned byte", "Big", "One octet.", semantics: "Harbour byte.", notes: "Note1"));
            builder.AddDataType(new SimpleDataType("Metres", "HLAfloat64BE", "m", "0.01", "0.1"));
            builder.AddDataType(new SimpleDataType("Tonnes", "HLAfloat32BE", "t", null, null));
            builder.AddDataType(new SimpleDataType("BerthIndex", "HLAinteger32BE", null, null, null));
            builder.AddDataType(new EnumeratedDataType(
                "MooringKind",
                "HLAoctet",
                enumerators: new[] {
                    new EnumeratorValue("Slack", "0"),
                    new EnumeratorValue("Taut", "1"),
                    new EnumeratorValue("Parted", "2, 3", semantics: "Either line parted."),
                }));
            builder.AddDataType(new ArrayDataType("HatchArray", "HLAboolean", "4", "HLAfixedArray"));
            builder.AddDataType(new ArrayDataType("CallSigns", "HLAunicodeString", "Dynamic", "HLAvariableArray"));
            builder.AddDataType(new FixedRecordDataType(
                "Position",
                "HLAfixedRecord",
                null,
                fields: new[] {
                    new RecordField("X", "Metres", null, null, null, null, null),
                    new RecordField("Y", "Metres", "1", "m", "0.01", "0.1", "Perfect", semantics: "North.", notes: "Note1"),
                }));
            builder.AddDataType(new VariantRecordDataType(
                "MooringState",
                "Kind",
                "MooringKind",
                "HLAvariantRecord",
                alternatives: new[] {
                    new VariantAlternative("SlackLength", "Slack", "Metres"),
                    new VariantAlternative("TautLoad", "Taut", "Tonnes"),
                    new VariantAlternative("Unknown", "HLAother", null),
                }));
        }

        private static void AddTables(FomDocumentBuilder builder) {
            builder.AddDimension(new FomDimension("BerthZone", dataType: "BerthIndex", upperBound: "16", normalization: "linear", value: "[0..16)"));
            builder.AddRoutingSpace(new FomRoutingSpace("Quay", semantics: "Quayside regions.", dimensions: new[] { "BerthZone" }));
            builder.AddTransportation(new FomTransportation("HLAreliable", reliable: "Yes", semantics: "Reliable delivery."));
            builder.AddSynchronization(new FomSynchronization("ReadyToSail", capability: "Achieve", dataType: "HLAunicodeString"));
            builder.AddUpdateRate(new FomUpdateRate("Slow", rate: "1"));
            builder.AddSwitch(new FomSwitch("AutoProvide", isEnabled: "Enabled", resignSwitch: null));
            builder.AddTag(new FomTag("UpdateReflectTag", dataType: "HLAunicodeString"));
            builder.AddNote(new FomNote("Note1", label: "N1", text: "Written for the consumer proof."));
        }
    }
}
