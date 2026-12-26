using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// The six OMT datatype tables of a document, or of a standard catalogue (<see cref="StandardDataTypes"/>).
/// </summary>
/// <remarks>
/// Once sealed (with their document, or when a catalogue is built) the tables never change, so any
/// number of threads may read them at once; <see cref="AllDataTypes"/> and the index behind
/// <see cref="TryGetDataType"/> are built then.
/// </remarks>
public sealed class FomDataTypeTables {
    private bool _isSealed;
    private FomReadOnlyList<FomDataType>? _allDataTypes;
    private Dictionary<string, FomDataType>? _dataTypeIndex;

    /// <summary>Creates empty tables; documents and the standard catalogues fill them.</summary>
    internal FomDataTypeTables() {
    }

    public FomReadOnlyList<BasicDataType> BasicDataRepresentations { get; } = new();
    public FomReadOnlyList<SimpleDataType> SimpleDataTypes { get; } = new();
    public FomReadOnlyList<EnumeratedDataType> EnumeratedDataTypes { get; } = new();
    public FomReadOnlyList<ArrayDataType> ArrayDataTypes { get; } = new();
    public FomReadOnlyList<FixedRecordDataType> FixedRecordDataTypes { get; } = new();
    public FomReadOnlyList<VariantRecordDataType> VariantRecordDataTypes { get; } = new();

    /// <summary>True when all six tables are empty.</summary>
    public bool IsEmpty =>
        BasicDataRepresentations.Count == 0 && SimpleDataTypes.Count == 0 && EnumeratedDataTypes.Count == 0 &&
        ArrayDataTypes.Count == 0 && FixedRecordDataTypes.Count == 0 && VariantRecordDataTypes.Count == 0;

    /// <summary>
    /// Every datatype in the six tables: in table order (basic, simple, enumerated, array, fixed
    /// record, variant record), then declaration order within a table.
    /// </summary>
    /// <returns>The datatypes. Built once when the document is sealed, so <c>Count</c> is the number of datatypes.</returns>
    public IReadOnlyList<FomDataType> AllDataTypes() => IsSealed ? _allDataTypes! : CollectAll();

    /// <summary>Finds a datatype in any of the six tables by name.</summary>
    /// <param name="name">The datatype name, matched ignoring case (ordinal).</param>
    /// <param name="dataType">The datatype, or null when there is none.</param>
    /// <returns>
    /// True when a table has a datatype of that name. When several match, the first in
    /// <see cref="AllDataTypes"/> order wins. One dictionary read on a sealed document.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetDataType(string name, [NotNullWhen(true)] out FomDataType? dataType) {
        Guard.NotNull(name);

        var index = IsSealed ? _dataTypeIndex! : IndexByName(CollectAll());
        return index.TryGetValue(name, out dataType);
    }

    private bool IsSealed => Volatile.Read(ref _isSealed);

    /// <summary>
    /// Fills the qualified names of every datatype and of its enumerators, fields and alternatives,
    /// computes their typed companions from the raw text, builds the name index and freezes every
    /// list. Called when the owning document is sealed; a second call does nothing.
    /// </summary>
    internal void Seal() {
        if (IsSealed) {
            return;
        }

        var all = CollectAll();
        foreach (var dataType in all) {
            dataType.SealNode(null);
        }

        foreach (var basic in BasicDataRepresentations) {
            basic.ParseTypedValues();
        }

        foreach (var array in ArrayDataTypes) {
            array.ParseTypedValues();
        }

        foreach (var enumerated in EnumeratedDataTypes) {
            SealChildren(enumerated, enumerated.Enumerators, enumerator => enumerator.ParseTypedValues());
        }

        foreach (var record in FixedRecordDataTypes) {
            SealChildren(record, record.Fields, field => field.ParseTypedValues());
        }

        foreach (var variant in VariantRecordDataTypes) {
            SealChildren(variant, variant.Alternatives, alternative => alternative.ParseTypedValues());
        }

        BasicDataRepresentations.Freeze();
        SimpleDataTypes.Freeze();
        EnumeratedDataTypes.Freeze();
        ArrayDataTypes.Freeze();
        FixedRecordDataTypes.Freeze();
        VariantRecordDataTypes.Freeze();

        _allDataTypes = FomReadOnlyList<FomDataType>.Frozen(all);
        _dataTypeIndex = IndexByName(all);
        Volatile.Write(ref _isSealed, true);
    }

    private List<FomDataType> CollectAll() {
        var all = new List<FomDataType>(
            BasicDataRepresentations.Count + SimpleDataTypes.Count + EnumeratedDataTypes.Count +
            ArrayDataTypes.Count + FixedRecordDataTypes.Count + VariantRecordDataTypes.Count);
        all.AddRange(BasicDataRepresentations);
        all.AddRange(SimpleDataTypes);
        all.AddRange(EnumeratedDataTypes);
        all.AddRange(ArrayDataTypes);
        all.AddRange(FixedRecordDataTypes);
        all.AddRange(VariantRecordDataTypes);
        return all;
    }

    /// <summary>Indexes datatypes by name, ignoring case; the first of a repeated name keeps it.</summary>
    private static Dictionary<string, FomDataType> IndexByName(List<FomDataType> all) {
        var index = new Dictionary<string, FomDataType>(all.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var dataType in all) {
            index.TryAdd(dataType.Name, dataType);
        }

        return index;
    }

    private static void SealChildren<T>(FomNode owner, FomReadOnlyList<T> children, Action<T> parseTypedValues) where T : FomNode {
        foreach (var child in children) {
            child.SealNode(owner.QualifiedName);
            parseTypedValues(child);
        }

        children.Freeze();
    }
}

