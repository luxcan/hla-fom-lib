using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>An OMT object class. Children form the publication/subscription class tree.</summary>
/// <remarks>
/// Once its document is sealed the class never changes, so any number of threads may read it at
/// once. The effective attributes are worked out on first use and cached; two threads that ask at
/// the same moment may both work them out, but every caller sees the same cached list afterwards.
/// </remarks>
public sealed class FomObjectClass : FomNode {
    private bool _isSealed;
    private EffectiveMembers<EffectiveAttribute>? _effectiveAttributes;

    /// <summary>Creates an empty class for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomObjectClass() {
    }

    /// <summary>Creates an unlinked object class, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The class name, without its parents' names.</param>
    /// <param name="sharing">The raw sharing text.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="attributes">
    /// The attributes the class declares, in order. They are copied, and each belongs to this class
    /// from now on.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="attributes"/> holds a null item, or an attribute already given to another
    /// owner or listed twice.
    /// </exception>
    public FomObjectClass(string name, string? sharing = null, string? semantics = null, string? notes = null, IEnumerable<FomAttribute>? attributes = null)
        : base(name, semantics, notes) {
        Sharing = sharing;
        ChildLists.AddOwned(Attributes, attributes, nameof(attributes));
    }

    /// <summary>Publish / Subscribe / PublishSubscribe / Neither. Null when the source cannot express it (HLA 1.3).</summary>
    public string? Sharing { get; internal set; }

    public FomReadOnlyList<FomAttribute> Attributes { get; } = new();
    public FomReadOnlyList<FomObjectClass> Children { get; } = new();

    /// <summary>The superclass, or null for a root. Agrees with <see cref="Children"/> once the document is sealed.</summary>
    public FomObjectClass? Parent { get; internal set; }

    /// <summary>How far below a root the class sits: a root is 0. Computed when the document is sealed.</summary>
    public int Depth { get; internal set; }

    /// <summary>
    /// True when this class or an ancestor is the MOM sub-root (<c>HLAmanager</c> or <c>Manager</c>)
    /// directly under the object root, or at the top of an <c>.omt</c>-only document that has no
    /// root. Computed when the document is sealed.
    /// </summary>
    public bool IsManagementObjectModel { get; private set; }

    /// <summary>
    /// Every attribute the class has: inherited ones first, root-first, then its own, each paired
    /// with the class that introduced it.
    /// </summary>
    /// <returns>
    /// The effective attributes. Members are matched by name, ordinal; a name a subclass redeclares
    /// counts once, against the ancestor that introduced it, and keeps that position. Cached once
    /// the document is sealed, so <c>Count</c> is O(1) after the first call.
    /// </returns>
    public IReadOnlyList<EffectiveAttribute> EffectiveAttributes() => EffectiveAttributeSet().Items;

    /// <summary>Finds an attribute the class declares or inherits.</summary>
    /// <param name="name">The attribute name, matched ordinally.</param>
    /// <param name="attribute">The attribute and the class that introduced it, or null when there is none.</param>
    /// <returns>True when the class has an attribute of that name. O(1) after the first lookup on a sealed class.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetAttribute(string name, [NotNullWhen(true)] out EffectiveAttribute? attribute) {
        Guard.NotNull(name);

        return EffectiveAttributeSet().TryGet(name, out attribute);
    }

    /// <summary>The name an RTI of <paramref name="standard"/> knows this class by.</summary>
    /// <param name="standard">The standard of the RTI.</param>
    /// <returns>
    /// <c>"ObjectRoot.A.B"</c> for <see cref="FomStandard.Hla13"/> and <c>"HLAobjectRoot.A.B"</c>
    /// for every IEEE 1516 revision, whichever root spelling the qualified name carries or none
    /// (an <c>.omt</c>-only document). The root itself gives the bare root name.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="standard"/> is <see cref="FomStandard.Unknown"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    public string GetRtiName(FomStandard standard) =>
        HlaWellKnownNames.RtiName(
            standard,
            HlaWellKnownNames.WithoutObjectRoot(QualifiedName),
            HlaWellKnownNames.ObjectRoot,
            HlaWellKnownNames.Hla13ObjectRoot);

    /// <summary>
    /// Fills the attributes' qualified names, computes their typed companions, works out
    /// <see cref="IsManagementObjectModel"/> and freezes the class's own lists. Called when the document is sealed, after the class has its
    /// place and its own qualified name.
    /// </summary>
    internal void SealMembers() {
        foreach (var attribute in Attributes) {
            attribute.SealNode(QualifiedName);
            attribute.Dimensions.Freeze();
            attribute.ParseTypedValues();
        }

        Attributes.Freeze();
        Children.Freeze();
        IsManagementObjectModel = HlaWellKnownNames.IsManagementPath(HlaWellKnownNames.WithoutObjectRoot(QualifiedName));
        Volatile.Write(ref _isSealed, true);
    }

    /// <summary>The cached effective attributes of a sealed class; worked out afresh while the document is still being assembled.</summary>
    private EffectiveMembers<EffectiveAttribute> EffectiveAttributeSet() =>
        Volatile.Read(ref _isSealed)
            ? LazyInitializer.EnsureInitialized(ref _effectiveAttributes, CollectEffectiveAttributes)!
            : CollectEffectiveAttributes();

    private EffectiveMembers<EffectiveAttribute> CollectEffectiveAttributes() =>
        FomInheritance.Collect(
            this,
            node => node.Parent,
            node => node.Attributes,
            attribute => attribute.Name,
            (owner, attribute) => new EffectiveAttribute(owner, attribute));
}

