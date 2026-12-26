using System.Collections.Generic;
using System.Linq;

namespace Lxn.Hla.Fom.Wire.Building;

/// <summary>
/// What a <see cref="WireValueBuilder"/> holds for one location of the value: raw octets that stand
/// for the whole location, or the parts set below it. Mutable; a builder owns its nodes.
/// </summary>
/// <remarks>
/// The parts mirror the path steps: a record's fields, an array's elements and a variant's
/// record-payload fields by position; a variant's discriminant and non-record payload on their own.
/// Setting octets drops the parts, and setting a part drops the octets: the last write wins.
/// </remarks>
internal sealed class BuildNode {
    private Dictionary<int, BuildNode>? _children;

    /// <summary>The octets set for the whole location, written as they are; null when its parts are set instead.</summary>
    public byte[]? Octets { get; private set; }

    /// <summary>For a variant, the discriminant set by path; null when the chosen alternative's value is written.</summary>
    public BuildNode? Discriminant { get; set; }

    /// <summary>For a variant, its non-record payload.</summary>
    public BuildNode? Payload { get; set; }

    /// <summary>The highest field position or element index set below this node, or -1 when none is.</summary>
    public int HighestIndex => _children is { Count: > 0 } children ? children.Keys.Max() : -1;

    /// <summary>The fields or elements set below this node, in no order.</summary>
    public IEnumerable<BuildNode> Children => _children?.Values ?? Enumerable.Empty<BuildNode>();

    /// <summary>The part at <paramref name="index"/> (a field position or an element index), or null.</summary>
    public BuildNode? Child(int index) => _children is not null && _children.TryGetValue(index, out var child) ? child : null;

    /// <summary>The part at <paramref name="index"/>, created when it does not exist.</summary>
    public BuildNode GetOrAddChild(int index) {
        _children ??= new Dictionary<int, BuildNode>();
        if (!_children.TryGetValue(index, out var child)) {
            child = new BuildNode();
            _children.Add(index, child);
        }

        return child;
    }

    /// <summary>Sets octets for the whole location, dropping every part set below it.</summary>
    public void SetOctets(byte[] octets) {
        Octets = octets;
        _children = null;
        Discriminant = null;
        Payload = null;
    }

    /// <summary>Drops octets set for the whole location, because a part below it is being set.</summary>
    public void ClearOctets() => Octets = null;

    /// <summary>Drops the fields, elements and payload set below this node; a variant's discriminant stays.</summary>
    public void ClearParts() {
        _children = null;
        Payload = null;
    }
}
