using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Merging;

/// <summary>
/// Combines a parsed HLA 1.3 <c>.fed</c> with its parsed <c>.omt</c> / <c>.omd</c> companion into one
/// complete 1.3 document.
/// </summary>
/// <remarks>
/// <para>
/// Neither 1.3 file says everything. The FED is what the RTI loads, so it is the spine: its class and
/// interaction trees, transportation, order and routing spaces are taken as authoritative and are
/// never overwritten. The OMT is the document the RTI never reads, and it is the only place
/// datatypes, cardinality, units, ownership, sharing, prose and the datatype tables exist, so it is
/// overlaid onto the spine wherever the FED left a property empty.
/// </para>
/// <para>
/// The two files are structured differently and matching has to allow for it: the FED tree is rooted
/// at <c>ObjectRoot</c> / <c>InteractionRoot</c>, while the OMT has no such wrapper — its topmost
/// class is the first real class. So FED <c>ObjectRoot.Vessel.Tug</c> is OMT
/// <c>Vessel.Tug</c>, and the leading root segment is stripped before any lookup.
/// </para>
/// <para>
/// Nothing the caller passed in is mutated: the FED is deep-copied into the merged document and the
/// values taken from the OMT are copied by value, so both inputs remain exactly as they were parsed.
/// Content problems are never thrown. The merged document carries the diagnostics of both inputs,
/// in the order the caller gave the files, then the merge's own: one <see cref="FomDiagnosticCodes.PairMerged"/> summary, one
/// <see cref="FomDiagnosticCodes.PairMatchedByName"/> per class the files place differently (a warning outside the
/// management object model, which FED and OMT files commonly place differently) and one
/// <see cref="FomDiagnosticCodes.PairMismatch"/> warning per element only one of the files declares.
/// </para>
/// </remarks>
internal static class Hla13FomMerger {
    /// <summary>
    /// Merges the OMT's meaning onto the FED's structure.
    /// </summary>
    /// <param name="fed">The parsed <c>.fed</c>. Supplies the structure and is never modified.</param>
    /// <param name="omt">The parsed <c>.omt</c> / <c>.omd</c>. Supplies datatypes and prose, and is never modified.</param>
    /// <param name="objectModelFirst">
    /// True when the caller gave the OMT before the FED, so the OMT's own diagnostics come first;
    /// the files' diagnostics follow input order whichever file is the spine.
    /// </param>
    /// <returns>
    /// The merged document, not yet sealed: the loader seals it once its own diagnostics are added.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="fed"/> or <paramref name="omt"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fed"/> or <paramref name="omt"/> is not an HLA 1.3 document.</exception>
    public static FomDocument Merge(FomDocument fed, FomDocument omt, bool objectModelFirst = false) {
        Guard.NotNull(fed);
        Guard.NotNull(omt);
        RequireHla13(fed, nameof(fed));
        RequireHla13(omt, nameof(omt));

        var merged = FomCloner.CloneSpine(fed);
        var counts = new EnrichmentCounts();
        var pairedByName = new List<PairedByName>();
        var fedOnly = new List<Unmatched>();
        var omtOnly = new List<Unmatched>();

        MergeObjectClasses(merged, omt, counts, pairedByName, fedOnly, omtOnly);
        MergeInteractionClasses(merged, omt, counts, pairedByName, fedOnly, omtOnly);

        CopyTables(merged, omt);
        merged.Identification = MergeIdentification(merged.Identification, omt.Identification);

        // Both files' own findings still matter after the merge, so nothing is dropped; they keep
        // input order. The diagnostics are immutable, so the merged document shares them.
        merged.Diagnostics.AddRange(objectModelFirst ? omt.Diagnostics : fed.Diagnostics);
        merged.Diagnostics.AddRange(objectModelFirst ? fed.Diagnostics : omt.Diagnostics);

        Report(merged, counts, fed, omt, pairedByName, fedOnly, omtOnly);
        return merged;
    }

