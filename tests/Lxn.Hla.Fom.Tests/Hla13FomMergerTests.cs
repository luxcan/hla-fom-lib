using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// An HLA 1.3 federation is described by two files and neither is complete: the <c>.fed</c> the RTI
/// loads has the structure but no types, and the <c>.omt</c> has the types but is never loaded.
/// Merging them is the only way to get a whole 1.3 model.
/// </summary>
/// <remarks>
/// <c>harbour.fed</c> and <c>harbour.omt</c> describe the same federation, so they line up exactly.
/// <c>harbour-drifted.omt</c> is an older draft of the OMT that has drifted away from the FED in both
/// directions: one class, attribute, interaction and parameter missing, and one of each added.
/// </remarks>
public sealed class Hla13FomMergerTests {
    private const string Folder = "Hla13Merge";

    [Fact]
    public void TheMergedDocumentKeepsTheFedStructure() {
        var fed = Parse("harbour.fed");
        var merged = MergeHarbour();

        Assert.Equal(FomStandard.Hla13, merged.Standard);
        Assert.Equal(fed.AllObjectClasses().Count, merged.AllObjectClasses().Count);
        Assert.Equal(fed.AttributeCount, merged.AttributeCount);
        Assert.Equal(fed.AllInteractionClasses().Count, merged.AllInteractionClasses().Count);
        Assert.Equal(fed.ParameterCount, merged.ParameterCount);

        // The FED root survives, complete with its routing spaces.
        Assert.Contains(merged.AllObjectClasses(), c => c.Name == "ObjectRoot");
        var space = Assert.Single(merged.RoutingSpaces);
        Assert.Equal("QuaySpace", space.Name);
        Assert.Equal(new[] { "BerthIndex" }, space.Dimensions);
    }

    [Fact]
    public void TheMergedDocumentKeepsTheFedRootNamesAndQualifiedNames() {
        var merged = MergeHarbour();

        Assert.Equal("ObjectRoot", Assert.Single(merged.ObjectClasses).Name);
        Assert.Equal("InteractionRoot", Assert.Single(merged.InteractionClasses).Name);

        // The OMT names its classes without the root ("Vessel.ContainerShip"); the merge keeps the FED's.
        Assert.Contains(merged.AllObjectClasses(), c => c.QualifiedName == "ObjectRoot.Vessel.ContainerShip");
        Assert.Contains(merged.AllInteractionClasses(), c => c.QualifiedName == "InteractionRoot.CargoLoaded");
        Assert.DoesNotContain(merged.AllObjectClasses(), c => c.QualifiedName == "Vessel.ContainerShip");
    }

    [Fact]
    public void TheMergedDocumentGainsTheDatatypesTheFedLacked() {
        var fed = Parse("harbour.fed");
        var merged = MergeHarbour();

        Assert.True(fed.DataTypes.IsEmpty, "a FED has no datatypes to begin with");

        var datatypes = merged.DataTypes;
        Assert.Equal("QuayPosition", Assert.Single(datatypes.FixedRecordDataTypes).Name);
        var cargoKind = Assert.Single(datatypes.EnumeratedDataTypes);
        Assert.Equal("CargoKind", cargoKind.Name);
        Assert.Equal(new[] { "Dry", "Reefer" }, cargoKind.Enumerators.Select(e => e.Name));
        Assert.Equal(2, merged.DataTypes.AllDataTypes().Count);

        var note = Assert.Single(merged.Notes);
        Assert.Equal("1", note.Label);
    }

    /// <summary>
    /// Stated directly on the model: the merge holds what only the OMT has (datatypes) and what only
    /// the FED has (routing spaces), so it is richer than either file alone.
    /// </summary>
    [Fact]
    public void TheMergedPairHoldsWhatOnlyEachFileHas() {
        var fed = Parse("harbour.fed");
        var omt = Parse("harbour.omt");
        var merged = Hla13FomMerger.Merge(fed, omt);

        Assert.True(fed.DataTypes.IsEmpty);
        Assert.Empty(omt.RoutingSpaces);

        Assert.Equal(omt.DataTypes.AllDataTypes().Count, merged.DataTypes.AllDataTypes().Count);
        Assert.Equal(fed.RoutingSpaces.Count, merged.RoutingSpaces.Count);
        Assert.Equal("best_effort", FindAttribute(merged, "ObjectRoot.Vessel.Position").Transportation);
        Assert.Equal("QuayPosition", FindAttribute(merged, "ObjectRoot.Vessel.Position").DataType);
    }

