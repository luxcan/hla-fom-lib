using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Compares objects by reference; the BCL type of this name is not in netstandard2.0.</summary>
internal sealed class ReferenceEqualityComparer : IEqualityComparer<object?> {
    public static ReferenceEqualityComparer Instance { get; } = new();

    private ReferenceEqualityComparer() {
    }

    public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

    public int GetHashCode(object? obj) => RuntimeHelpers.GetHashCode(obj);
}