    private static void RequireHla13(FomDocument document, string parameterName) {
        if (document.Standard != FomStandard.Hla13) {
            throw new ArgumentException(
                $"Only HLA 1.3 documents can be merged here; '{Describe(document)}' is {document.Standard}.",
                parameterName);
        }
    }

    // ------------------------------------------------------------------- object classes

    /// <summary>
    /// Walks the merged (FED-shaped) class tree, enriching each class the OMT describes and recording
    /// both directions of mismatch.
    /// </summary>
    private static void MergeObjectClasses(
        FomDocument merged,
        FomDocument omt,
        EnrichmentCounts counts,
        List<PairedByName> pairedByName,
        List<Unmatched> fedOnly,
        List<Unmatched> omtOnly) {
        var matches = MatchClasses(merged.AllObjectClasses(), omt.AllObjectClasses(), "Object class", pairedByName);
        var matched = new HashSet<FomObjectClass>(matches.Values);

        // A FED class the OMT never described is still "accounted for" when it is the tree root, so
        // that ObjectRoot's absence from the OMT does not suppress the report on everything below it.
        var accounted = new HashSet<FomObjectClass>();

        foreach (var root in merged.ObjectClasses) {
            // Pre-order, so a parent is always decided before its children are examined.
            foreach (var fedClass in TreeWalk.PreOrder(root, node => node.Children)) {
                if (!matches.TryGetValue(fedClass, out var match)) {
                    if (fedClass.Parent is null) {
                        // The FED's ObjectRoot has no OMT counterpart by construction; not a mismatch.
                        accounted.Add(fedClass);
                        continue;
                    }

                    // Report a subtree once, at the topmost class that went missing.
                    if (accounted.Contains(fedClass.Parent)) {
                        fedOnly.Add(new Unmatched("Object class", fedClass.QualifiedName));
                    }

                    continue;
                }

                accounted.Add(fedClass);

                if (EnrichObjectClass(fedClass, match)) {
                    counts.Classes++;
                }

                MergeAttributes(fedClass, match, counts, fedOnly, omtOnly);
            }
        }

        foreach (var omtClass in omt.AllObjectClasses()) {
            if (matched.Contains(omtClass)) {
                continue;
            }

            if (omtClass.Parent is not null && !matched.Contains(omtClass.Parent)) {
                continue;
            }

            omtOnly.Add(new Unmatched("Object class", omtClass.QualifiedName));
        }
    }

    /// <summary>Matches attributes by name inside one already-matched class pair.</summary>
    private static void MergeAttributes(
        FomObjectClass fedClass, FomObjectClass omtClass, EnrichmentCounts counts, List<Unmatched> fedOnly, List<Unmatched> omtOnly) {
        var byName = NameIndex.FirstByName(omtClass.Attributes);
        var matched = new HashSet<FomAttribute>();

        foreach (var attribute in fedClass.Attributes) {
            if (byName.TryGetValue(attribute.Name, out var source)) {
                matched.Add(source);

                if (EnrichAttribute(attribute, source)) {
                    counts.Attributes++;
                }

                continue;
            }

            // The delete privilege is an RTI-supplied attribute; the OMT commonly omits it.
            if (IsPrivilegeToDelete(attribute.Name)) {
                continue;
            }

            fedOnly.Add(new Unmatched("Attribute", attribute.QualifiedName));
        }

        foreach (var source in omtClass.Attributes) {
            if (matched.Contains(source) || IsPrivilegeToDelete(source.Name)) {
                continue;
            }

            omtOnly.Add(new Unmatched("Attribute", source.QualifiedName));
        }
    }

    // -------------------------------------------------------------- interaction classes

