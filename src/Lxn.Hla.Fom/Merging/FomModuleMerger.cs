using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Merging;

/// <summary>
/// Combines a set of IEEE 1516-2010 FOM modules into the one document a federation would actually
/// run — the effective FDD the RTI builds at <c>createFederationExecution</c>.
/// </summary>
/// <remarks>
/// <para>
/// A FOM module carries only what it adds. One that extends RPR declares <c>Aircraft</c> as a bare
/// name with no attributes, because its real definition lives in RPR-Physical; the empty class exists
/// only to hang the module's own subclass off the right branch. Read on its own such a module is not
/// a small FOM, it is a misleading one: many of its classes look empty, and comparing it against a
/// complete FOM reports the missing modules' attributes as deletions somebody made.
/// </para>
/// <para>
/// This is a different operation from <see cref="Hla13FomMerger"/> and shares nothing but the deep-copy
/// helpers. That one reconciles two views of a single model — an HLA 1.3 FED's structure with its
/// OMT's meaning — where both sides describe the same elements and the question is which file to
/// believe. This one is strictly additive over N documents that describe different elements, and
/// the interesting case is not disagreement but extension.
/// </para>
/// <para>
/// Modules are supplied in dependency order, bases first. Where two modules do describe the same
/// element the earlier one wins every property it filled in, and a later module contradicting it —
/// the same attribute under a different datatype, the same datatype name defined differently, or
/// the same note label with different text — is reported as a conflict rather than silently
/// overwritten. Nothing is guessed: an unstated property stays unstated. Classes and
/// members are matched by name ordinally; datatypes ignoring case, as every datatype lookup does,
/// so a spelling that differs only in case is a conflict too.
/// <see cref="FomModuleMergeStrictness.Ieee1516Strict"/> additionally holds classes to the
/// IEEE 1516-2010 rule that a class defined by several modules is identical.
/// </para>
/// <para>
/// Each conflict is one <see cref="FomDiagnosticCodes.ModuleMergeConflict"/> warning (one
/// <see cref="FomDiagnosticCodes.StrictMergeViolation"/> error when the strict rule is broken) whose
/// subject is the element's qualified name and whose related elements are the modules involved, in
/// load order. A module is named by its file path, else its model name, else its position.
/// </para>
/// <para>
/// Nothing the caller passed in is mutated. The union is built from deep copies, so every input
/// remains exactly as it was parsed.
/// </para>
/// </remarks>
internal static class FomModuleMerger {
    /// <summary>
    /// Merges modules into one document, leniently: see <see cref="FomModuleMergeStrictness.Lenient"/>.
    /// </summary>
    /// <param name="modules">
    /// The modules, in dependency order — bases first, the most derived module last. At least
    /// one is required.
    /// </param>
    /// <returns>The union, not yet sealed: the loader seals it once its own diagnostics are added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modules"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modules"/> is empty, contains a null, or contains a document that is not an
    /// IEEE 1516 module.
    /// </exception>
    public static FomDocument Merge(IReadOnlyList<FomDocument> modules) =>
        Merge(modules, new FomModuleMergeOptions());