/// <summary>An attribute of an object class.</summary>
[SuppressMessage("Naming", "CA1711", Justification = "An HLA attribute, not a .NET attribute; the name is the domain term.")]
public sealed class FomAttribute : FomNode {
    /// <summary>Creates an empty attribute for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomAttribute() {
    }

    /// <summary>Creates an attribute, to pass to a <see cref="FomObjectClass"/> constructor.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="updateType">The raw update type.</param>
    /// <param name="updateCondition">The raw update condition.</param>
    /// <param name="ownership">The raw ownership.</param>
    /// <param name="sharing">The raw sharing.</param>
    /// <param name="transportation">The raw transportation; <see cref="TransportationKind"/> is read from it.</param>
    /// <param name="order">The raw order; <see cref="OrderKind"/> is read from it.</param>
    /// <param name="routingSpace">The raw HLA 1.3 routing space.</param>
    /// <param name="cardinality">The raw cardinality text; <see cref="Cardinality"/> is parsed from it.</param>
    /// <param name="units">The raw units.</param>
    /// <param name="resolution">The raw resolution.</param>
    /// <param name="accuracy">The raw accuracy.</param>
    /// <param name="accuracyCondition">The raw accuracy condition.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="dimensions">The dimension names, in order; they are copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="dimensions"/> holds a null item.</exception>
    public FomAttribute(
        string name,
        string? dataType = null,
        string? updateType = null,
        string? updateCondition = null,
        string? ownership = null,
        string? sharing = null,
        string? transportation = null,
        string? order = null,
        string? routingSpace = null,
        string? cardinality = null,
        string? units = null,
        string? resolution = null,
        string? accuracy = null,
        string? accuracyCondition = null,
        string? semantics = null,
        string? notes = null,
        IEnumerable<string>? dimensions = null)
        : base(name, semantics, notes) {
        DataType = dataType;
        UpdateType = updateType;
        UpdateCondition = updateCondition;
        Ownership = ownership;
        Sharing = sharing;
        Transportation = transportation;
        Order = order;
        RoutingSpace = routingSpace;
        CardinalityText = cardinality;
        Units = units;
        Resolution = resolution;
        Accuracy = accuracy;
        AccuracyCondition = accuracyCondition;
        ChildLists.AddNames(Dimensions, dimensions, nameof(dimensions));
        ParseTypedValues();
    }

    /// <summary>
    /// Datatype name. Null when read from a 1.3 <c>.fed</c> file, which has no datatype table;
    /// populated when read from a 1.3 OMT document, which carries the attribute table's datatypes.
    /// </summary>
    public string? DataType { get; internal set; }

    /// <summary>Static / Periodic / Conditional / NA.</summary>
    public string? UpdateType { get; internal set; }

    public string? UpdateCondition { get; internal set; }

    /// <summary>Divest / Acquire / DivestAcquire / NoTransfer.</summary>
    public string? Ownership { get; internal set; }

    public string? Sharing { get; internal set; }

    /// <summary>Dimension names associated with the attribute (1516). Empty for HLA 1.3.</summary>
    public FomReadOnlyList<string> Dimensions { get; } = new();

    /// <summary>Raw transportation token as written, e.g. <c>HLAreliable</c> or <c>reliable</c>.</summary>
    public string? Transportation { get; internal set; }

    /// <summary>
    /// <see cref="Transportation"/> read as a transportation type: <c>HLAreliable</c> and <c>reliable</c>
    /// fold together, as do <c>HLAbestEffort</c> and <c>best_effort</c> (any case); any other name is
    /// <see cref="FomTransportationKind.Custom"/>.
    /// </summary>
    public FomTransportationKind TransportationKind { get; private set; }

    /// <summary>Raw order token as written, e.g. <c>TimeStamp</c> or <c>timestamp</c>.</summary>
    public string? Order { get; internal set; }

    /// <summary><see cref="Order"/> read as an order type (any case).</summary>
    public FomOrderKind OrderKind { get; private set; }

    /// <summary>HLA 1.3 routing space bound to this attribute, when the FED declares one.</summary>
    public string? RoutingSpace { get; internal set; }

    /// <summary>
    /// The parsed number of elements, from the HLA 1.3 OMT attribute table.
    /// <see cref="FomCardinality.Text"/> keeps the raw text; it is null for 1516 documents, which
    /// express cardinality inside the datatype rather than on the attribute.
    /// </summary>
    public FomCardinality Cardinality { get; private set; }

    /// <summary>Units of measure (HLA 1.3 OMT only; 1516 carries this on the simple datatype).</summary>
    public string? Units { get; internal set; }

    /// <summary>Smallest distinguishable change (HLA 1.3 OMT only).</summary>
    public string? Resolution { get; internal set; }

    /// <summary>Accuracy of the value (HLA 1.3 OMT only).</summary>
    public string? Accuracy { get; internal set; }

    /// <summary>Condition under which <see cref="Accuracy"/> holds (HLA 1.3 OMT only).</summary>
    public string? AccuracyCondition { get; internal set; }

    /// <summary>The raw cardinality text, as the parsers and mergers set it; <see cref="Cardinality"/> is read from it at seal.</summary>
    internal string? CardinalityText { get; set; }

    /// <summary>Computes the typed companions from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() {
        Cardinality = FomCardinality.Parse(CardinalityText);
        TransportationKind = TypedValueParsers.ParseTransportation(Transportation);
        OrderKind = TypedValueParsers.ParseOrder(Order);
    }
}