/// <summary>The common base of the six datatype kinds, so callers can switch once on <see cref="Kind"/> or on the type.</summary>
public abstract class FomDataType : FomNode {
    private protected FomDataType() {
    }

    private protected FomDataType(string name, string? semantics, string? notes)
        : base(name, semantics, notes) {
    }

    /// <summary>Which of the six kinds this datatype is.</summary>
    public abstract FomDataTypeKind Kind { get; }

    /// <summary>Where the datatype came from: <see cref="FomDataTypeOrigin.Document"/> for anything parsed or built.</summary>
    public FomDataTypeOrigin Origin { get; internal set; }
}

/// <summary>A basic data representation.</summary>
/// <remarks>The typed companions are computed from the raw text when the owning document is sealed.</remarks>
public sealed class BasicDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal BasicDataType() {
    }

    /// <summary>Creates a basic data representation, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="size">The raw size; <see cref="SizeInBits"/> is read from it.</param>
    /// <param name="interpretation">The raw interpretation.</param>
    /// <param name="endian">The raw byte order; <see cref="Endianness"/> is read from it.</param>
    /// <param name="encoding">The raw encoding.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public BasicDataType(string name, string? size, string? interpretation, string? endian, string? encoding, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Size = size;
        Interpretation = interpretation;
        Endian = endian;
        Encoding = encoding;
        ParseTypedValues();
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.Basic;

    /// <summary>The raw size, e.g. <c>32</c>.</summary>
    public string? Size { get; internal set; }

    public string? Interpretation { get; internal set; }

    /// <summary>The raw byte order, e.g. <c>Big</c>.</summary>
    public string? Endian { get; internal set; }

    public string? Encoding { get; internal set; }

    /// <summary><see cref="Size"/> as a number of bits, or null when it is not a non-negative decimal number.</summary>
    public int? SizeInBits { get; private set; }

    /// <summary><see cref="Endian"/> read as a byte order (<c>Big</c> or <c>Little</c>, in any case); otherwise <see cref="Endianness.Unspecified"/>.</summary>
    public Endianness Endianness { get; private set; }

    /// <summary>
    /// What the bits mean. Set for the entries of <see cref="StandardDataTypes"/> only; null for
    /// anything parsed or built, because the model does no name-based guessing.
    /// </summary>
    public PrimitiveKind? PrimitiveKind { get; internal set; }

    /// <summary>Computes the typed companions from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() {
        SizeInBits = TypedValueParsers.ParseSizeInBits(Size);
        Endianness = TypedValueParsers.ParseEndianness(Endian);
    }
}

public sealed class SimpleDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal SimpleDataType() {
    }

    /// <summary>Creates a simple datatype, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="representation">The raw representation type name.</param>
    /// <param name="units">The raw units.</param>
    /// <param name="resolution">The raw resolution.</param>
    /// <param name="accuracy">The raw accuracy.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public SimpleDataType(string name, string? representation, string? units, string? resolution, string? accuracy, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Representation = representation;
        Units = units;
        Resolution = resolution;
        Accuracy = accuracy;
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.Simple;

    public string? Representation { get; internal set; }
    public string? Units { get; internal set; }
    public string? Resolution { get; internal set; }
    public string? Accuracy { get; internal set; }
}

public sealed class EnumeratedDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal EnumeratedDataType() {
    }

    /// <summary>Creates an enumerated datatype, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="representation">The raw representation type name.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="enumerators">
    /// The enumerators, in order. They are copied, and each belongs to this datatype from now on.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="enumerators"/> holds a null item, or an enumerator already given to another
    /// owner or listed twice.
    /// </exception>
    public EnumeratedDataType(string name, string? representation, string? semantics = null, string? notes = null, IEnumerable<EnumeratorValue>? enumerators = null)
        : base(name, semantics, notes) {
        Representation = representation;
        ChildLists.AddOwned(Enumerators, enumerators, nameof(enumerators));
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.Enumerated;

    public string? Representation { get; internal set; }
    public FomReadOnlyList<EnumeratorValue> Enumerators { get; } = new();
}

