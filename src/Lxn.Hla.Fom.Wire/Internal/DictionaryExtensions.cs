using System.Collections.Generic;

namespace Lxn.Hla.Fom.Wire.Internal;

/// <summary>
/// A dictionary method that exists in modern .NET but not in netstandard2.0. Lxn.Hla.Fom has the
/// same helper internally; Wire uses only its public surface, so it keeps its own.
/// </summary>
internal static class DictionaryExtensions {
    /// <summary>Adds the entry unless the key is already present; the earlier entry is kept.</summary>
    /// <returns>True when the entry was added.</returns>
    public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        where TKey : notnull {
        if (dictionary.ContainsKey(key)) {
            return false;
        }

        dictionary.Add(key, value);
        return true;
    }
}