/// <summary>An OMT interaction class.</summary>
/// <remarks>
/// Once its document is sealed the class never changes, so any number of threads may read it at
/// once. The effective parameters are worked out on first use and cached; two threads that ask at
/// the same moment may both work them out, but every caller sees the same cached list afterwards.
/// </remarks>
public sealed class FomInteractionClass : FomNode {
    private bool _isSealed;
    private EffectiveMembers<EffectiveParameter>? _effectiveParameters;

    /// <summary>Creates an empty interaction class for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomInteractionClass() {
    }

    /// <summary>Creates an unlinked interaction class, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The class name, without its parents' names.</param>
    /// <param name="sharing">The raw sharing text.</param>
    /// <param name="transportation">The raw transportation; <see cref="TransportationKind"/> is read from it.</param>
    /// <param name="order">The raw order; <see cref="OrderKind"/> is read from it.</param>
    /// <param name="routingSpace">The raw HLA 1.3 routing space.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="parameters">
    /// The parameters the class declares, in order. They are copied, and each belongs to this class
    /// from now on.
    /// </param>
    /// <param name="dimensions">The dimension names, in order; they are copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="parameters"/> holds a null item, or a parameter already given to another
    /// owner or listed twice; or <paramref name="dimensions"/> holds a null item.
    /// </exception>
    public FomInteractionClass(
        string name,
        string? sharing = null,
        string? transportation = null,
        string? order = null,
        string? routingSpace = null,
        string? semantics = null,
        string? notes = null,
        IEnumerable<FomParameter>? parameters = null,
        IEnumerable<string>? dimensions = null)
        : base(name, semantics, notes) {
        Sharing = sharing;
        Transportation = transportation;
        Order = order;
        RoutingSpace = routingSpace;
        // Names first: AddOwned claims the parameters, so it must be the last check that can throw.
        ChildLists.AddNames(Dimensions, dimensions, nameof(dimensions));
        ChildLists.AddOwned(Parameters, parameters, nameof(parameters));
        ParseTypedValues();
    }

    public string? Sharing { get; internal set; }
    public FomReadOnlyList<string> Dimensions { get; } = new();

    /// <summary>Raw transportation token as written, e.g. <c>HLAreliable</c> or <c>reliable</c>.</summary>
    public string? Transportation { get; internal set; }

    /// <summary>
    /// <see cref="Transportation"/> read as a transportation type: <c>HLAreliable</c> and <c>reliable</c>
    /// fold together, as do <c>HLAbestEffort</c> and <c>best_effort</c> (any case); any other name is
    /// <see cref="FomTransportationKind.Custom"/>. Computed when the document is sealed.
    /// </summary>
    public FomTransportationKind TransportationKind { get; private set; }

    /// <summary>Raw order token as written, e.g. <c>TimeStamp</c> or <c>timestamp</c>.</summary>
    public string? Order { get; internal set; }

    /// <summary><see cref="Order"/> read as an order type (any case). Computed when the document is sealed.</summary>
    public FomOrderKind OrderKind { get; private set; }

    /// <summary>HLA 1.3 routing space bound to this interaction, when the FED declares one.</summary>
    public string? RoutingSpace { get; internal set; }

    public FomReadOnlyList<FomParameter> Parameters { get; } = new();
    public FomReadOnlyList<FomInteractionClass> Children { get; } = new();

    /// <summary>The superclass, or null for a root. Agrees with <see cref="Children"/> once the document is sealed.</summary>
    public FomInteractionClass? Parent { get; internal set; }

    /// <summary>How far below a root the class sits: a root is 0. Computed when the document is sealed.</summary>
    public int Depth { get; internal set; }

    /// <summary>
    /// True when this class or an ancestor is the MOM sub-root (<c>HLAmanager</c> or <c>Manager</c>)
    /// directly under the interaction root, or at the top of an <c>.omt</c>-only document that has
    /// no root. Computed when the document is sealed.
    /// </summary>
    public bool IsManagementObjectModel { get; private set; }

    /// <summary>
    /// Every parameter the interaction class has: inherited ones first, root-first, then its own,
    /// each paired with the class that introduced it.
    /// </summary>
    /// <returns>
    /// The effective parameters. Members are matched by name, ordinal; a name a subclass redeclares
    /// counts once, against the ancestor that introduced it, and keeps that position. Cached once
    /// the document is sealed, so <c>Count</c> is O(1) after the first call.
    /// </returns>
    public IReadOnlyList<EffectiveParameter> EffectiveParameters() => EffectiveParameterSet().Items;

    /// <summary>Finds a parameter the interaction class declares or inherits.</summary>
    /// <param name="name">The parameter name, matched ordinally.</param>
    /// <param name="parameter">The parameter and the class that introduced it, or null when there is none.</param>
    /// <returns>True when the class has a parameter of that name. O(1) after the first lookup on a sealed class.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetParameter(string name, [NotNullWhen(true)] out EffectiveParameter? parameter) {
        Guard.NotNull(name);

        return EffectiveParameterSet().TryGet(name, out parameter);
    }

    /// <summary>The name an RTI of <paramref name="standard"/> knows this interaction class by.</summary>
    /// <param name="standard">The standard of the RTI.</param>
    /// <returns>
    /// <c>"InteractionRoot.A.B"</c> for <see cref="FomStandard.Hla13"/> and
    /// <c>"HLAinteractionRoot.A.B"</c> for every IEEE 1516 revision, whichever root spelling the
    /// qualified name carries or none (an <c>.omt</c>-only document). The root itself gives the
    /// bare root name.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="standard"/> is <see cref="FomStandard.Unknown"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    public string GetRtiName(FomStandard standard) =>
        HlaWellKnownNames.RtiName(
            standard,
            HlaWellKnownNames.WithoutInteractionRoot(QualifiedName),
            HlaWellKnownNames.InteractionRoot,
            HlaWellKnownNames.Hla13InteractionRoot);

    /// <summary>
    /// Fills the parameters' qualified names, computes the typed companions of the class and its
    /// parameters, works out <see cref="IsManagementObjectModel"/> and freezes the class's own lists. Called when the document is sealed, after the class has its
    /// place and its own qualified name.
    /// </summary>
    internal void SealMembers() {
        foreach (var parameter in Parameters) {
            parameter.SealNode(QualifiedName);
            parameter.ParseTypedValues();
        }

        Parameters.Freeze();
        Dimensions.Freeze();
        Children.Freeze();
        ParseTypedValues();
        IsManagementObjectModel = HlaWellKnownNames.IsManagementPath(HlaWellKnownNames.WithoutInteractionRoot(QualifiedName));
        Volatile.Write(ref _isSealed, true);
    }

    /// <summary>Computes the typed companions of the class from the raw text.</summary>
    private void ParseTypedValues() {
        TransportationKind = TypedValueParsers.ParseTransportation(Transportation);
        OrderKind = TypedValueParsers.ParseOrder(Order);
    }

    /// <summary>The cached effective parameters of a sealed class; worked out afresh while the document is still being assembled.</summary>
    private EffectiveMembers<EffectiveParameter> EffectiveParameterSet() =>
        Volatile.Read(ref _isSealed)
            ? LazyInitializer.EnsureInitialized(ref _effectiveParameters, CollectEffectiveParameters)!
            : CollectEffectiveParameters();

    private EffectiveMembers<EffectiveParameter> CollectEffectiveParameters() =>
        FomInheritance.Collect(
            this,
            node => node.Parent,
            node => node.Parameters,
            parameter => parameter.Name,
            (owner, parameter) => new EffectiveParameter(owner, parameter));
}

