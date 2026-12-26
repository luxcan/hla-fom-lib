using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Indexes nodes by name.</summary>
internal static class NameIndex {
    /// <summary>
    /// The nodes by their name, compared ordinally as HLA names are. A file may repeat a name; the
    /// first node that carries it is the one found, as in every other lookup of the model.
    /// </summary>
    public static Dictionary<string, T> FirstByName<T>(IReadOnlyList<T> nodes) where T : FomNode {
        var index = new Dictionary<string, T>(nodes.Count, StringComparer.Ordinal);
        foreach (var node in nodes) {
            index.TryAdd(node.Name, node);
        }

        return index;
    }
}
