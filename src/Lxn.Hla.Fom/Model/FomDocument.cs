using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// A single FOM/FED file, normalised into one shape regardless of which
/// HLA standard it came from. Concepts a standard cannot express stay null/empty;
/// whether that counts as a difference is for the consumer to decide.
/// </summary>
/// <remarks>
/// <para>
/// A document handed out by the library (every <c>FomLoader.Load</c> result,
/// <see cref="FomDocumentBuilder.Build"/> and <see cref="WithIdentification"/>) is sealed: it, and
/// everything reachable from it, never changes again, so any number of threads may read it at once. Sealing
/// also makes the class forest a tree (each class appears once, under at most one parent, and none
/// is its own ancestor; a broken link is dropped and reported as an error diagnostic), fills any
/// missing qualified names, and computes <see cref="HasErrors"/>, <see cref="IsEmpty"/>,
/// <see cref="AttributeCount"/>, <see cref="ParameterCount"/>, each class's <c>Depth</c>, the
/// class and datatype walks, the datatype index and every typed companion of the raw text (such
/// as cardinalities, transportation and order kinds) once.
/// </para>
/// <para>
/// The class lookups (<see cref="TryGetObjectClass"/>, <see cref="TryGetInteractionClass"/>) read
/// indexes built when the document is sealed. Each class caches its effective members on first
/// use; the cache is published atomically, so a race between readers only repeats work.
/// </para>
/// <para>Every list keeps declaration order, and the same input always gives the same document.</para>
/// </remarks>
public sealed class FomDocument {
    private bool _isSealed;
    private bool _hasErrors;
    private bool _isEmpty;
    private int _attributeCount;
    private int _parameterCount;
    private FomReadOnlyList<FomObjectClass>? _allObjectClasses;
    private FomReadOnlyList<FomInteractionClass>? _allInteractionClasses;
    private Dictionary<string, FomObjectClass>? _objectClassIndex;
    private Dictionary<string, FomInteractionClass>? _interactionClassIndex;

    internal FomDocument() {
    }

    /// <summary>
    /// A sealed copy of <paramref name="source"/> with another identification. Every list, node and
    /// computed value is shared, not copied: they never change once sealed.
    /// </summary>
    private FomDocument(FomDocument source, ModelIdentification identification) {
        Standard = source.Standard;
        SourcePath = source.SourcePath;
        SourceNamespace = source.SourceNamespace;
        Identification = identification;
        ObjectClasses = source.ObjectClasses;
        InteractionClasses = source.InteractionClasses;
        DataTypes = source.DataTypes;
        Dimensions = source.Dimensions;
        Transportations = source.Transportations;
        Synchronizations = source.Synchronizations;
        UpdateRates = source.UpdateRates;
        Switches = source.Switches;
        Tags = source.Tags;
        Notes = source.Notes;
        Time = source.Time;
        RoutingSpaces = source.RoutingSpaces;
        Diagnostics = source.Diagnostics;
        _hasErrors = source._hasErrors;
        _isEmpty = source._isEmpty;
        _attributeCount = source._attributeCount;
        _parameterCount = source._parameterCount;
        _allObjectClasses = source._allObjectClasses;
        _allInteractionClasses = source._allInteractionClasses;
        _objectClassIndex = source._objectClassIndex;
        _interactionClassIndex = source._interactionClassIndex;
        Volatile.Write(ref _isSealed, true);
    }

    public FomStandard Standard { get; internal set; } = FomStandard.Unknown;

    /// <summary>
    /// Absolute path of the file this document was read from, or the name given for a stream. A load of
    /// one file keeps it whether the load succeeds or fails; a load of several files that fails to combine
    /// leaves it null, as no single path describes the result.
    /// </summary>
    public string? SourcePath { get; internal set; }

    /// <summary>XML namespace URI of the document root, for 1516 files.</summary>
    public string? SourceNamespace { get; internal set; }

    public ModelIdentification Identification { get; internal set; } = ModelIdentification.Empty;

    /// <summary>Root object classes (normally the single <c>HLAobjectRoot</c> / <c>ObjectRoot</c>).</summary>
    public FomReadOnlyList<FomObjectClass> ObjectClasses { get; } = new();

    /// <summary>Root interaction classes (normally the single <c>HLAinteractionRoot</c> / <c>InteractionRoot</c>).</summary>
    public FomReadOnlyList<FomInteractionClass> InteractionClasses { get; } = new();