/// <summary>One enumerator of an <see cref="EnumeratedDataType"/>.</summary>
/// <remarks>The typed companion is computed from the raw text when the owning document is sealed.</remarks>
public sealed class EnumeratorValue : FomNode {
    /// <summary>Creates an empty enumerator for the parsers and mergers, which fill it through the internal setters.</summary>
    internal EnumeratorValue() {
    }

    /// <summary>Creates an enumerator, to pass to an <see cref="EnumeratedDataType"/> constructor.</summary>
    /// <param name="name">The enumerator name.</param>
    /// <param name="values">The raw values text, e.g. <c>1, 2</c>; <see cref="NumericValues"/> is read from it.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="hasComputedValues">
    /// True when <paramref name="values"/> was computed rather than stated in the source; see <see cref="HasComputedValues"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public EnumeratorValue(string name, string? values, string? semantics = null, string? notes = null, bool hasComputedValues = false)
        : base(name, semantics, notes) {
        Values = values;
        HasComputedValues = hasComputedValues;
        ParseTypedValues();
    }

    /// <summary>
    /// One or more literal values, joined with ", " when the source lists several. For an HLA 1.3
    /// OMT enumerator that states none, the value its type's <c>(AutoSequence Yes)</c> gives it:
    /// the <c>StartValue</c> (0 when absent) plus its position; otherwise null. A type in which any
    /// enumerator states its own <c>Representation</c> is not numbered, as the values could collide.
    /// </summary>
    public string? Values { get; internal set; }

    /// <summary>
    /// True when <see cref="Values"/> was computed by the library rather than stated in the source: an
    /// HLA 1.3 OMT enumerator numbered by its type's <c>(AutoSequence Yes)</c>. False for every value a
    /// file states.
    /// </summary>
    public bool HasComputedValues { get; internal set; }

    /// <summary>
    /// <see cref="Values"/> as integers, in order. Empty when there are none or when any of them is
    /// not a decimal integer.
    /// </summary>
    public IReadOnlyList<long> NumericValues { get; private set; } = FomReadOnlyList<long>.Empty;

    /// <summary>Computes the typed companion from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() => NumericValues = TypedValueParsers.ParseNumericValues(Values);
}

/// <summary>An array datatype.</summary>
/// <remarks>The typed companions are computed from the raw text when the owning document is sealed.</remarks>
public sealed class ArrayDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal ArrayDataType() {
    }

    /// <summary>Creates an array datatype, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="dataType">The raw element datatype name.</param>
    /// <param name="cardinality">The raw cardinality text; <see cref="Cardinality"/> is parsed from it.</param>
    /// <param name="encoding">The raw encoding; <see cref="EncodingKind"/> is read from it.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public ArrayDataType(string name, string? dataType, string? cardinality, string? encoding, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        DataType = dataType;
        CardinalityText = cardinality;
        Encoding = encoding;
        ParseTypedValues();
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.Array;

    /// <summary>The raw element datatype name.</summary>
    public string? DataType { get; internal set; }

    /// <summary>The parsed cardinality; <see cref="FomCardinality.Text"/> keeps the raw text.</summary>
    public FomCardinality Cardinality { get; private set; }

    /// <summary>The raw encoding, e.g. <c>HLAvariableArray</c>; kept for a <see cref="FomEncodingKind.Custom"/> encoding.</summary>
    public string? Encoding { get; internal set; }

    /// <summary><see cref="Encoding"/> read as an array encoding.</summary>
    public FomEncodingKind EncodingKind { get; private set; }

    /// <summary>The raw cardinality text, as the parsers and mergers set it; <see cref="Cardinality"/> is read from it at seal.</summary>
    internal string? CardinalityText { get; set; }

    /// <summary>Computes the typed companions from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() {
        Cardinality = FomCardinality.Parse(CardinalityText);
        EncodingKind = TypedValueParsers.ParseArrayEncoding(Encoding);
    }
}

public sealed class FixedRecordDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FixedRecordDataType() {
    }

    /// <summary>Creates a fixed record datatype, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="encoding">The raw encoding.</param>
    /// <param name="include">The raw include.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="fields">The fields, in order. They are copied, and each belongs to this record from now on.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="fields"/> holds a null item, or a field already given to another owner or
    /// listed twice.
    /// </exception>
    public FixedRecordDataType(string name, string? encoding, string? include, string? semantics = null, string? notes = null, IEnumerable<RecordField>? fields = null)
        : base(name, semantics, notes) {
        Encoding = encoding;
        Include = include;
        ChildLists.AddOwned(Fields, fields, nameof(fields));
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.FixedRecord;

    public string? Encoding { get; internal set; }
    public string? Include { get; internal set; }
    public FomReadOnlyList<RecordField> Fields { get; } = new();
}