/// <summary>A parameter of an interaction class.</summary>
public sealed class FomParameter : FomNode {
    /// <summary>Creates an empty parameter for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomParameter() {
    }

    /// <summary>Creates a parameter, to pass to a <see cref="FomInteractionClass"/> constructor.</summary>
    /// <param name="name">The parameter name.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="cardinality">The raw cardinality text; <see cref="Cardinality"/> is parsed from it.</param>
    /// <param name="units">The raw units.</param>
    /// <param name="resolution">The raw resolution.</param>
    /// <param name="accuracy">The raw accuracy.</param>
    /// <param name="accuracyCondition">The raw accuracy condition.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomParameter(
        string name,
        string? dataType = null,
        string? cardinality = null,
        string? units = null,
        string? resolution = null,
        string? accuracy = null,
        string? accuracyCondition = null,
        string? semantics = null,
        string? notes = null)
        : base(name, semantics, notes) {
        DataType = dataType;
        CardinalityText = cardinality;
        Units = units;
        Resolution = resolution;
        Accuracy = accuracy;
        AccuracyCondition = accuracyCondition;
        ParseTypedValues();
    }

    /// <summary>
    /// Datatype name. Null when read from a 1.3 <c>.fed</c>, which has no types; populated when read
    /// from a 1.3 OMT document, which does.
    /// </summary>
    public string? DataType { get; internal set; }

    /// <summary>
    /// The parsed number of elements, from the HLA 1.3 OMT parameter table.
    /// <see cref="FomCardinality.Text"/> keeps the raw text; it is null for 1516 documents, which
    /// express cardinality inside the datatype rather than on the parameter.
    /// </summary>
    public FomCardinality Cardinality { get; private set; }

    /// <summary>Units of measure (HLA 1.3 OMT only; 1516 carries this on the simple datatype).</summary>
    public string? Units { get; internal set; }

    /// <summary>Smallest distinguishable change (HLA 1.3 OMT only).</summary>
    public string? Resolution { get; internal set; }

    /// <summary>Accuracy of the value (HLA 1.3 OMT only).</summary>
    public string? Accuracy { get; internal set; }

    /// <summary>Condition under which <see cref="Accuracy"/> holds (HLA 1.3 OMT only).</summary>
    public string? AccuracyCondition { get; internal set; }

    /// <summary>The raw cardinality text, as the parsers and mergers set it; <see cref="Cardinality"/> is read from it at seal.</summary>
    internal string? CardinalityText { get; set; }

    /// <summary>Computes the typed companion from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() => Cardinality = FomCardinality.Parse(CardinalityText);
}