    public FomDataTypeTables DataTypes { get; } = new();
    public FomReadOnlyList<FomDimension> Dimensions { get; } = new();
    public FomReadOnlyList<FomTransportation> Transportations { get; } = new();
    public FomReadOnlyList<FomSynchronization> Synchronizations { get; } = new();
    public FomReadOnlyList<FomUpdateRate> UpdateRates { get; } = new();
    public FomReadOnlyList<FomSwitch> Switches { get; } = new();
    public FomReadOnlyList<FomTag> Tags { get; } = new();
    public FomReadOnlyList<FomNote> Notes { get; } = new();
    public FomTime Time { get; internal set; } = new();

    /// <summary>HLA 1.3 routing spaces. Empty for 1516 documents, which use dimensions instead.</summary>
    public FomReadOnlyList<FomRoutingSpace> RoutingSpaces { get; } = new();

    /// <summary>
    /// Every issue found while reading, merging and checking the document, in a fixed order: each
    /// file's in input order, then the merge's, then the loader's, then the missing datatypes, then
    /// the class links sealing dropped.
    /// </summary>
    public FomReadOnlyList<FomDiagnostic> Diagnostics { get; } = new();

    /// <summary>True when any diagnostic is an error.</summary>
    public bool HasErrors => IsSealed ? _hasErrors : Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>True when the document has no classes, interactions, datatypes or dimensions.</summary>
    public bool IsEmpty => IsSealed ? _isEmpty : ComputeIsEmpty();

    /// <summary>How many attributes the object classes declare, all classes together; inherited ones are not counted again.</summary>
    public int AttributeCount => IsSealed ? _attributeCount : CountAttributes(AllObjectClasses());

    /// <summary>How many parameters the interaction classes declare, all classes together; inherited ones are not counted again.</summary>
    public int ParameterCount => IsSealed ? _parameterCount : CountParameters(AllInteractionClasses());

    /// <summary>
    /// Every object class in the document: each root and the classes below it, in pre-order, so a
    /// parent always comes before its children. Built once when the document is sealed, so
    /// <c>Count</c> is the number of object classes.
    /// </summary>
    public IReadOnlyList<FomObjectClass> AllObjectClasses() =>
        IsSealed ? _allObjectClasses! : TreeWalk.PreOrder(ObjectClasses, node => node.Children).ToList();

    /// <summary>
    /// Every interaction class in the document: each root and the classes below it, in pre-order.
    /// Built once when the document is sealed, so <c>Count</c> is the number of interaction classes.
    /// </summary>
    public IReadOnlyList<FomInteractionClass> AllInteractionClasses() =>
        IsSealed ? _allInteractionClasses! : TreeWalk.PreOrder(InteractionClasses, node => node.Children).ToList();

    /// <summary>Finds an object class by its qualified name.</summary>
    /// <param name="qualifiedName">
    /// The dotted name, matched ordinally. It may start with either root spelling or with none:
    /// <c>"HLAobjectRoot.A.B"</c>, <c>"ObjectRoot.A.B"</c> and <c>"A.B"</c> find the same class, and
    /// the root itself answers to either spelling. Names in an <c>.omt</c>-only document, which
    /// carry no root, are found the same way.
    /// </param>
    /// <param name="objectClass">The class, or null when there is none.</param>
    /// <returns>
    /// True when the document has the class. When two classes share a name, the first in pre-order
    /// is found. One dictionary read on a sealed document.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    public bool TryGetObjectClass(string qualifiedName, [NotNullWhen(true)] out FomObjectClass? objectClass) {
        Guard.NotNull(qualifiedName);

