using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>A fixed record (an IEEE 1516 fixed record or an HLA 1.3 complex type) with its fields.</summary>
public sealed class WireRecordType : WireType {
    private readonly Dictionary<string, WireField> _byName = new(NameComparison.Comparer);

    /// <summary>The position of each list by that of its count field; null when no field counts another.</summary>
    private readonly Dictionary<int, int>? _listsByCountField;

    internal WireRecordType(
        FixedRecordDataType dataType,
        List<WireField> fields,
        int? fixedSize,
        int minimumSize,
        int boundary,
        int sizeMultiple,
        bool isPacked,
        string signature,
        WireAssumptions assumptions)
        : base(
            dataType.Name,
            dataType,
            fixedSize,
            minimumSize,
            boundary,
            signature,
            fields.Aggregate(assumptions, (combined, field) => combined | field.Type.Assumptions),
            fields.All(field => field.Type.IsResolved),
            WalkItems.Saturated(fields.Sum(field => 1L + field.Type.ItemsBelow)),
            sizeMultiple) {
        IsPacked = isPacked;
        Fields = new ReadOnlyCollection<WireField>(fields);
        foreach (var field in fields) {
            // The first field of a repeated name keeps it.
            _byName.TryAdd(field.Name, field);
        }

        for (var index = 0; index < fields.Count; index++) {
            if (fields[index].CountFieldIndex is { } counter) {
                _listsByCountField ??= new Dictionary<int, int>();
                _listsByCountField.Add(counter, index);
            }
        }
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Record;

    /// <summary>The fields in declaration order.</summary>
    public IReadOnlyList<WireField> Fields { get; }

    /// <summary>The field with this name, ordinal ignoring case.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="field">The first field of that name, or null.</param>
    /// <returns>True when the record has a field of that name.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetField(string name, [NotNullWhen(true)] out WireField? field) {
        Guard.NotNull(name);

        return _byName.TryGetValue(name, out field);
    }

    /// <summary>True when each field starts right after the one before it (an HLA 1.3 complex type).</summary>
    internal bool IsPacked { get; }

    /// <inheritdoc/>
    internal override bool TakesRemainder => Fields.Count > 0 && Fields[Fields.Count - 1].TakesRemainder;

    /// <summary>The position of the list whose element count field <paramref name="index"/> holds, or -1 for any other field.</summary>
    internal int ListCountedBy(int index) =>
        _listsByCountField is not null && _listsByCountField.TryGetValue(index, out var list) ? list : -1;
}
