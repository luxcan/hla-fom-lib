using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// Builds a <see cref="FomDocument"/> outside the parsers: for documents read back from storage,
/// for tests and for converters.
/// </summary>
/// <remarks>
/// <para>
/// Create every element with its public constructor, passing its child items (attributes,
/// parameters, dimension names, enumerators, fields, alternatives) to that constructor, then add
/// the classes, datatypes and table rows here. Classes are linked by the instances you hold: name
/// the parent when you add a class, in any order. <see cref="Build"/> seals the document exactly as
/// a load does, computing every <see cref="FomNode.QualifiedName"/>.
/// </para>
/// <para>
/// Roots and siblings keep the order of the add calls; child items keep the order they were given
/// to their owner's constructor.
/// </para>
/// <para>
/// Misuse throws at the call: <see cref="ArgumentNullException"/> for a null argument,
/// <see cref="ArgumentException"/> for a node already added to this builder, another builder or a
/// document, and <see cref="InvalidOperationException"/> for any call after <see cref="Build"/>.
/// Content never throws: a parent loop is broken and reported as a diagnostic.
/// </para>
/// <para>The builder is not thread-safe; the document it builds is.</para>
/// </remarks>
public sealed class FomDocumentBuilder {
    private readonly FomDocument _document;
    private readonly HashSet<FomNode> _added = new(ReferenceEqualityComparer.Instance);
    private readonly List<(FomObjectClass Node, FomObjectClass? Parent)> _objectClasses = new();
    private readonly List<(FomInteractionClass Node, FomInteractionClass? Parent)> _interactionClasses = new();
    private bool _isBuilt;

    /// <summary>Starts an empty document.</summary>
    /// <param name="standard">The standard of the document; this is the only place it is set.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    public FomDocumentBuilder(FomStandard standard) {
        Guard.Defined(standard);