    /// <summary>Merges modules into one document.</summary>
    /// <param name="modules">
    /// The modules, in dependency order — bases first, the most derived module last. At least
    /// one is required.
    /// </param>
    /// <param name="options">How strictly a class that several modules define is checked.</param>
    /// <returns>The union, not yet sealed: the loader seals it once its own diagnostics are added.</returns>
    /// <remarks>
    /// The merged document carries every module's diagnostics, then one warning per conflict (an
    /// error for a class or member that breaks <see cref="FomModuleMergeStrictness.Ieee1516Strict"/>),
    /// then a warning when the modules follow different IEEE 1516 revisions.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="modules"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modules"/> is empty, contains a null, or contains a document that is not an
    /// IEEE 1516 module; or <paramref name="options"/> has an undefined strictness.
    /// </exception>
    public static FomDocument Merge(IReadOnlyList<FomDocument> modules, FomModuleMergeOptions options) {
        Guard.NotNull(modules);
        Guard.NotNull(options);

        if (modules.Count == 0) {
            throw new ArgumentException("At least one module is required.", nameof(modules));
        }

        if (modules.Any(m => m is null)) {
            throw new ArgumentException("Modules cannot contain a null document.", nameof(modules));
        }

        var labels = LabelsOf(modules);

        for (var i = 0; i < modules.Count; i++) {
            if (!IsIeee1516(modules[i].Standard)) {
                throw new ArgumentException(
                    $"Only IEEE 1516 modules can be merged; '{labels[i]}' is {modules[i].Standard}.",
                    nameof(modules));
            }
        }

        if (options.Strictness is not (FomModuleMergeStrictness.Lenient or FomModuleMergeStrictness.Ieee1516Strict)) {
            throw new ArgumentException($"Undefined strictness {options.Strictness}.", nameof(options));
        }

        var paths = PathsOf(modules, labels);
        var run = new Run(options.Strictness == FomModuleMergeStrictness.Ieee1516Strict, labels, paths);

        for (var i = 0; i < modules.Count; i++) {
            run.Absorb(modules[i], i);
        }

        // Identity comes from the last module — the one being loaded. Everything before it is a
        // dependency that was pulled in to complete the picture, and naming the union after a base
        // would give every FOM built on that base the same name.
        var last = modules[^1];
        // An identification is immutable, so the union shares it.
        run.Document.Identification = last.Identification;
        run.Document.Standard = last.Standard;
        run.Document.SourcePath = last.SourcePath;
        run.Document.SourceNamespace = last.SourceNamespace;

        run.ReportConflicts();
        ReportMixedRevisions(run.Document, modules, paths);
        return run.Document;
    }

    private static bool IsIeee1516(FomStandard standard) =>
        standard is FomStandard.Ieee1516_2000 or FomStandard.Ieee1516_2010 or FomStandard.Ieee1516_2025;