    /// <summary>Walks the merged interaction tree; the mirror of <see cref="MergeObjectClasses"/>.</summary>
    private static void MergeInteractionClasses(
        FomDocument merged,
        FomDocument omt,
        EnrichmentCounts counts,
        List<PairedByName> pairedByName,
        List<Unmatched> fedOnly,
        List<Unmatched> omtOnly) {
        var matches = MatchClasses(merged.AllInteractionClasses(), omt.AllInteractionClasses(), "Interaction class", pairedByName);
        var matched = new HashSet<FomInteractionClass>(matches.Values);
        var accounted = new HashSet<FomInteractionClass>();

        foreach (var root in merged.InteractionClasses) {
            foreach (var fedClass in TreeWalk.PreOrder(root, node => node.Children)) {
                if (!matches.TryGetValue(fedClass, out var match)) {
                    if (fedClass.Parent is null) {
                        // InteractionRoot, the FED's own wrapper; the OMT has no counterpart for it.
                        accounted.Add(fedClass);
                        continue;
                    }

                    if (accounted.Contains(fedClass.Parent)) {
                        fedOnly.Add(new Unmatched("Interaction class", fedClass.QualifiedName));
                    }

                    continue;
                }

                accounted.Add(fedClass);

                if (EnrichInteractionClass(fedClass, match)) {
                    counts.Interactions++;
                }

                MergeParameters(fedClass, match, counts, fedOnly, omtOnly);
            }
        }

        foreach (var omtClass in omt.AllInteractionClasses()) {
            if (matched.Contains(omtClass)) {
                continue;
            }

            if (omtClass.Parent is not null && !matched.Contains(omtClass.Parent)) {
                continue;
            }

            omtOnly.Add(new Unmatched("Interaction class", omtClass.QualifiedName));
        }
    }

    /// <summary>Matches parameters by name inside one already-matched interaction pair.</summary>
    private static void MergeParameters(
        FomInteractionClass fedClass, FomInteractionClass omtClass, EnrichmentCounts counts, List<Unmatched> fedOnly, List<Unmatched> omtOnly) {
        var byName = NameIndex.FirstByName(omtClass.Parameters);
        var matched = new HashSet<FomParameter>();

        foreach (var parameter in fedClass.Parameters) {
            if (byName.TryGetValue(parameter.Name, out var source)) {
                matched.Add(source);

                if (EnrichParameter(parameter, source)) {
                    counts.Parameters++;
                }

                continue;
            }

            fedOnly.Add(new Unmatched("Parameter", parameter.QualifiedName));
        }

        foreach (var source in omtClass.Parameters) {
            if (matched.Contains(source)) {
                continue;
            }

            omtOnly.Add(new Unmatched("Parameter", source.QualifiedName));
        }
    }

    // ------------------------------------------------------------------------ matching

    /// <summary>Pairs each FED class with the OMT class that describes it; a FED class with none is left out.</summary>
    /// <remarks>
    /// The FED tree carries an <c>ObjectRoot</c> / <c>InteractionRoot</c> wrapper that the OMT does
    /// not have, so the qualified name minus its leading segment is tried first. Only when the whole
    /// tree has been paired by path does the class's own name count, and then only among the classes
    /// left over on both sides, and only when one class on each side carries it: matching the wrong
    /// class would silently give an attribute the wrong datatype, which is worse than leaving it untyped.
    /// </remarks>
    /// <param name="fedClasses">The FED's classes.</param>
    /// <param name="omtClasses">The OMT's classes.</param>
    /// <param name="kind">What a class is called in a diagnostic.</param>
    /// <param name="pairedByName">Receives the pairs made by the class's own name, in the FED's order.</param>
    private static Dictionary<T, T> MatchClasses<T>(
        IReadOnlyList<T> fedClasses, IReadOnlyList<T> omtClasses, string kind, List<PairedByName> pairedByName)
        where T : FomNode {
        var byPath = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var omtClass in omtClasses) {
            byPath.TryAdd(omtClass.QualifiedName, omtClass);
        }

        var matches = new Dictionary<T, T>();
        foreach (var fedClass in fedClasses) {
            var withoutRoot = StripRootSegment(fedClass.QualifiedName);
            if ((withoutRoot is not null && byPath.TryGetValue(withoutRoot, out var match))
                // Some tools do write the root wrapper into the OMT as well.
                || byPath.TryGetValue(fedClass.QualifiedName, out match)) {
                matches.Add(fedClass, match);
            }
        }

