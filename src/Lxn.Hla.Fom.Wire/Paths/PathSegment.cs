using System.Collections.Generic;

namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>One segment of a field path: a name, empty only for a leading subscript, and its subscripts.</summary>
internal sealed class PathSegment {
    public PathSegment(string name, IReadOnlyList<int> indexes) {
        Name = name;
        Indexes = indexes;
    }

    /// <summary>The name as spelt in the path.</summary>
    public string Name { get; }

    /// <summary>The subscripts after the name, in order (<c>a[1][2]</c> has 1 and 2).</summary>
    public IReadOnlyList<int> Indexes { get; }
}
