using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>One field of a <see cref="WireRecordType"/>. Immutable, like the type that owns it.</summary>
public sealed class WireField {
    internal WireField(string name, WireType type, int? offset, int? countFieldIndex = null, CountRule countRule = CountRule.Elements, bool isOffBoundary = false) {
        Name = name;
        Type = type;
        Offset = offset;
        CountFieldIndex = countFieldIndex;
        CountRule = countRule;
        IsOffBoundary = isOffBoundary;
    }

    /// <summary>The field name.</summary>
    public string Name { get; }

    /// <summary>The field's type: a synthesised array for an HLA 1.3 component whose cardinality changes its shape.</summary>
    public WireType Type { get; }

    /// <summary>
    /// The offset from the start of the record: after padding to the field's boundary, or, in an HLA 1.3
    /// complex type, right after the field before it. Null once an earlier field has a variable size.
    /// </summary>
    public int? Offset { get; }

    /// <summary>
    /// The position in the record of the earlier field that holds this list's element count or length (a RPR count
    /// note, a cardinality that names it, or a RPR 1.0 note); null for every other field. That field is an unsigned scalar of at most 4 octets at a known offset.
    /// </summary>
    internal int? CountFieldIndex { get; }

    /// <summary>What the field at <see cref="CountFieldIndex"/> states about this list; Elements when there is none.</summary>
    internal CountRule CountRule { get; }

    /// <summary>
    /// True when some value has the field off its natural boundary, measured from the start of the
    /// record; only in a packed record. The signature marks it.
    /// </summary>
    internal bool IsOffBoundary { get; }

    /// <summary>True when the field takes every octet left in the record's region; a list with a count field does not.</summary>
    internal bool TakesRemainder => CountFieldIndex is null && Type.TakesRemainder;
}