    /// <summary>
    /// Names every module for the conflicts, see <see cref="LabelOf"/>. Where two modules would get
    /// the same name — the same file name in two folders, say — each of them also gets its 1-based
    /// position, e.g. <c>Base.xml (module 2)</c>, so a conflict never names a module ambiguously.
    /// </summary>
    private static string[] LabelsOf(IReadOnlyList<FomDocument> modules) {
        var labels = new string[modules.Count];
        for (var i = 0; i < modules.Count; i++) {
            labels[i] = LabelOf(modules[i], i + 1);
        }

        var collisions = new HashSet<string>(
            labels.GroupBy(label => label, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key),
            StringComparer.Ordinal);

        for (var i = 0; i < labels.Length; i++) {
            if (collisions.Contains(labels[i])) {
                labels[i] += " (module " + (i + 1).ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        return labels;
    }

    /// <summary>
    /// Names each module in the related elements of a merge diagnostic: its file path, or the label
    /// <see cref="LabelsOf"/> gave it when it was not read from a file.
    /// </summary>
    private static string[] PathsOf(IReadOnlyList<FomDocument> modules, string[] labels) {
        var paths = new string[modules.Count];
        for (var i = 0; i < modules.Count; i++) {
            paths[i] = StringChecks.IsNullOrWhiteSpace(modules[i].SourcePath) ? labels[i] : modules[i].SourcePath!;
        }

        return paths;
    }

    /// <summary>
    /// Names a module in a conflict message: its file name, else its model name, else its 1-based
    /// position in the list the caller gave.
    /// </summary>
    private static string LabelOf(FomDocument module, int position) {
        var fileName = PathText.FileNameOf(module.SourcePath);
        if (!StringChecks.IsNullOrWhiteSpace(fileName)) {
            return fileName;
        }

        return StringChecks.IsNullOrWhiteSpace(module.Identification.Name)
            ? "module " + position.ToString(CultureInfo.InvariantCulture)
            : module.Identification.Name.Trim();
    }

    /// <summary>
    /// Warns when the modules follow different IEEE 1516 revisions. The union is still built, but
    /// it carries the last module's label, which does not describe the others.
    /// </summary>
    private static void ReportMixedRevisions(FomDocument merged, IReadOnlyList<FomDocument> modules, IReadOnlyList<string> paths) {
        var revisions = modules.Select(module => module.Standard).Distinct().ToList();
        if (revisions.Count > 1) {
            merged.Diagnostics.Add(FomDiagnostic.Create(
                FomDiagnosticCodes.MixedRevisions,
                DiagnosticSeverity.Warning,
                $"The modules follow different IEEE 1516 revisions ({string.Join(", ", revisions)}); the result is labelled {merged.Standard}, after the last module.",
                relatedElements: paths));
        }
    }

    /// <summary>One merge in progress. Holds the union and the indexes that keep it O(n).</summary>
    private sealed class Run {
        // Qualified name is the identity of a class across modules: an extension's Aircraft and
        // RPR-Physical's Aircraft are the same class precisely because the path matches, which is
        // the whole mechanism by which a module attaches to its base.
        private readonly Dictionary<string, FomObjectClass> _objects = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FomInteractionClass> _interactions = new(StringComparer.Ordinal);

        // The first definition of each class that is not scaffolding, as that module stated it,
        // without children, and the module that stated it. Strict mode holds every later definition
        // to this rather than to the union, which earlier modules — scaffolding among them — may
        // already have filled in.
        private readonly Dictionary<string, Definition<FomObjectClass>> _objectDefinitions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Definition<FomInteractionClass>> _interactionDefinitions = new(StringComparer.Ordinal);

        /// <summary>
        /// Each datatype name in the union, with its kept definition and the module it came from.
        /// Names match ignoring case, as every datatype lookup does, so <c>Metres</c> and
        /// <c>metres</c> are one datatype and the later spelling is a restatement.
        /// </summary>
        private readonly Dictionary<string, DataTypeOrigin> _dataTypes = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each note label in the union, with its kept note and the module it came from.</summary>
        private readonly Dictionary<string, Definition<FomNote>> _notes = new(StringComparer.Ordinal);

        /// <summary>
        /// The module each attribute and parameter of the union took its datatype from, so a
        /// conflict can name both modules.
        /// </summary>
        private readonly Dictionary<FomNode, int> _memberDataTypeModules = new(ReferenceEqualityComparer.Instance);

        /// <summary>Every conflict, in the order found; added to the union after every module's own diagnostics.</summary>
        private readonly List<FomDiagnostic> _conflicts = new();

        private readonly bool _strict;

        /// <summary>Each module's name for messages.</summary>
        private readonly string[] _labels;

        /// <summary>Each module's name in related elements: its file path, else its label.</summary>
        private readonly string[] _paths;

        private int _moduleIndex;

        public Run(bool strict, string[] labels, string[] paths) {
            _strict = strict;
            _labels = labels;
            _paths = paths;
        }

        public FomDocument Document { get; } = new();

        public void Absorb(FomDocument module, int index) {
            _moduleIndex = index;

            foreach (var root in module.ObjectClasses) {
                AbsorbObjectClass(root, parent: null);
            }

            foreach (var root in module.InteractionClasses) {
                AbsorbInteractionClass(root, parent: null);
            }

            AbsorbDataTypes(module);
            AbsorbTables(module);

            // Diagnostics are immutable, so the union shares them.
            Document.Diagnostics.AddRange(module.Diagnostics);
        }

        /// <summary>Adds the conflicts to the union, one diagnostic each, after every module's own diagnostics.</summary>
        public void ReportConflicts() => Document.Diagnostics.AddRange(_conflicts);

        // ---- object classes -------------------------------------------------------------------

        private void AbsorbObjectClass(FomObjectClass source, FomObjectClass? parent) {
            if (!_objects.TryGetValue(source.QualifiedName, out var target)) {
                // New to the union. Cloned without its children, which are absorbed individually
                // below so that each one is indexed and can be extended by a later module in turn.
                target = CloneWithoutChildren(source, parent);
                TrackMemberDataTypes(target.Attributes);
                if (parent is null) {
                    Document.ObjectClasses.Add(target);
                } else {
                    parent.Children.Add(target);
                }

                _objects[source.QualifiedName] = target;
            } else {
                // Already present. This is the scaffolding case in reverse and the common one: a
                // base module defined the class, and the module now being absorbed either restates
                // it as a bare name or genuinely adds to it.
                if (_strict && source.Attributes.Count > 0
                    && _objectDefinitions.TryGetValue(source.QualifiedName, out var definition)) {
                    ReportStrict("Object class", target.QualifiedName, definition.Module,
                        FomDefinitionDifferences.OfObjectClasses(definition.Node, source));
                }

                FillClass(target, source);
                MergeAttributes(target, source);
            }

            KeepFirstDefinition(source);

            foreach (var child in source.Children) {
                AbsorbObjectClass(child, target);
            }
        }

        /// <summary>
        /// Remembers <paramref name="source"/> as the definition strict mode compares later modules
        /// with, if it is the first one that is not scaffolding. The root is never remembered: every
        /// module restates <c>HLAobjectRoot</c>, often with only part of its one attribute, and the
        /// standard fixes what it is.
        /// </summary>
        private void KeepFirstDefinition(FomObjectClass source) {
            if (_strict && source.Attributes.Count > 0
                && !IsRoot(source.QualifiedName, HlaWellKnownNames.ObjectRoot)
                && !_objectDefinitions.ContainsKey(source.QualifiedName)) {
                _objectDefinitions[source.QualifiedName] = new Definition<FomObjectClass>(CloneWithoutChildren(source, parent: null), _moduleIndex);
            }
        }

        private static FomObjectClass CloneWithoutChildren(FomObjectClass source, FomObjectClass? parent) {
            var clone = new FomObjectClass {
                Name = source.Name,
                QualifiedName = source.QualifiedName,
                Semantics = source.Semantics,
                Notes = source.Notes,
                Sharing = source.Sharing,
                Parent = parent,
            };

            foreach (var attribute in source.Attributes) {
                clone.Attributes.Add(FomCloner.CloneAttribute(attribute));
            }

            return clone;
        }

        private static void FillClass(FomObjectClass target, FomObjectClass source) {
            target.Sharing ??= source.Sharing;
            target.Semantics ??= source.Semantics;
            target.Notes ??= source.Notes;
        }

        private void MergeAttributes(FomObjectClass target, FomObjectClass source) {
            var byName = NameIndex.FirstByName(target.Attributes);

            foreach (var attribute in source.Attributes) {
                if (byName.TryGetValue(attribute.Name, out var existing)) {
                    // Redeclaring an attribute is legal — a module may restate one it inherits — but
                    // giving it a different datatype is not: the two modules disagree about what is
                    // on the wire, and merging them would produce a document neither author wrote.
                    if (Differs(existing.DataType, attribute.DataType)) {
                        ReportMember("Attribute", target.QualifiedName, existing, attribute.DataType!,
                            isRoot: IsRoot(target.QualifiedName, HlaWellKnownNames.ObjectRoot));
                    }

                    TrackFilledDataType(existing, attribute.DataType);
                    FillAttribute(existing, attribute);
                    continue;
                }

                var copy = FomCloner.CloneAttribute(attribute);
                TrackMemberDataTypes(new[] { copy });
                target.Attributes.Add(copy);
            }
        }

        private static void FillAttribute(FomAttribute target, FomAttribute source) {
            target.DataType ??= source.DataType;
            target.UpdateType ??= source.UpdateType;
            target.UpdateCondition ??= source.UpdateCondition;
            target.Ownership ??= source.Ownership;
            target.Sharing ??= source.Sharing;
            target.Transportation ??= source.Transportation;
            target.Order ??= source.Order;
            target.RoutingSpace ??= source.RoutingSpace;
            target.CardinalityText ??= source.CardinalityText;
            target.Units ??= source.Units;
            target.Resolution ??= source.Resolution;
            target.Accuracy ??= source.Accuracy;
            target.AccuracyCondition ??= source.AccuracyCondition;
            target.Semantics ??= source.Semantics;
            target.Notes ??= source.Notes;

            AddMissingDimensions(target.Dimensions, source.Dimensions);
        }

        /// <summary>Adds the dimensions <paramref name="target"/> lacks. A placeholder (<c>NA</c>) never stands beside a real one.</summary>
        private static void AddMissingDimensions(FomReadOnlyList<string> target, IReadOnlyList<string> source) {
            var known = new HashSet<string>(target, StringComparer.Ordinal);
            foreach (var dimension in source) {
                if (StandardDataTypes.IsNotApplicable(dimension)) {
                    if (target.Count > 0) {
                        continue;
                    }
                } else if (target.Count == 1 && StandardDataTypes.IsNotApplicable(target[0])) {
                    target.RemoveAt(0);
                }

                if (known.Add(dimension)) {
                    target.Add(dimension);
                }
            }
        }

        // ---- interaction classes --------------------------------------------------------------

        private void AbsorbInteractionClass(FomInteractionClass source, FomInteractionClass? parent) {
            if (!_interactions.TryGetValue(source.QualifiedName, out var target)) {
                target = CloneWithoutChildren(source, parent);
                TrackMemberDataTypes(target.Parameters);
                if (parent is null) {
                    Document.InteractionClasses.Add(target);
                } else {
                    parent.Children.Add(target);
                }

                _interactions[source.QualifiedName] = target;
            } else {
                // Scaffolding for an interaction is the same idea: no parameters of its own.
                if (_strict && source.Parameters.Count > 0
                    && _interactionDefinitions.TryGetValue(source.QualifiedName, out var definition)) {
                    ReportStrict("Interaction class", target.QualifiedName, definition.Module,
                        FomDefinitionDifferences.OfInteractionClasses(definition.Node, source));
                }

                target.Sharing ??= source.Sharing;
                target.Transportation ??= source.Transportation;
                target.Order ??= source.Order;
                target.RoutingSpace ??= source.RoutingSpace;
                target.Semantics ??= source.Semantics;
                target.Notes ??= source.Notes;
                AddMissingDimensions(target.Dimensions, source.Dimensions);

                MergeParameters(target, source);
            }

            KeepFirstDefinition(source);

            foreach (var child in source.Children) {
                AbsorbInteractionClass(child, target);
            }
        }

        /// <summary>The interaction counterpart of <see cref="KeepFirstDefinition(FomObjectClass)"/>.</summary>
        private void KeepFirstDefinition(FomInteractionClass source) {
            if (_strict && source.Parameters.Count > 0
                && !IsRoot(source.QualifiedName, HlaWellKnownNames.InteractionRoot)
                && !_interactionDefinitions.ContainsKey(source.QualifiedName)) {
                _interactionDefinitions[source.QualifiedName] = new Definition<FomInteractionClass>(CloneWithoutChildren(source, parent: null), _moduleIndex);
            }
        }

        private static FomInteractionClass CloneWithoutChildren(FomInteractionClass source, FomInteractionClass? parent) {
            var clone = new FomInteractionClass {
                Name = source.Name,
                QualifiedName = source.QualifiedName,
                Semantics = source.Semantics,
                Notes = source.Notes,
                Sharing = source.Sharing,
                Transportation = source.Transportation,
                Order = source.Order,
                RoutingSpace = source.RoutingSpace,
                Parent = parent,
            };

            clone.Dimensions.AddRange(source.Dimensions);

            foreach (var parameter in source.Parameters) {
                clone.Parameters.Add(FomCloner.CloneParameter(parameter));
            }

            return clone;
        }

        private void MergeParameters(FomInteractionClass target, FomInteractionClass source) {
            var byName = NameIndex.FirstByName(target.Parameters);

            foreach (var parameter in source.Parameters) {
                if (byName.TryGetValue(parameter.Name, out var existing)) {
                    if (Differs(existing.DataType, parameter.DataType)) {
                        ReportMember("Parameter", target.QualifiedName, existing, parameter.DataType!,
                            isRoot: IsRoot(target.QualifiedName, HlaWellKnownNames.InteractionRoot));
                    }

                    TrackFilledDataType(existing, parameter.DataType);
                    existing.DataType ??= parameter.DataType;
                    existing.Semantics ??= parameter.Semantics;
                    existing.Notes ??= parameter.Notes;
                    existing.CardinalityText ??= parameter.CardinalityText;
                    existing.Units ??= parameter.Units;
                    existing.Resolution ??= parameter.Resolution;
                    existing.Accuracy ??= parameter.Accuracy;
                    existing.AccuracyCondition ??= parameter.AccuracyCondition;
                    continue;
                }

                var copy = FomCloner.CloneParameter(parameter);
                TrackMemberDataTypes(new[] { copy });
                target.Parameters.Add(copy);
            }
        }

        // ---- datatypes and the remaining tables -------------------------------------------------

        private void AbsorbDataTypes(FomDocument module) {
            var t = module.DataTypes;
            var into = Document.DataTypes;

            Take(t.BasicDataRepresentations, into.BasicDataRepresentations, FomCloner.CloneBasic);
            Take(t.SimpleDataTypes, into.SimpleDataTypes, FomCloner.CloneSimple);
            Take(t.EnumeratedDataTypes, into.EnumeratedDataTypes, FomCloner.CloneEnumerated);
            Take(t.ArrayDataTypes, into.ArrayDataTypes, FomCloner.CloneArray);
            Take(t.FixedRecordDataTypes, into.FixedRecordDataTypes, FomCloner.CloneFixedRecord);
            Take(t.VariantRecordDataTypes, into.VariantRecordDataTypes, FomCloner.CloneVariantRecord);
        }

        /// <summary>
        /// Copies the definitions this module introduces, keyed on name across every datatype table
        /// at once — the OMT namespace for types is flat, so a name taken by a record is taken for
        /// an enumeration too.
        /// </summary>
        private void Take<T>(IReadOnlyList<T> source, FomReadOnlyList<T> target, Func<T, T> clone) where T : FomNode {
            foreach (var item in source) {
                if (_dataTypes.TryGetValue(item.Name, out var earlier)) {
                    // Already defined by an earlier module. Two modules defining the same type is
                    // normal — a module often restates what it borrows — and only worth reporting
                    // when the two definitions differ. A name repeated within one module, exactly or
                    // differing only in case, is that module's own problem, not a conflict between
                    // modules. The first one is kept either way.
                    if (earlier.ModuleIndex != _moduleIndex) {
                        ReportDataTypeDifference(earlier, item);
                    }

                    continue;
                }

                var copy = clone(item);
                target.Add(copy);
                _dataTypes[item.Name] = new DataTypeOrigin(copy, _moduleIndex);
            }
        }

        /// <summary>
        /// Reports a later definition that clashes with the kept one. The subject is the kept
        /// definition's spelling, as that is the name the merged document carries; a later spelling
        /// that differs only in case is named in the message.
        /// </summary>
        private void ReportDataTypeDifference(DataTypeOrigin earlier, FomNode later) {
            var keptName = earlier.Definition.Name;
            var earlierTable = FomDefinitionDifferences.TableOf(earlier.Definition);
            var laterTable = FomDefinitionDifferences.TableOf(later);

            if (earlier.Definition.GetType() != later.GetType()) {
                var laterSpelling = string.Equals(keptName, later.Name, StringComparison.Ordinal) ? "" : $" as '{later.Name}'";
                Report(DiagnosticSeverity.Warning, FomDiagnosticCodes.ModuleMergeConflict, keptName, earlier.ModuleIndex,
                    $"Datatype '{keptName}' is defined in the {earlierTable} table by '{_labels[earlier.ModuleIndex]}' " +
                    $"and in the {laterTable} table by '{_labels[_moduleIndex]}'{laterSpelling}; the first is kept.");
                return;
            }

            var differences = FomDefinitionDifferences.OfDataTypes(earlier.Definition, later);
            if (differences.Count > 0) {
                Report(DiagnosticSeverity.Warning, FomDiagnosticCodes.ModuleMergeConflict, keptName, earlier.ModuleIndex,
                    $"Datatype '{keptName}' ({laterTable}) is defined differently by '{_labels[earlier.ModuleIndex]}' " +
                    $"and '{_labels[_moduleIndex]}': {string.Join("; ", differences)}; the first is kept.");
            }
        }

        private void AbsorbTables(FomDocument module) {
            Union(module.Dimensions, Document.Dimensions, FomCloner.CloneDimension);
            Union(module.Transportations, Document.Transportations, FomCloner.CloneTransportation);
            Union(module.Synchronizations, Document.Synchronizations, FomCloner.CloneSynchronization);
            Union(module.UpdateRates, Document.UpdateRates, FomCloner.CloneUpdateRate);
            Union(module.Switches, Document.Switches, FomCloner.CloneSwitch);
            Union(module.Tags, Document.Tags, FomCloner.CloneTag);
            Union(module.RoutingSpaces, Document.RoutingSpaces, FomCloner.CloneRoutingSpace);
            AbsorbNotes(module);

            // The time representation is a property of the federation, not of a module, so the first
            // module to state one settles it.
            if (Document.Time.IsEmpty) {
                Document.Time = FomCloner.CloneTime(module.Time);
            }
        }

        /// <summary>
        /// Adds by name a copy of whatever the union does not have yet. These tables are flat lists
        /// of named rows with no structure to reconcile, so first-writer-wins needs no more than this.
        /// </summary>
        private static void Union<T>(IReadOnlyList<T> source, FomReadOnlyList<T> target, Func<T, T> clone) where T : FomNode {
            var seen = new HashSet<string>(target.Select(x => x.Name), StringComparer.Ordinal);

            foreach (var item in source) {
                if (seen.Add(item.Name)) {
                    target.Add(clone(item));
                }
            }
        }

        /// <summary>
        /// Adds the notes whose label the union does not have yet, and reports a label an earlier
        /// module gave different text. A label repeated within one module is that module's own
        /// problem, not a conflict between modules. The first note is kept either way.
        /// </summary>
        private void AbsorbNotes(FomDocument module) {
            foreach (var note in module.Notes) {
                if (!_notes.TryGetValue(note.Name, out var earlier)) {
                    var copy = FomCloner.CloneNote(note);
                    Document.Notes.Add(copy);
                    _notes[note.Name] = new Definition<FomNote>(copy, _moduleIndex);
                } else if (earlier.Module != _moduleIndex && Differs(earlier.Node.Text, note.Text)) {
                    Report(DiagnosticSeverity.Warning, FomDiagnosticCodes.ModuleMergeConflict, note.Name, earlier.Module,
                        $"Note '{note.Name}' has text '{earlier.Node.Text}' in '{_labels[earlier.Module]}' " +
                        $"but '{note.Text}' in '{_labels[_moduleIndex]}'; the first is kept.");
                }
            }
        }

        // ---- conflicts ---------------------------------------------------------------------------

        private static bool Differs(string? a, string? b) =>
            !StringChecks.IsNullOrWhiteSpace(a) && !StringChecks.IsNullOrWhiteSpace(b)
            && !string.Equals(a, b, StringComparison.Ordinal);

        private static bool IsRoot(string qualifiedName, string root) =>
            string.Equals(qualifiedName, root, StringComparison.Ordinal);

        /// <summary>
        /// Records the module that supplied the datatype of each member just copied into the union.
        /// </summary>
        private void TrackMemberDataTypes(IEnumerable<FomNode> members) {
            foreach (var member in members) {
                _memberDataTypeModules[member] = _moduleIndex;
            }
        }

        /// <summary>
        /// Records this module as the one that supplied <paramref name="member"/>'s datatype when the
        /// union had none yet and the module now fills one in.
        /// </summary>
        private void TrackFilledDataType(FomNode member, string? incoming) {
            var current = member is FomAttribute attribute ? attribute.DataType : ((FomParameter)member).DataType;
            if (current is null && incoming is not null) {
                _memberDataTypeModules[member] = _moduleIndex;
            }
        }

        /// <summary>
        /// Records a conflict between the module now being absorbed and the earlier module
        /// <paramref name="earlierModule"/>: its subject is the element, its related elements the
        /// two modules in load order.
        /// </summary>
        private void Report(DiagnosticSeverity severity, string code, string qualifiedName, int earlierModule, string message) {
            var modules = earlierModule == _moduleIndex
                ? new[] { _paths[_moduleIndex] }
                : new[] { _paths[earlierModule], _paths[_moduleIndex] };
            _conflicts.Add(FomDiagnostic.Create(code, severity, message, subject: qualifiedName, relatedElements: modules));
        }

        /// <summary>
        /// Records an attribute or parameter given two datatypes. Strict mode makes it an error, as it
        /// breaks the module-merge rule just as a class difference does — and the class's own conflict
        /// leaves it out, so it is counted once. On a class root it stays a warning, as the roots are
        /// exempt from that rule.
        /// </summary>
        private void ReportMember(string kind, string classQualifiedName, FomNode existing, string laterDataType, bool isRoot) {
            var earlierModule = _memberDataTypeModules.TryGetValue(existing, out var module) ? module : _moduleIndex;
            var earlierDataType = existing is FomAttribute attribute ? attribute.DataType : ((FomParameter)existing).DataType;
            var qualifiedName = $"{classQualifiedName}.{existing.Name}";
            var strictError = _strict && !isRoot;

            Report(
                strictError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                strictError ? FomDiagnosticCodes.StrictMergeViolation : FomDiagnosticCodes.ModuleMergeConflict,
                qualifiedName,
                earlierModule,
                $"{kind} '{qualifiedName}' has datatype '{earlierDataType}' in '{_labels[earlierModule]}' " +
                $"but '{laterDataType}' in '{_labels[_moduleIndex]}'; the first is kept.");
        }

        /// <summary>
        /// Records a class that breaks the IEEE 1516 module-merge rule: defined by more than one
        /// module, not scaffolding in any of them, and not identical.
        /// </summary>
        private void ReportStrict(string kind, string qualifiedName, int earlierModule, List<string> differences) {
            if (differences.Count == 0) {
                return;
            }

            Report(
                DiagnosticSeverity.Error,
                FomDiagnosticCodes.StrictMergeViolation,
                qualifiedName,
                earlierModule,
                $"{kind} '{qualifiedName}' in '{_labels[_moduleIndex]}' is defined differently from its definition in " +
                $"'{_labels[earlierModule]}', which the IEEE 1516 module-merge rule does not allow unless one of them " +
                "is scaffolding: " + string.Join("; ", differences));
        }

        /// <summary>A class definition kept for the strict rule or a note kept in the union, and the module that stated it.</summary>
        private sealed class Definition<T> {
            public Definition(T node, int module) {
                Node = node;
                Module = module;
            }

            public T Node { get; }

            /// <summary>The module's 0-based position in the list being merged.</summary>
            public int Module { get; }
        }

        /// <summary>A datatype definition kept in the union, and the module that supplied it.</summary>
        private sealed class DataTypeOrigin {
            public DataTypeOrigin(FomNode definition, int moduleIndex) {
                Definition = definition;
                ModuleIndex = moduleIndex;
            }

            public FomNode Definition { get; }

            /// <summary>The module's 0-based position in the list being merged.</summary>
            public int ModuleIndex { get; }
        }
    }
}