        var index = IsSealed ? _objectClassIndex! : IndexByPathBelowRoot(AllObjectClasses(), HlaWellKnownNames.WithoutObjectRoot);
        return TryFind(index, qualifiedName, HlaWellKnownNames.WithoutObjectRoot, out objectClass);
    }

    /// <summary>Finds an interaction class by its qualified name.</summary>
    /// <param name="qualifiedName">
    /// The dotted name, matched ordinally. It may start with either root spelling or with none:
    /// <c>"HLAinteractionRoot.A.B"</c>, <c>"InteractionRoot.A.B"</c> and <c>"A.B"</c> find the same
    /// class, and the root itself answers to either spelling. Names in an <c>.omt</c>-only document,
    /// which carry no root, are found the same way.
    /// </param>
    /// <param name="interactionClass">The interaction class, or null when there is none.</param>
    /// <returns>
    /// True when the document has the interaction class. When two share a name, the first in
    /// pre-order is found. One dictionary read on a sealed document.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    public bool TryGetInteractionClass(string qualifiedName, [NotNullWhen(true)] out FomInteractionClass? interactionClass) {
        Guard.NotNull(qualifiedName);

        var index = IsSealed ? _interactionClassIndex! : IndexByPathBelowRoot(AllInteractionClasses(), HlaWellKnownNames.WithoutInteractionRoot);
        return TryFind(index, qualifiedName, HlaWellKnownNames.WithoutInteractionRoot, out interactionClass);
    }

    /// <summary>
    /// Finds the definition a datatype reference points at: in this document, then in the
    /// standard MIM, then (for HLA 1.3 and unknown documents only) among the HLA 1.3 primitives.
    /// </summary>
    /// <param name="name">
    /// The datatype name as referenced, matched ignoring case (ordinal). For the HLA 1.3 primitives
    /// it is first trimmed and each run of white space inside it becomes one space, so
    /// <c>"unsigned  long"</c> finds <c>unsigned long</c>.
    /// </param>
    /// <param name="dataType">
    /// The datatype, or null when there is none. Its <see cref="FomDataType.Origin"/> says which
    /// source matched: <see cref="DataTypes"/>, <see cref="StandardDataTypes.Mim"/> or
    /// <see cref="StandardDataTypes.Hla13Primitives"/>. The unsigned integers, handles and references
    /// IEEE 1516-2025 adds to the MIM are found for documents of that standard only.
    /// </param>
    /// <returns>True when one of the sources defines the name; the first source to match wins.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryResolveDataType(string name, [NotNullWhen(true)] out FomDataType? dataType) {
        Guard.NotNull(name);

        if (DataTypes.TryGetDataType(name, out dataType) || StandardDataTypes.TryGetMimDataType(name, Standard, out dataType)) {
            return true;
        }

        if (Standard is FomStandard.Hla13 or FomStandard.Unknown) {
            return StandardDataTypes.Hla13Primitives.TryGetDataType(CollapseWhiteSpace(name), out dataType);
        }

        dataType = null;
        return false;
    }

    /// <summary>
    /// Returns a document that differs from this one only in its identification, for example to
    /// give a merged module set its own name and use history.
    /// </summary>
    /// <param name="identification">The new identification; build it from <c>Identification.ToBuilder()</c> to keep the rest.</param>
    /// <returns>
    /// A new sealed document. It shares every class, datatype, table row and diagnostic with this
    /// one, so the copy is cheap; this document does not change.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="identification"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The document is still being assembled inside the library.</exception>
    public FomDocument WithIdentification(ModelIdentification identification) {
        Guard.NotNull(identification);
        if (!IsSealed) {
            throw new InvalidOperationException("Only a sealed document can be copied with another identification.");
        }

        return new FomDocument(this, identification);
    }

    /// <summary>True once <see cref="Seal"/> has run; the document never changes after that.</summary>
    internal bool IsSealed => Volatile.Read(ref _isSealed);

    /// <summary>
    /// Freezes the document for publication: makes each class forest a tree, fills missing
    /// qualified names, computes the counts and caches, and freezes every list. A second call does
    /// nothing.
    /// </summary>
    /// <remarks>
    /// A link that repeats a class already placed, or closes a cycle, is removed and reported as an
    /// error diagnostic after every other diagnostic. Everything is computed before the sealed flag
    /// is published, so a reader that sees the flag sees the computed values.
    /// </remarks>
    internal void Seal() {
        if (IsSealed) {
            return;
        }

        var structure = new List<FomDiagnostic>();
        var objectClasses = TreeWalk.PruneToTree(
            ObjectClasses,
            node => node.Children,
            (node, parent, depth) => {
                node.Parent = parent;
                node.Depth = depth;
                node.SealNode(parent?.QualifiedName);
            },
            (parent, node, closesCycle) => structure.Add(BrokenLink("Object class", parent, node, closesCycle)));
        var interactionClasses = TreeWalk.PruneToTree(
            InteractionClasses,
            node => node.Children,
            (node, parent, depth) => {
                node.Parent = parent;
                node.Depth = depth;
                node.SealNode(parent?.QualifiedName);
            },
            (parent, node, closesCycle) => structure.Add(BrokenLink("Interaction class", parent, node, closesCycle)));

        foreach (var objectClass in objectClasses) {
            objectClass.SealMembers();
        }

        foreach (var interactionClass in interactionClasses) {
            interactionClass.SealMembers();
        }

        DataTypes.Seal();
        SealRows(Dimensions);
        SealRows(Transportations);
        SealRows(Synchronizations);
        SealRows(UpdateRates);
        SealRows(Switches);
        SealRows(Tags);
        SealRows(Notes);
        SealRows(RoutingSpaces);
        foreach (var space in RoutingSpaces) {
            space.Dimensions.Freeze();
        }

        ObjectClasses.Freeze();
        InteractionClasses.Freeze();

        Diagnostics.AddRange(structure);
        Diagnostics.Freeze();

        _allObjectClasses = FomReadOnlyList<FomObjectClass>.Frozen(objectClasses);
        _allInteractionClasses = FomReadOnlyList<FomInteractionClass>.Frozen(interactionClasses);
        _objectClassIndex = IndexByPathBelowRoot(objectClasses, HlaWellKnownNames.WithoutObjectRoot);
        _interactionClassIndex = IndexByPathBelowRoot(interactionClasses, HlaWellKnownNames.WithoutInteractionRoot);
        _attributeCount = CountAttributes(objectClasses);
        _parameterCount = CountParameters(interactionClasses);
        _hasErrors = Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
        _isEmpty = ComputeIsEmpty();
        Volatile.Write(ref _isSealed, true);
    }

    private bool ComputeIsEmpty() =>
        ObjectClasses.Count == 0 && InteractionClasses.Count == 0 && DataTypes.IsEmpty && Dimensions.Count == 0;

    /// <summary>
    /// Indexes classes by their qualified name with the root folded away, so a root is keyed
    /// <c>""</c>. The first class in pre-order keeps a name that repeats.
    /// </summary>
    private static Dictionary<string, T> IndexByPathBelowRoot<T>(IReadOnlyList<T> classesInPreOrder, Func<string, string> withoutRoot)
        where T : FomNode {
        var index = new Dictionary<string, T>(classesInPreOrder.Count, StringComparer.Ordinal);
        foreach (var node in classesInPreOrder) {
            index.TryAdd(withoutRoot(node.QualifiedName), node);
        }

        return index;
    }

    /// <summary>Looks a query up in an index from <see cref="IndexByPathBelowRoot"/>. An empty query names no class.</summary>
    private static bool TryFind<T>(Dictionary<string, T> index, string qualifiedName, Func<string, string> withoutRoot, [NotNullWhen(true)] out T? node)
        where T : FomNode {
        if (qualifiedName.Length == 0) {
            node = null;
            return false;
        }

        return index.TryGetValue(withoutRoot(qualifiedName), out node);
    }

    /// <summary>Trims <paramref name="text"/> and turns each run of white space inside it into one space.</summary>
    private static string CollapseWhiteSpace(string text) =>
        string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static int CountAttributes(IReadOnlyList<FomObjectClass> classes) => classes.Sum(c => c.Attributes.Count);

    private static int CountParameters(IReadOnlyList<FomInteractionClass> classes) => classes.Sum(c => c.Parameters.Count);

    /// <summary>Fills the qualified names of a table's rows (each is its name) and freezes the table.</summary>
    private static void SealRows<T>(FomReadOnlyList<T> rows) where T : FomNode {
        foreach (var row in rows) {
            row.SealNode(null);
        }

        rows.Freeze();
    }

    /// <summary>The error for a class link that sealing removed.</summary>
    /// <remarks>Its subject is the class whose link was dropped, and the related element the parent it was listed under.</remarks>
    private static FomDiagnostic BrokenLink(string kind, FomNode? parent, FomNode node, bool closesCycle) {
        string message;
        if (closesCycle) {
            message = $"{kind} '{node}' is listed below its own descendant '{parent}', which makes a cycle; that link is dropped.";
        } else if (parent is null) {
            message = $"{kind} '{node}' is listed as a root but already has its place in the tree; the extra root entry is dropped.";
        } else {
            message = $"{kind} '{node}' is listed below '{parent}' but already sits elsewhere in the tree; the second listing is dropped.";
        }

        return FomDiagnostic.Create(
            closesCycle ? FomDiagnosticCodes.ClassCycle : FomDiagnosticCodes.ClassListedTwice,
            DiagnosticSeverity.Error,
            message,
            subject: node.ToString(),
            relatedElements: parent is null ? null : new[] { parent.ToString() });
    }
}