        _document = new FomDocument { Standard = standard };
    }

    /// <summary>The path of the file the document came from, if any.</summary>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public string? SourcePath {
        get => _document.SourcePath;
        set {
            ThrowIfBuilt();
            _document.SourcePath = value;
        }
    }

    /// <summary>The XML namespace of the source, if any.</summary>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public string? SourceNamespace {
        get => _document.SourceNamespace;
        set {
            ThrowIfBuilt();
            _document.SourceNamespace = value;
        }
    }

    /// <summary>The model identification; empty until set.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public ModelIdentification Identification {
        get => _document.Identification;
        set {
            ThrowIfBuilt();
            Guard.NotNull(value);
            _document.Identification = value;
        }
    }

    /// <summary>The time representation block; empty (<c>new FomTime()</c>) until set.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public FomTime Time {
        get => _document.Time;
        set {
            ThrowIfBuilt();
            Guard.NotNull(value);
            _document.Time = value;
        }
    }

    /// <summary>Adds an object class, under <paramref name="parent"/> or as a root.</summary>
    /// <param name="objectClass">The class, with its attributes already passed to its constructor.</param>
    /// <param name="parent">
    /// The superclass, or null for a root. It may be added before or after this class, but it must
    /// be added before <see cref="Build"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="objectClass"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="objectClass"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddObjectClass(FomObjectClass objectClass, FomObjectClass? parent = null) {
        Claim(objectClass);
        _objectClasses.Add((objectClass, parent));
    }

    /// <summary>Adds an interaction class, under <paramref name="parent"/> or as a root.</summary>
    /// <param name="interactionClass">The interaction class, with its parameters already passed to its constructor.</param>
    /// <param name="parent">
    /// The superclass, or null for a root. It may be added before or after this class, but it must
    /// be added before <see cref="Build"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="interactionClass"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="interactionClass"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddInteractionClass(FomInteractionClass interactionClass, FomInteractionClass? parent = null) {
        Claim(interactionClass);
        _interactionClasses.Add((interactionClass, parent));
    }

    /// <summary>Adds a datatype to the table for its <see cref="FomDataType.Kind"/>.</summary>
    /// <param name="dataType">The datatype, with its enumerators, fields or alternatives already passed to its constructor.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dataType"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="dataType"/> was already added to this builder, another builder or a document
    /// (the entries of <see cref="StandardDataTypes"/> included).
    /// </exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddDataType(FomDataType dataType) {
        Claim(dataType);

        var tables = _document.DataTypes;
        switch (dataType) {
            case BasicDataType basic:
                tables.BasicDataRepresentations.Add(basic);
                break;
            case SimpleDataType simple:
                tables.SimpleDataTypes.Add(simple);
                break;
            case EnumeratedDataType enumerated:
                tables.EnumeratedDataTypes.Add(enumerated);
                break;
            case ArrayDataType array:
                tables.ArrayDataTypes.Add(array);
                break;
            case FixedRecordDataType fixedRecord:
                tables.FixedRecordDataTypes.Add(fixedRecord);
                break;
            case VariantRecordDataType variantRecord:
                tables.VariantRecordDataTypes.Add(variantRecord);
                break;
        }
    }

    /// <summary>Adds a dimension row.</summary>
    /// <param name="dimension">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dimension"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="dimension"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddDimension(FomDimension dimension) => AddRow(_document.Dimensions, dimension);

    /// <summary>Adds an HLA 1.3 routing space.</summary>
    /// <param name="routingSpace">The row, with its dimension names already passed to its constructor.</param>
    /// <exception cref="ArgumentNullException"><paramref name="routingSpace"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="routingSpace"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddRoutingSpace(FomRoutingSpace routingSpace) => AddRow(_document.RoutingSpaces, routingSpace);

    /// <summary>Adds a transportation row.</summary>
    /// <param name="transportation">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="transportation"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="transportation"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddTransportation(FomTransportation transportation) => AddRow(_document.Transportations, transportation);

    /// <summary>Adds a synchronization point row.</summary>
    /// <param name="synchronization">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="synchronization"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="synchronization"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddSynchronization(FomSynchronization synchronization) => AddRow(_document.Synchronizations, synchronization);

    /// <summary>Adds an update rate row.</summary>
    /// <param name="updateRate">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="updateRate"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="updateRate"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddUpdateRate(FomUpdateRate updateRate) => AddRow(_document.UpdateRates, updateRate);

    /// <summary>Adds a switch row.</summary>
    /// <param name="value">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddSwitch(FomSwitch value) => AddRow(_document.Switches, value);

    /// <summary>Adds a tag row.</summary>
    /// <param name="tag">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddTag(FomTag tag) => AddRow(_document.Tags, tag);

    /// <summary>Adds a note row.</summary>
    /// <param name="note">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="note"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="note"/> was already added to this builder, another builder or a document.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddNote(FomNote note) => AddRow(_document.Notes, note);

    /// <summary>
    /// Adds a stored diagnostic of any category, for example the completeness diagnostics of a
    /// document read back from storage; <see cref="Build"/> does not run the completeness check.
    /// </summary>
    /// <param name="diagnostic">The diagnostic. Diagnostics are immutable, so one may be shared.</param>
    /// <remarks>Diagnostics keep the order of the calls, before any that <see cref="Build"/> adds itself.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Called after <see cref="Build"/>.</exception>
    public void AddDiagnostic(FomDiagnostic diagnostic) {
        ThrowIfBuilt();
        Guard.NotNull(diagnostic);

        _document.Diagnostics.Add(diagnostic);
    }

    /// <summary>Links the classes, seals the document and returns it.</summary>
    /// <returns>
    /// The sealed document, with the same guarantees as a loaded one. Every
    /// <see cref="FomNode.QualifiedName"/> is computed: a class gets its parent's qualified name, a
    /// dot and its name (a root just its name); an attribute or parameter its class's; an
    /// enumerator, field or alternative its datatype's; anything else its name.
    /// </returns>
    /// <remarks>
    /// Classes are linked in the order they were added. A link that would make a class its own
    /// ancestor closes a parent loop: that class becomes a root instead, and the document gets an
    /// Error diagnostic FOM7002 (category <see cref="FomDiagnosticCategory.Structure"/>), the same
    /// rule sealing applies to a loaded document.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A parent named in <see cref="AddObjectClass"/> or <see cref="AddInteractionClass"/> was never
    /// added itself (the builder stays usable: add it and build again), or <see cref="Build"/> was
    /// already called.
    /// </exception>
    public FomDocument Build() {
        ThrowIfBuilt();
        ThrowIfAParentIsMissing(_objectClasses, "object class");
        ThrowIfAParentIsMissing(_interactionClasses, "interaction class");

        _isBuilt = true;
        Link(_objectClasses, _document.ObjectClasses, node => node.Children);
        Link(_interactionClasses, _document.InteractionClasses, node => node.Children);
        _document.Seal();
        return _document;
    }

    /// <summary>
    /// Links each class under its parent in add order, so siblings and roots keep that order. A class
    /// whose link would close a parent loop is also listed as a root: sealing then walks the loop
    /// from it, drops the closing link and reports it.
    /// </summary>
    private static void Link<T>(List<(T Node, T? Parent)> links, FomReadOnlyList<T> roots, Func<T, FomReadOnlyList<T>> children)
        where T : FomNode {
        // Only links that keep the forest acyclic are recorded, so every walk up it ends.
        var parentOf = new Dictionary<T, T>(ReferenceEqualityComparer.Instance);
        foreach (var (node, parent) in links) {
            if (parent is null) {
                roots.Add(node);
                continue;
            }

            if (IsAncestorOrSelf(node, parent, parentOf)) {
                roots.Add(node);
            } else {
                parentOf.Add(node, parent);
            }

            children(parent).Add(node);
        }
    }

    /// <summary>True when walking up from <paramref name="start"/> reaches <paramref name="node"/>.</summary>
    private static bool IsAncestorOrSelf<T>(T node, T start, Dictionary<T, T> parentOf)
        where T : FomNode {
        for (T? current = start; current is not null; current = parentOf.TryGetValue(current, out var up) ? up : null) {
            if (ReferenceEquals(current, node)) {
                return true;
            }
        }

        return false;
    }

    private void ThrowIfAParentIsMissing<T>(List<(T Node, T? Parent)> links, string kind)
        where T : FomNode {
        foreach (var (node, parent) in links) {
            if (parent is not null && !_added.Contains(parent)) {
                throw new InvalidOperationException(
                    $"The {kind} '{parent.Name}' is named as the parent of '{node.Name}' but was never added to the builder.");
            }
        }
    }

    private void AddRow<T>(FomReadOnlyList<T> table, T row, [CallerArgumentExpression(nameof(row))] string? parameterName = null)
        where T : FomNode {
        Claim(row, parameterName);
        table.Add(row);
    }

    /// <summary>Records <paramref name="node"/> as added here, after checking the builder is open and the node has no owner yet.</summary>
    private void Claim(FomNode node, [CallerArgumentExpression(nameof(node))] string? parameterName = null) {
        ThrowIfBuilt();
        Guard.NotNull(node, parameterName);
        if (node.IsOwned) {
            throw new ArgumentException(
                $"'{node}' was already added to this builder, another builder or a document; each node has one owner.",
                parameterName);
        }

        node.MarkOwned();
        _added.Add(node);
    }

    private void ThrowIfBuilt() {
        if (_isBuilt) {
            throw new InvalidOperationException("Build has already been called; a builder builds one document.");
        }
    }
}