        var matched = new HashSet<T>(matches.Values);
        var omtLeftOver = OnlyOnesOfTheirName(omtClasses.Where(omtClass => !matched.Contains(omtClass)))
            .ToDictionary(omtClass => omtClass.Name, StringComparer.Ordinal);
        foreach (var fedClass in OnlyOnesOfTheirName(fedClasses.Where(fedClass => !matches.ContainsKey(fedClass))).ToList()) {
            if (omtLeftOver.TryGetValue(fedClass.Name, out var match)) {
                matches.Add(fedClass, match);
                var isManagement = HlaWellKnownNames.IsManagementPath(StripRootSegment(fedClass.QualifiedName) ?? fedClass.QualifiedName);
                pairedByName.Add(new PairedByName(kind, fedClass.QualifiedName, match.QualifiedName, isManagement));
            }
        }

        return matches;
    }

    /// <summary>The nodes whose name no other of <paramref name="nodes"/> carries, in their order.</summary>
    private static IEnumerable<T> OnlyOnesOfTheirName<T>(IEnumerable<T> nodes) where T : FomNode =>
        nodes.GroupBy(node => node.Name, StringComparer.Ordinal)
            .Where(sameName => sameName.Count() == 1)
            .Select(sameName => sameName.First());

    /// <summary>
    /// The qualified name with its first segment removed, or null when there is no segment to remove
    /// (the name is the FED root itself).
    /// </summary>
    private static string? StripRootSegment(string? qualifiedName) {
        if (StringChecks.IsNullOrEmpty(qualifiedName)) {
            return null;
        }

        var dot = qualifiedName.IndexOf('.');
        return dot < 0 || dot == qualifiedName.Length - 1 ? null : qualifiedName[(dot + 1)..];
    }

    /// <summary>True for either dialect's spelling of the RTI-supplied delete privilege.</summary>
    private static bool IsPrivilegeToDelete(string name) =>
        string.Equals(name, HlaWellKnownNames.Hla13PrivilegeToDelete, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, HlaWellKnownNames.PrivilegeToDelete, StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------------- enrichment

    /// <summary>
    /// Takes <paramref name="incoming"/> only when the FED left the property empty, so a value the
    /// RTI actually loads is never replaced by the documentation's opinion of it.
    /// </summary>
    /// <param name="current">The FED's value.</param>
    /// <param name="incoming">The companion file's value.</param>
    /// <param name="changed">Set to true when a value was taken; left alone otherwise.</param>
    private static string? Fill(string? current, string? incoming, ref bool changed) {
        if (!StringChecks.IsNullOrEmpty(current) || StringChecks.IsNullOrWhiteSpace(incoming)) {
            return current;
        }

        changed = true;
        return incoming;
    }

    /// <summary>Overlays the OMT's sharing and prose onto a FED object class.</summary>
    private static bool EnrichObjectClass(FomObjectClass target, FomObjectClass source) {
        var changed = false;
        target.Sharing = Fill(target.Sharing, source.Sharing, ref changed);
        target.Semantics = Fill(target.Semantics, source.Semantics, ref changed);
        target.Notes = Fill(target.Notes, source.Notes, ref changed);
        return changed;
    }

    /// <summary>
    /// Overlays the OMT attribute table onto a FED attribute. Transportation and order are listed
    /// here too, but the FED states them for every well-formed attribute, so they are only ever taken
    /// when the FED line was short of tokens. A routing space is optional there, so the OMT's is taken
    /// when the FED names none.
    /// </summary>
    private static bool EnrichAttribute(FomAttribute target, FomAttribute source) {
        var changed = false;
        target.DataType = Fill(target.DataType, source.DataType, ref changed);
        target.CardinalityText = Fill(target.CardinalityText, source.CardinalityText, ref changed);
        target.Units = Fill(target.Units, source.Units, ref changed);
        target.Resolution = Fill(target.Resolution, source.Resolution, ref changed);
        target.Accuracy = Fill(target.Accuracy, source.Accuracy, ref changed);
        target.AccuracyCondition = Fill(target.AccuracyCondition, source.AccuracyCondition, ref changed);
        target.UpdateType = Fill(target.UpdateType, source.UpdateType, ref changed);
        target.UpdateCondition = Fill(target.UpdateCondition, source.UpdateCondition, ref changed);
        target.Ownership = Fill(target.Ownership, source.Ownership, ref changed);
        target.Sharing = Fill(target.Sharing, source.Sharing, ref changed);
        target.Semantics = Fill(target.Semantics, source.Semantics, ref changed);
        target.Notes = Fill(target.Notes, source.Notes, ref changed);
        target.Transportation = Fill(target.Transportation, source.Transportation, ref changed);
        target.Order = Fill(target.Order, source.Order, ref changed);
        target.RoutingSpace = Fill(target.RoutingSpace, source.RoutingSpace, ref changed);
        return changed;
    }

    /// <summary>
    /// Overlays the OMT's sharing and prose onto a FED interaction class. Transportation, order and
    /// routing space are taken only when the FED left them undefined, because the FED is what the RTI obeys.
    /// </summary>
    private static bool EnrichInteractionClass(FomInteractionClass target, FomInteractionClass source) {
        var changed = false;
        target.Sharing = Fill(target.Sharing, source.Sharing, ref changed);
        target.Semantics = Fill(target.Semantics, source.Semantics, ref changed);
        target.Notes = Fill(target.Notes, source.Notes, ref changed);
        target.Transportation = Fill(target.Transportation, source.Transportation, ref changed);
        target.Order = Fill(target.Order, source.Order, ref changed);
        target.RoutingSpace = Fill(target.RoutingSpace, source.RoutingSpace, ref changed);
        return changed;
    }

    /// <summary>Overlays the OMT parameter table onto a FED parameter, which carries only a name.</summary>
    private static bool EnrichParameter(FomParameter target, FomParameter source) {
        var changed = false;
        target.DataType = Fill(target.DataType, source.DataType, ref changed);
        target.CardinalityText = Fill(target.CardinalityText, source.CardinalityText, ref changed);
        target.Units = Fill(target.Units, source.Units, ref changed);
        target.Resolution = Fill(target.Resolution, source.Resolution, ref changed);
        target.Accuracy = Fill(target.Accuracy, source.Accuracy, ref changed);
        target.AccuracyCondition = Fill(target.AccuracyCondition, source.AccuracyCondition, ref changed);
        target.Semantics = Fill(target.Semantics, source.Semantics, ref changed);
        target.Notes = Fill(target.Notes, source.Notes, ref changed);
        return changed;
    }

    // -------------------------------------------------------------- tables from the OMT

    /// <summary>
    /// Copies the tables a FED cannot express at all, and the rows it does not have of those it can.
    /// The first are not a merge — the FED has nothing to disagree with — so they are taken wholesale.
    /// Everything is deep-copied so the OMT keeps its own graph.
    /// </summary>
    private static void CopyTables(FomDocument merged, FomDocument omt) {
        var target = merged.DataTypes;
        var source = omt.DataTypes;

        foreach (var item in source.BasicDataRepresentations) {
            target.BasicDataRepresentations.Add(FomCloner.CloneBasic(item));
        }

        foreach (var item in source.SimpleDataTypes) {
            target.SimpleDataTypes.Add(FomCloner.CloneSimple(item));
        }

        foreach (var item in source.EnumeratedDataTypes) {
            target.EnumeratedDataTypes.Add(FomCloner.CloneEnumerated(item));
        }

        foreach (var item in source.ArrayDataTypes) {
            target.ArrayDataTypes.Add(FomCloner.CloneArray(item));
        }

        foreach (var item in source.FixedRecordDataTypes) {
            target.FixedRecordDataTypes.Add(FomCloner.CloneFixedRecord(item));
        }

        foreach (var item in source.VariantRecordDataTypes) {
            target.VariantRecordDataTypes.Add(FomCloner.CloneVariantRecord(item));
        }

        foreach (var note in omt.Notes) {
            // A FED has no notes, but guard anyway rather than duplicating one.
            if (merged.Notes.Any(existing =>
                    string.Equals(existing.Label, note.Label, StringComparison.Ordinal) &&
                    string.Equals(existing.Text, note.Text, StringComparison.Ordinal))) {
                continue;
            }

            merged.Notes.Add(FomCloner.CloneNote(note));
        }

        // A FED can hold routing spaces and its own win; the OMT adds those only it declares, so a
        // space an attribute took from it is defined in the merged document too.
        var spaces = new HashSet<string>(merged.RoutingSpaces.Select(space => space.Name), StringComparer.Ordinal);
        foreach (var space in omt.RoutingSpaces) {
            if (spaces.Add(space.Name)) {
                merged.RoutingSpaces.Add(FomCloner.CloneRoutingSpace(space));
            }
        }

        if (merged.Time.IsEmpty && !omt.Time.IsEmpty) {
            merged.Time = FomCloner.CloneTime(omt.Time);
        }
    }

    /// <summary>
    /// Folds the OMT's identification block onto the FED's. The FED knows only the federation name
    /// and the FED version, so the OMT's richer value is preferred wherever it has one.
    /// </summary>
    private static ModelIdentification MergeIdentification(ModelIdentification fed, ModelIdentification source) =>
        fed.With(target => FoldIdentification(target, source));

    /// <summary>Prefers each of the OMT's values over the FED's, adds its missing list entries and takes its references when it has any.</summary>
    private static void FoldIdentification(ModelIdentificationBuilder target, ModelIdentification source) {
        target.Name = Prefer(source.Name, target.Name);
        target.Type = Prefer(source.Type, target.Type);
        target.Version = Prefer(source.Version, target.Version);
        target.ModificationDate = Prefer(source.ModificationDate, target.ModificationDate);
        target.SecurityClassification = Prefer(source.SecurityClassification, target.SecurityClassification);
        target.ReleaseRestriction = Prefer(source.ReleaseRestriction, target.ReleaseRestriction);
        target.Purpose = Prefer(source.Purpose, target.Purpose);
        target.ApplicationDomain = Prefer(source.ApplicationDomain, target.ApplicationDomain);
        target.Description = Prefer(source.Description, target.Description);
        target.UseLimitation = Prefer(source.UseLimitation, target.UseLimitation);
        target.Other = Prefer(source.Other, target.Other);
        target.Glyph = Prefer(source.Glyph, target.Glyph);

        AddMissing(target.Keywords, source.Keywords);
        AddMissing(target.PointsOfContact, source.PointsOfContact);
        AddMissing(target.UseHistory, source.UseHistory);

        if (source.References.Count > 0) {
            target.References.Clear();
            foreach (var reference in source.References) {
                target.References.Add(reference);
            }
        }
    }

    private static string? Prefer(string? preferred, string? fallback) =>
        StringChecks.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

    private static void AddMissing(IList<string> target, IReadOnlyList<string> source) {
        foreach (var value in source) {
            if (!StringChecks.IsNullOrWhiteSpace(value) && !target.Contains(value, StringComparer.Ordinal)) {
                target.Add(value);
            }
        }
    }

    // ----------------------------------------------------------------------- reporting

    /// <summary>
    /// Records what the merge did, then the classes it paired by name alone, then one warning per
    /// element only one of the files declares: the FED's first, then the OMT's, each in the order the
    /// merge met them.
    /// </summary>
    private static void Report(
        FomDocument merged,
        EnrichmentCounts counts,
        FomDocument fed,
        FomDocument omt,
        List<PairedByName> pairedByName,
        List<Unmatched> fedOnly,
        List<Unmatched> omtOnly) {
        merged.Diagnostics.Add(FomDiagnostic.Create(
            FomDiagnosticCodes.PairMerged,
            DiagnosticSeverity.Info,
            $"Merged the HLA 1.3 pair '{Describe(fed)}' (structure) with '{Describe(omt)}' (meaning): " +
            $"{counts.Classes} object class(es), {counts.Attributes} attribute(s), " +
            $"{counts.Interactions} interaction class(es) and {counts.Parameters} parameter(s) " +
            $"took values from the OMT; {merged.DataTypes.AllDataTypes().Count} datatype(s) and {merged.Notes.Count} note(s) were copied across."));

        foreach (var pair in pairedByName) {
            merged.Diagnostics.Add(FomDiagnostic.Create(
                FomDiagnosticCodes.PairMatchedByName,
                pair.IsManagement ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning,
                $"{pair.Kind} '{pair.FedName}' of '{Describe(fed)}' was paired with '{pair.OmtName}' of '{Describe(omt)}' " +
                "by its own name alone: the two files place it differently, so what it took from there is a guess.",
                sourceFile: fed.SourcePath,
                subject: pair.FedName,
                relatedElements: new[] { pair.OmtName }));
        }

        foreach (var element in fedOnly) {
            merged.Diagnostics.Add(Mismatch(
                element,
                fed,
                omt,
                $"{element.Kind} '{element.QualifiedName}' is declared by '{Describe(fed)}' but not described by '{Describe(omt)}'; " +
                "it keeps its structure but stays untyped and undocumented."));
        }

        foreach (var element in omtOnly) {
            merged.Diagnostics.Add(Mismatch(
                element,
                omt,
                fed,
                $"{element.Kind} '{element.QualifiedName}' is described by '{Describe(omt)}' but does not exist in '{Describe(fed)}'. " +
                "The two files are meant to describe the same federation, so they have drifted apart."));
        }
    }

    /// <summary>
    /// The warning for one element <paramref name="declaredBy"/> declares and <paramref name="missingFrom"/>
    /// does not: placed in the declaring file, with the other file as its related element.
    /// </summary>
    private static FomDiagnostic Mismatch(Unmatched element, FomDocument declaredBy, FomDocument missingFrom, string message) =>
        FomDiagnostic.Create(
            FomDiagnosticCodes.PairMismatch,
            DiagnosticSeverity.Warning,
            message,
            sourceFile: declaredBy.SourcePath,
            subject: element.QualifiedName,
            relatedElements: new[] { missingFrom.SourcePath ?? Describe(missingFrom) });

    /// <summary>Names a document for a diagnostic: its file name, else its model name.</summary>
    private static string Describe(FomDocument document) {
        if (!StringChecks.IsNullOrWhiteSpace(document.SourcePath)) {
            var fileName = PathText.FileNameOf(document.SourcePath);
            if (!StringChecks.IsNullOrWhiteSpace(fileName)) {
                return fileName;
            }
        }

        return StringChecks.IsNullOrWhiteSpace(document.Identification.Name)
            ? "(unnamed document)"
            : document.Identification.Name!;
    }

    /// <summary>How many elements of each kind took a value from the OMT, for the merge summary.</summary>
    private sealed class EnrichmentCounts {
        public int Classes { get; set; }

        public int Attributes { get; set; }

        public int Interactions { get; set; }

        public int Parameters { get; set; }
    }

    /// <summary>A FED class and the OMT class paired with it by their own name: their kind, for the message, qualified names, and whether it is of the management object model.</summary>
    private readonly struct PairedByName {
        public PairedByName(string kind, string fedName, string omtName, bool isManagement) {
            Kind = kind;
            FedName = fedName;
            OmtName = omtName;
            IsManagement = isManagement;
        }

        public string Kind { get; }

        public string FedName { get; }

        public string OmtName { get; }

        public bool IsManagement { get; }
    }

    /// <summary>An element only one file of the pair declares: its kind, for the message, and its qualified name.</summary>
    private readonly struct Unmatched {
        public Unmatched(string kind, string qualifiedName) {
            Kind = kind;
            QualifiedName = qualifiedName;
        }

        public string Kind { get; }

        public string QualifiedName { get; }
    }
}
