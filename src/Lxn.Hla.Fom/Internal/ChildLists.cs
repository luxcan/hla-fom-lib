using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Copies the child lists handed to the public element constructors into the element's own lists.</summary>
internal static class ChildLists {
    /// <summary>
    /// Copies <paramref name="items"/> into <paramref name="target"/> in order and makes the new
    /// owner the only owner of each item.
    /// </summary>
    /// <param name="target">The owner's list.</param>
    /// <param name="items">The caller's items; null means none. Enumerated once.</param>
    /// <param name="parameterName">The constructor parameter, for the exception.</param>
    /// <exception cref="ArgumentException">
    /// An item is null, already belongs to another owner, or is listed twice. Nothing is copied or
    /// claimed then.
    /// </exception>
    public static void AddOwned<T>(FomReadOnlyList<T> target, IEnumerable<T>? items, string parameterName)
        where T : FomNode {
        if (items is null) {
            return;
        }

        var copy = new List<T>(items);
        var seen = new HashSet<T>(ReferenceEqualityComparer.Instance);
        foreach (var item in copy) {
            if (item is null) {
                throw new ArgumentException("The list holds a null item.", parameterName);
            }

            if (item.IsOwned) {
                throw new ArgumentException(
                    $"'{item.Name}' already belongs to another element, builder or document; each item has one owner.",
                    parameterName);
            }

            if (!seen.Add(item)) {
                throw new ArgumentException($"'{item.Name}' is listed twice.", parameterName);
            }
        }

        foreach (var item in copy) {
            item.MarkOwned();
        }

        target.AddRange(copy);
    }

    /// <summary>Copies <paramref name="names"/> into <paramref name="target"/> in order.</summary>
    /// <param name="target">The owner's list.</param>
    /// <param name="names">The caller's names; null means none. Enumerated once.</param>
    /// <param name="parameterName">The constructor parameter, for the exception.</param>
    /// <exception cref="ArgumentException">A name is null. Nothing is copied then.</exception>
    public static void AddNames(FomReadOnlyList<string> target, IEnumerable<string>? names, string parameterName) {
        if (names is null) {
            return;
        }

        var copy = new List<string>(names);
        if (copy.Contains(null!)) {
            throw new ArgumentException("The list holds a null name.", parameterName);
        }

        target.AddRange(copy);
    }
}
