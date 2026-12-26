using System.Collections.Generic;

namespace Lxn.Hla.Fom.Internal;

/// <summary>A dictionary method that exists in modern .NET but not in netstandard2.0.</summary>
internal static class DictionaryExtensions {
    public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        where TKey : notnull {
        if (dictionary.ContainsKey(key)) {
            return false;
        }

        dictionary.Add(key, value);
        return true;
    }
}