    [Fact]
    public void TheEnrichmentCountsSayHowMuchTheOmtContributed() {
        var merged = MergeHarbour();

        var summary = Assert.Single(merged.Diagnostics, d => d.Code == FomDiagnosticCodes.PairMerged);
        Assert.Equal(DiagnosticSeverity.Info, summary.Severity);
        Assert.Equal(FomDiagnosticCategory.Hla13Merge, summary.Category);
        Assert.Contains(
            "3 object class(es), 5 attribute(s), 2 interaction class(es) and 4 parameter(s) took values from the OMT",
            summary.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EveryAttributeThatTheOmtDescribesEndsUpTyped() {
        var merged = MergeHarbour();

        var attributes = merged.AllObjectClasses()
            .SelectMany(c => c.Attributes)
            // The FED root's privilegeToDelete has no OMT counterpart by design.
            .Where(a => a.Name.IndexOf("privilegeToDelete", StringComparison.OrdinalIgnoreCase) < 0)
            .ToList();

        Assert.Equal(5, attributes.Count);
        Assert.All(attributes, a => Assert.False(string.IsNullOrWhiteSpace(a.DataType),
            $"{a.QualifiedName} was not typed by the merge"));
        Assert.Null(FindAttribute(merged, "ObjectRoot.privilegeToDelete").DataType);
    }

    [Fact]
    public void TheOmtTablesAreOverlaidOntoClassesAttributesInteractionsAndParameters() {
        var merged = MergeHarbour();

        var vessel = FindClass(merged, "ObjectRoot.Vessel");
        Assert.Equal("PublishSubscribe", vessel.Sharing);
        Assert.Equal("Any ship inside the harbour.", vessel.Semantics);

        var hull = FindAttribute(merged, "ObjectRoot.Vessel.HullNumber");
        Assert.Equal("string", hull.DataType);
        Assert.Equal("1", hull.CardinalityText);
        Assert.Equal("Static", hull.UpdateType);
        Assert.Equal("NoTransfer", hull.Ownership);
        Assert.Equal("PublishSubscribe", hull.Sharing);
        Assert.Equal("Registered hull identifier.", hull.Semantics);

        var berthRequest = FindInteraction(merged, "InteractionRoot.BerthRequest");
        Assert.Equal("PublishSubscribe", berthRequest.Sharing);
        Assert.Equal("A vessel asks for a berth.", berthRequest.Semantics);

        Assert.Equal("short", FindParameter(merged, "InteractionRoot.BerthRequest.BerthNumber").DataType);
        Assert.Equal("CargoKind", FindParameter(merged, "InteractionRoot.CargoLoaded.Kind").DataType);
    }

    [Fact]
    public void TheOmtIdentificationIsPreferredOverTheFedHeader() {
        var fed = Parse("harbour.fed");
        var merged = MergeHarbour();

        Assert.Equal("HarbourOps", fed.Identification.Name);
        Assert.Equal("Harbour Operations", merged.Identification.Name);
        Assert.Equal("2.0", merged.Identification.Version);
        Assert.Equal("FOM", merged.Identification.Type);
        Assert.Equal("Test model of a small container harbour.", merged.Identification.Purpose);
    }

    /// <summary>
    /// The FED is what the RTI actually loads, so where the two files disagree the FED must win.
    /// </summary>
    [Fact]
    public void TheFedWinsOnTransportationAndOrder() {
        var fed = Parse("harbour.fed");
        var merged = MergeHarbour();

        var fedAttributes = fed.AllObjectClasses().SelectMany(c => c.Attributes)
            .Where(a => a.Transportation is not null)
            .ToList();
        Assert.NotEmpty(fedAttributes);

        foreach (var fedAttribute in fedAttributes) {
            var mergedAttribute = FindAttribute(merged, fedAttribute.QualifiedName);

            Assert.Equal(fedAttribute.Transportation, mergedAttribute.Transportation);
            Assert.Equal(fedAttribute.Order, mergedAttribute.Order);
            Assert.Equal(fedAttribute.RoutingSpace, mergedAttribute.RoutingSpace);
        }

        // The OMT says reliable/receive for Position and reliable/timestamp for CargoLoaded.
        var position = FindAttribute(merged, "ObjectRoot.Vessel.Position");
        Assert.Equal("best_effort", position.Transportation);
        Assert.Equal("timestamp", position.Order);
        Assert.Equal("QuaySpace", position.RoutingSpace);

        var cargoLoaded = FindInteraction(merged, "InteractionRoot.CargoLoaded");
        Assert.Equal("best_effort", cargoLoaded.Transportation);
        Assert.Equal("receive", cargoLoaded.Order);
        Assert.Equal("QuaySpace", cargoLoaded.RoutingSpace);
    }

    [Fact]
    public void TheOmtFillsTransportationAndOrderOnlyWhereTheFedLeftThemEmpty() {
        var fed = Parse("harbour.fed");
        var hull = FindAttribute(fed, "ObjectRoot.Vessel.HullNumber");
        hull.Transportation = null;
        hull.Order = null;

        var merged = Hla13FomMerger.Merge(fed, Parse("harbour.omt"));

        var mergedHull = FindAttribute(merged, "ObjectRoot.Vessel.HullNumber");
        Assert.Equal("reliable", mergedHull.Transportation);
        Assert.Equal("receive", mergedHull.Order);
    }

    [Fact]
    public void TheOmtFillsAnInteractionsTransportationAndOrderWhereTheFedLeftThemEmpty() {
        // Some tools write '(class Name)' for an interaction with no transport or order at all.
        var fed = Parse("harbour.fed");
        var request = FindInteraction(fed, "InteractionRoot.BerthRequest");
        request.Transportation = null;
        request.Order = null;

        var merged = Hla13FomMerger.Merge(fed, Parse("harbour.omt"));

        var mergedRequest = FindInteraction(merged, "InteractionRoot.BerthRequest");
        Assert.Equal("reliable", mergedRequest.Transportation);
        Assert.Equal("timestamp", mergedRequest.Order);
    }

    [Fact]
    public void MergingDoesNotMutateEitherInput() {
        var fed = Parse("harbour.fed");
        var omt = Parse("harbour.omt");
        var fedDiagnostics = fed.Diagnostics.Count;
        var omtDiagnostics = omt.Diagnostics.Count;

        var merged = Hla13FomMerger.Merge(fed, omt);

        // The caller may still want the originals; the merge must work on a copy.
        Assert.NotSame(fed, merged);
        Assert.True(fed.DataTypes.IsEmpty, "the FED was mutated by the merge");
        Assert.All(fed.AllObjectClasses().SelectMany(c => c.Attributes), a => Assert.Null(a.DataType));
        Assert.All(fed.AllInteractionClasses().SelectMany(c => c.Parameters), p => Assert.Null(p.DataType));
        Assert.Equal("HarbourOps", fed.Identification.Name);
        Assert.Equal(fedDiagnostics, fed.Diagnostics.Count);

        Assert.Equal("reliable", FindAttribute(omt, "Vessel.Position").Transportation);
        Assert.Equal(omtDiagnostics, omt.Diagnostics.Count);
        Assert.Equal(new[] { "Vessel", "Crane" }, omt.ObjectClasses.Select(c => c.Name));

        // Changing the merged copy must not reach back into either input.
        FindAttribute(merged, "ObjectRoot.Vessel.HullNumber").Units = "changed";
        merged.DataTypes.EnumeratedDataTypes[0].Name = "changed";
        Assert.Null(FindAttribute(fed, "ObjectRoot.Vessel.HullNumber").Units);
        Assert.Equal("CargoKind", omt.DataTypes.EnumeratedDataTypes[0].Name);
    }

    [Fact]
    public void AMatchedPairReportsNoStructuralMismatches() {
        var merged = MergeHarbour();

        // The two files describe the same federation, so nothing should be left over either way.
        Assert.Empty(OmtOnly(merged));
        Assert.Empty(FedOnly(merged));
        Assert.DoesNotContain(merged.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains(merged.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Info &&
            d.Message.IndexOf("Merged the HLA 1.3 pair 'harbour.fed' (structure) with 'harbour.omt'", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void ADriftedPairListsTheMismatchesInBothDirections() {
        var merged = MergeDrifted();

        Assert.Equal(
            new[] {
                "ObjectRoot.Vessel.DraughtMetres",
                "ObjectRoot.Crane",
                "InteractionRoot.BerthRequest.BerthNumber",
                "InteractionRoot.CargoLoaded",
            },
            FedOnly(merged));
        Assert.Equal(
            new[] {
                "Vessel.SpeedKnots",
                "Pilot",
                "BerthRequest.Priority",
                "TideWarning",
            },
            OmtOnly(merged));
    }

    [Fact]
    public void AMissingSubtreeIsReportedOnceAtItsTopmostClass() {
        var merged = MergeDrifted();

        // Crane's attribute and Pilot's subclass and attributes are covered by their class's entry.
        Assert.DoesNotContain(FedOnly(merged), n => n.IndexOf("LiftLimitTonnes", StringComparison.Ordinal) >= 0);
        Assert.DoesNotContain(OmtOnly(merged), n => n.IndexOf("Apprentice", StringComparison.Ordinal) >= 0);
        Assert.DoesNotContain(OmtOnly(merged), n => n.IndexOf("LicenceGrade", StringComparison.Ordinal) >= 0);
        Assert.DoesNotContain(OmtOnly(merged), n => n.IndexOf("HeightMetres", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void AFedSubclassUnderAnUnmatchedFedClassIsNotListedSeparately() {
        var fed = Parse("harbour.fed");
        var crane = FindClass(fed, "ObjectRoot.Crane");
        crane.Children.Add(new FomObjectClass {
            Name = "GantryCrane",
            QualifiedName = "ObjectRoot.Crane.GantryCrane",
            Parent = crane,
        });

        var merged = Hla13FomMerger.Merge(fed, Parse("harbour-drifted.omt"));

        Assert.Contains("ObjectRoot.Crane", FedOnly(merged));
        Assert.DoesNotContain(FedOnly(merged), n => n.IndexOf("GantryCrane", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void AnOmtSubclassUnderAMatchedOmtClassIsListed() {
        var omt = Parse("harbour.omt");
        ChildClass(FindClass(omt, "Vessel"), "Tanker");

        var merged = Hla13FomMerger.Merge(Parse("harbour.fed"), omt);

        Assert.Equal("Vessel.Tanker", Assert.Single(OmtOnly(merged)));
        Assert.Empty(FedOnly(merged));
    }

    [Fact]
    public void ADriftedPairIsReportedAsOneWarningPerUnmatchedElement() {
        var fedPath = TestFiles.Path(Folder, "harbour.fed");
        var omtPath = TestFiles.Path(Folder, "harbour-drifted.omt");
        var mismatches = MergeDrifted().Diagnostics.Where(d => d.Code == FomDiagnosticCodes.PairMismatch).ToList();

        Assert.Equal(8, mismatches.Count);
        Assert.All(mismatches, d => {
            Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
            Assert.Equal(FomDiagnosticCategory.Hla13Merge, d.Category);
            Assert.Null(d.Snippet);
            Assert.Null(d.Line);
        });

        // Placed in the file that declares the element, naming the file it is missing from.
        var fedSide = Assert.Single(mismatches, d => d.Subject == "ObjectRoot.Crane");
        Assert.Equal(fedPath, fedSide.SourceFile);
        Assert.Equal(new[] { omtPath }, fedSide.RelatedElements);
        Assert.StartsWith("Object class 'ObjectRoot.Crane'", fedSide.Message, StringComparison.Ordinal);

        var omtSide = Assert.Single(mismatches, d => d.Subject == "Pilot");
        Assert.Equal(omtPath, omtSide.SourceFile);
        Assert.Equal(new[] { fedPath }, omtSide.RelatedElements);
    }

    [Fact]
    public void ADriftedPairStillTypesWhatDoesLineUp() {
        var merged = MergeDrifted();

        Assert.Equal("string", FindAttribute(merged, "ObjectRoot.Vessel.HullNumber").DataType);
        Assert.Equal("short", FindAttribute(merged, "ObjectRoot.Vessel.ContainerShip.TeuCapacity").DataType);
        Assert.Equal("string", FindParameter(merged, "InteractionRoot.BerthRequest.VesselHull").DataType);

        // Unmatched FED elements keep their structure but stay untyped.
        Assert.Null(FindAttribute(merged, "ObjectRoot.Vessel.DraughtMetres").DataType);
        Assert.Null(FindAttribute(merged, "ObjectRoot.Crane.LiftLimitTonnes").DataType);
        Assert.Null(FindParameter(merged, "InteractionRoot.BerthRequest.BerthNumber").DataType);

        // OMT-only elements are reported, not grafted onto the FED structure.
        Assert.DoesNotContain(merged.AllObjectClasses(), c => c.Name == "Pilot");
        Assert.DoesNotContain(merged.AllInteractionClasses(), c => c.Name == "TideWarning");
        Assert.DoesNotContain(FindClass(merged, "ObjectRoot.Vessel").Attributes, a => a.Name == "SpeedKnots");
    }

    [Fact]
    public void TheOmtsPrivilegeToDeleteIsNeverReportedAsAMismatch() {
        var merged = MergeDrifted();

        Assert.DoesNotContain(OmtOnly(merged), n => n.IndexOf("privilegeToDelete", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    [Fact]
    public void TheFedsPrivilegeToDeleteOnAMatchedClassIsNeverReportedAsAMismatch() {
        var fed = Parse("harbour.fed");
        var vessel = FindClass(fed, "ObjectRoot.Vessel");
        vessel.Attributes.Add(new FomAttribute {
            Name = "privilegeToDelete",
            QualifiedName = "ObjectRoot.Vessel.privilegeToDelete",
            Transportation = "reliable",
            Order = "timestamp",
        });

        var merged = Hla13FomMerger.Merge(fed, Parse("harbour.omt"));

        Assert.Empty(FedOnly(merged));
        Assert.Null(FindAttribute(merged, "ObjectRoot.Vessel.privilegeToDelete").DataType);
    }

    [Fact]
    public void AMismatchedPairIsReportedRatherThanSilentlyAccepted() {
        var fed = Parse("harbour.fed");
        var omt = Parse("harbour.omt");

        // Pretend the OMT describes a class the FED has never heard of.
        var stray = new FomObjectClass { Name = "Lighthouse", QualifiedName = "Lighthouse" };
        stray.Attributes.Add(new FomAttribute {
            Name = "BeamRange",
            QualifiedName = "Lighthouse.BeamRange",
            DataType = "float",
        });
        omt.ObjectClasses.Add(stray);

        var merged = Hla13FomMerger.Merge(fed, omt);

        Assert.Equal("Lighthouse", Assert.Single(OmtOnly(merged)));
        Assert.Empty(FedOnly(merged));
        Assert.Contains(merged.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
    }

    [Fact]
    public void AFloodOfMismatchesIsListedInFull() {
        var fed = Parse("harbour.fed");
        var omt = Parse("harbour.omt");
        for (var i = 1; i <= 60; i++) {
            var name = "Buoy" + i.ToString("00", CultureInfo.InvariantCulture);
            omt.ObjectClasses.Add(new FomObjectClass { Name = name, QualifiedName = name });
        }

        var merged = Hla13FomMerger.Merge(fed, omt);

        var omtOnly = OmtOnly(merged);
        Assert.Equal(60, omtOnly.Count);
        Assert.Equal("Buoy01", omtOnly[0]);
        Assert.Equal("Buoy60", omtOnly[59]);
    }

    [Fact]
    public void AnOmtThatWritesTheRootWrapperStillLinesUp() {
        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        var root = new FomObjectClass { Name = "ObjectRoot", QualifiedName = "ObjectRoot" };
        var vessel = ChildClass(root, "Vessel");
        vessel.Attributes.Add(new FomAttribute {
            Name = "HullNumber",
            QualifiedName = "ObjectRoot.Vessel.HullNumber",
            DataType = "string",
        });
        omt.ObjectClasses.Add(root);

        var merged = Hla13FomMerger.Merge(Parse("harbour.fed"), omt);

        Assert.Equal("string", FindAttribute(merged, "ObjectRoot.Vessel.HullNumber").DataType);
        Assert.Empty(OmtOnly(merged));
        Assert.DoesNotContain("ObjectRoot.Vessel", FedOnly(merged));

        // ObjectRoot is now a matched class, so its privilegeToDelete is examined and still not reported.
        Assert.DoesNotContain(FedOnly(merged), n => n.IndexOf("privilegeToDelete", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void ALeafNameMatchesOnlyWhenItIsUniqueInTheOmt() {
        // The OMT places Crane under a parent the FED does not have, so only its leaf name can match.
        var unique = new FomDocument { Standard = FomStandard.Hla13 };
        var quay = new FomObjectClass { Name = "QuayEquipment", QualifiedName = "QuayEquipment" };
        ChildClass(quay, "Crane").Attributes.Add(new FomAttribute {
            Name = "LiftLimitTonnes",
            QualifiedName = "QuayEquipment.Crane.LiftLimitTonnes",
            DataType = "float",
        });
        unique.ObjectClasses.Add(quay);

        var typed = Hla13FomMerger.Merge(Parse("harbour.fed"), unique);
        Assert.Equal("float", FindAttribute(typed, "ObjectRoot.Crane.LiftLimitTonnes").DataType);

        // A second Crane makes the leaf name ambiguous; matching the wrong one would mistype it.
        var ambiguous = new FomDocument { Standard = FomStandard.Hla13 };
        var yard = new FomObjectClass { Name = "YardEquipment", QualifiedName = "YardEquipment" };
        ChildClass(yard, "Crane").Attributes.Add(new FomAttribute {
            Name = "LiftLimitTonnes",
            QualifiedName = "YardEquipment.Crane.LiftLimitTonnes",
            DataType = "short",
        });
        ambiguous.ObjectClasses.Add(quay);
        ambiguous.ObjectClasses.Add(yard);

        var merged = Hla13FomMerger.Merge(Parse("harbour.fed"), ambiguous);
        Assert.Null(FindAttribute(merged, "ObjectRoot.Crane.LiftLimitTonnes").DataType);
        Assert.Contains("ObjectRoot.Crane", FedOnly(merged));
    }

    [Fact]
    public void AClassPairedByItsNameAloneIsReportedWithBothPaths() {
        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        ChildClass(RootClass(omt, "QuayEquipment"), "Crane");

        var pair = Assert.Single(Hla13FomMerger.Merge(Parse("harbour.fed"), omt).Diagnostics, d => d.Code == FomDiagnosticCodes.PairMatchedByName);

        Assert.Equal(DiagnosticSeverity.Warning, pair.Severity);
        Assert.Equal("ObjectRoot.Crane", pair.Subject);
        Assert.Equal(new[] { "QuayEquipment.Crane" }, pair.RelatedElements);
    }

    [Fact]
    public void AManagementClassPairedByItsNameAloneIsOnlyInformation() {
        var fed = new FomDocument { Standard = FomStandard.Hla13 };
        ChildClass(ChildClass(RootClass(fed, "ObjectRoot"), "Manager"), "Federate");
        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        RootClass(omt, "Federate");

        var pair = Assert.Single(Hla13FomMerger.Merge(fed, omt).Diagnostics, d => d.Code == FomDiagnosticCodes.PairMatchedByName);

        Assert.Equal(DiagnosticSeverity.Info, pair.Severity);
        Assert.Equal("ObjectRoot.Manager.Federate", pair.Subject);
    }

    [Fact]
    public void AClassMatchedByItsPathIsNotUsedAgainForAnotherOfTheSameName() {
        // The OMT describes Vessel.Light only; Pier.Light must not take its datatype.
        var fed = new FomDocument { Standard = FomStandard.Hla13 };
        var root = RootClass(fed, "ObjectRoot");
        foreach (var parent in new[] { "Pier", "Vessel" }) {
            AddColour(ChildClass(ChildClass(root, parent), "Light"), dataType: null);
        }

        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        RootClass(omt, "Pier");
        AddColour(ChildClass(RootClass(omt, "Vessel"), "Light"), "octet");

        var merged = Hla13FomMerger.Merge(fed, omt);

        Assert.Equal("octet", FindAttribute(merged, "ObjectRoot.Vessel.Light.Colour").DataType);
        Assert.Null(FindAttribute(merged, "ObjectRoot.Pier.Light.Colour").DataType);
        Assert.Contains(merged.Diagnostics, d => d.Code == FomDiagnosticCodes.PairMismatch && d.Subject == "ObjectRoot.Pier.Light");
        Assert.DoesNotContain(merged.Diagnostics, d => d.Code == FomDiagnosticCodes.PairMatchedByName);
    }

    [Fact]
    public void ALeafNameThatRepeatsAmongTheUnmatchedFedClassesPairsNothing() {
        var fed = new FomDocument { Standard = FomStandard.Hla13 };
        var root = RootClass(fed, "ObjectRoot");
        AddColour(ChildClass(ChildClass(root, "Pier"), "Light"), dataType: null);
        AddColour(ChildClass(ChildClass(root, "Vessel"), "Light"), dataType: null);

        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        AddColour(ChildClass(RootClass(omt, "Buoy"), "Light"), "octet");

        var merged = Hla13FomMerger.Merge(fed, omt);

        Assert.All(merged.AllObjectClasses().SelectMany(c => c.Attributes), a => Assert.Null(a.DataType));
    }

    [Fact]
    public void ARoutingSpaceIsTakenFromTheOmtOnlyWhereTheFedNamesNone() {
        var fed = new FomDocument { Standard = FomStandard.Hla13 };
        var tug = ChildClass(RootClass(fed, "ObjectRoot"), "Tug");
        tug.Attributes.Add(new FomAttribute { Name = "Draught", QualifiedName = "ObjectRoot.Tug.Draught" });
        tug.Attributes.Add(new FomAttribute { Name = "Heading", QualifiedName = "ObjectRoot.Tug.Heading", RoutingSpace = "SeaSpace" });
        fed.RoutingSpaces.Add(new FomRoutingSpace { Name = "SeaSpace", QualifiedName = "SeaSpace" });
        fed.InteractionClasses.Add(new FomInteractionClass { Name = "Dock", QualifiedName = "Dock" });

        var omt = new FomDocument { Standard = FomStandard.Hla13 };
        var omtTug = RootClass(omt, "Tug");
        omtTug.Attributes.Add(new FomAttribute { Name = "Draught", RoutingSpace = "QuaySpace" });
        omtTug.Attributes.Add(new FomAttribute { Name = "Heading", RoutingSpace = "QuaySpace" });
        omt.RoutingSpaces.Add(new FomRoutingSpace { Name = "QuaySpace", QualifiedName = "QuaySpace" });
        omt.InteractionClasses.Add(new FomInteractionClass { Name = "Dock", QualifiedName = "Dock", RoutingSpace = "QuaySpace" });

        var merged = Hla13FomMerger.Merge(fed, omt);

        Assert.Equal("QuaySpace", FindAttribute(merged, "ObjectRoot.Tug.Draught").RoutingSpace);
        Assert.Equal("SeaSpace", FindAttribute(merged, "ObjectRoot.Tug.Heading").RoutingSpace);
        Assert.Equal("QuaySpace", FindInteraction(merged, "Dock").RoutingSpace);
        Assert.Equal(new[] { "SeaSpace", "QuaySpace" }, merged.RoutingSpaces.Select(s => s.Name));
    }

    [Fact]
    public void DiagnosticsFromBothInputsAreCarriedThrough() {
        var fed = Parse("harbour.fed");
        var omt = Parse("harbour.omt");

        fed.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Warning, FomDiagnosticCategory.Content, "fed-side marker", line: 7, path: "objects"));
        omt.Diagnostics.Add(new FomDiagnostic(DiagnosticSeverity.Error, FomDiagnosticCategory.Content, "omt-side marker", line: 12));

        var merged = Hla13FomMerger.Merge(fed, omt);

        var fedMarker = Assert.Single(merged.Diagnostics, d => d.Message == "fed-side marker");
        Assert.Equal(DiagnosticSeverity.Warning, fedMarker.Severity);
        Assert.Equal(7, fedMarker.Line);
        Assert.Equal("objects", fedMarker.Path);

        var omtMarker = Assert.Single(merged.Diagnostics, d => d.Message == "omt-side marker");
        Assert.Equal(DiagnosticSeverity.Error, omtMarker.Severity);
        Assert.Equal(12, omtMarker.Line);
        Assert.True(merged.HasErrors);

        // The parsers' own findings come across too, e.g. the OMT's header notice, and the files'
        // diagnostics come first, in order, then the merge's one summary.
        Assert.Equal(fed.Diagnostics.Concat(omt.Diagnostics), merged.Diagnostics.Take(fed.Diagnostics.Count + omt.Diagnostics.Count));
        Assert.Equal(FomDiagnosticCodes.PairMerged, merged.Diagnostics[merged.Diagnostics.Count - 1].Code);
        Assert.Equal(fed.Diagnostics.Count + omt.Diagnostics.Count + 1, merged.Diagnostics.Count);
    }

    [Fact]
    public void MergeRejectsNullInputs() {
        var document = new FomDocument { Standard = FomStandard.Hla13 };

        Assert.Throws<ArgumentNullException>(() => Hla13FomMerger.Merge(null!, document));
        Assert.Throws<ArgumentNullException>(() => Hla13FomMerger.Merge(document, null!));
    }

    private static FomDocument Parse(string fileName) =>
        FomFileParser.ParseFile(TestFiles.Path(Folder, fileName));

    private static FomDocument MergeHarbour() =>
        Hla13FomMerger.Merge(Parse("harbour.fed"), Parse("harbour.omt"));

    private static FomDocument MergeDrifted() =>
        Hla13FomMerger.Merge(Parse("harbour.fed"), Parse("harbour-drifted.omt"));

    /// <summary>The subjects of the mismatches the FED declares, in the order the merge reported them.</summary>
    private static List<string> FedOnly(FomDocument merged) => Mismatches(merged, declaredByFed: true);

    /// <summary>The subjects of the mismatches the OMT declares, in the order the merge reported them.</summary>
    private static List<string> OmtOnly(FomDocument merged) => Mismatches(merged, declaredByFed: false);

    private static List<string> Mismatches(FomDocument merged, bool declaredByFed) =>
        merged.Diagnostics
            .Where(d => d.Code == FomDiagnosticCodes.PairMismatch)
            .Where(d => (d.SourceFile?.EndsWith(".fed", StringComparison.Ordinal) ?? false) == declaredByFed)
            .Select(d => d.Subject!)
            .ToList();

    /// <summary>Adds a root class to <paramref name="document"/> and returns it.</summary>
    private static FomObjectClass RootClass(FomDocument document, string name) {
        var root = new FomObjectClass { Name = name, QualifiedName = name };
        document.ObjectClasses.Add(root);
        return root;
    }

    private static void AddColour(FomObjectClass owner, string? dataType) =>
        owner.Attributes.Add(new FomAttribute { Name = "Colour", QualifiedName = owner.QualifiedName + ".Colour", DataType = dataType });

    /// <summary>Adds a child class under <paramref name="parent"/> and returns it.</summary>
    private static FomObjectClass ChildClass(FomObjectClass parent, string name) {
        var child = new FomObjectClass {
            Name = name,
            QualifiedName = $"{parent.QualifiedName}.{name}",
            Parent = parent,
        };
        parent.Children.Add(child);
        return child;
    }

    private static FomObjectClass FindClass(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllObjectClasses(), c => c.QualifiedName == qualifiedName);

    private static FomAttribute FindAttribute(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllObjectClasses().SelectMany(c => c.Attributes), a => a.QualifiedName == qualifiedName);

    private static FomInteractionClass FindInteraction(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllInteractionClasses(), c => c.QualifiedName == qualifiedName);

    private static FomParameter FindParameter(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllInteractionClasses().SelectMany(c => c.Parameters), p => p.QualifiedName == qualifiedName);
}