/// <summary>One field of a <see cref="FixedRecordDataType"/>.</summary>
/// <remarks>The typed companion is computed from the raw text when the owning document is sealed.</remarks>
public sealed class RecordField : FomNode {
    /// <summary>Creates an empty field for the parsers and mergers, which fill it through the internal setters.</summary>
    internal RecordField() {
    }

    /// <summary>Creates a record field, to pass to a <see cref="FixedRecordDataType"/> constructor.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="cardinality">The raw cardinality text; <see cref="Cardinality"/> is parsed from it.</param>
    /// <param name="units">The raw units.</param>
    /// <param name="resolution">The raw resolution.</param>
    /// <param name="accuracy">The raw accuracy.</param>
    /// <param name="accuracyCondition">The raw accuracy condition.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public RecordField(
        string name,
        string? dataType,
        string? cardinality,
        string? units,
        string? resolution,
        string? accuracy,
        string? accuracyCondition,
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

    public string? DataType { get; internal set; }

    /// <summary>
    /// The parsed number of values the field holds, e.g. <c>1</c> or <c>3</c> (HLA 1.3 OMT
    /// <c>ComplexComponent</c> only; a 1516 field expresses cardinality through its datatype).
    /// <see cref="FomCardinality.Text"/> keeps the raw text.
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

public sealed class VariantRecordDataType : FomDataType {
    /// <summary>Creates an empty datatype for the parsers and mergers, which fill it through the internal setters.</summary>
    internal VariantRecordDataType() {
    }

    /// <summary>Creates a variant record datatype, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The datatype name.</param>
    /// <param name="discriminant">The raw discriminant name.</param>
    /// <param name="dataType">The raw discriminant datatype name.</param>
    /// <param name="encoding">The raw encoding.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="alternatives">
    /// The alternatives, in order. They are copied, and each belongs to this record from now on.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="alternatives"/> holds a null item, or an alternative already given to
    /// another owner or listed twice.
    /// </exception>
    public VariantRecordDataType(
        string name,
        string? discriminant,
        string? dataType,
        string? encoding,
        string? semantics = null,
        string? notes = null,
        IEnumerable<VariantAlternative>? alternatives = null)
        : base(name, semantics, notes) {
        Discriminant = discriminant;
        DataType = dataType;
        Encoding = encoding;
        ChildLists.AddOwned(Alternatives, alternatives, nameof(alternatives));
    }

    /// <inheritdoc/>
    public override FomDataTypeKind Kind => FomDataTypeKind.VariantRecord;

    public string? Discriminant { get; internal set; }
    public string? DataType { get; internal set; }
    public string? Encoding { get; internal set; }
    public FomReadOnlyList<VariantAlternative> Alternatives { get; } = new();
}

/// <summary>One alternative of a <see cref="VariantRecordDataType"/>.</summary>
/// <remarks>The typed companions are computed from the raw text when the owning document is sealed.</remarks>
public sealed class VariantAlternative : FomNode {
    /// <summary>Creates an empty alternative for the parsers and mergers, which fill it through the internal setters.</summary>
    internal VariantAlternative() {
    }

    /// <summary>Creates a variant alternative, to pass to a <see cref="VariantRecordDataType"/> constructor.</summary>
    /// <param name="name">The alternative name.</param>
    /// <param name="enumerator">The raw enumerator list, e.g. <c>Slack, Taut</c>; <see cref="EnumeratorNames"/> is read from it.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public VariantAlternative(string name, string? enumerator, string? dataType, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Enumerator = enumerator;
        DataType = dataType;
        ParseTypedValues();
    }

    /// <summary>The raw enumerator list, e.g. <c>Slack, Taut</c>.</summary>
    public string? Enumerator { get; internal set; }

    public string? DataType { get; internal set; }

    /// <summary><see cref="Enumerator"/> split on commas and trimmed; blank entries are left out.</summary>
    public IReadOnlyList<string> EnumeratorNames { get; private set; } = FomReadOnlyList<string>.Empty;

    /// <summary>True when <see cref="EnumeratorNames"/> lists <c>HLAother</c> (in any case).</summary>
    public bool IsOther { get; private set; }

    /// <summary>Computes the typed companions from the raw text. Called when the owning document is sealed.</summary>
    internal void ParseTypedValues() {
        var names = TypedValueParsers.ParseEnumeratorNames(Enumerator);
        EnumeratorNames = names;
        IsOther = TypedValueParsers.ListsOther(names);
    }
}
