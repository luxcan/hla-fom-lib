using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// The effective members of one class, in inheritance order, with an index by name. Never changes
/// once built, so a sealed class can cache it and share it between threads.
/// </summary>
/// <typeparam name="T">The effective member type.</typeparam>
internal sealed class EffectiveMembers<T>
    where T : class {
    private readonly Dictionary<string, T> _byName;

    public EffectiveMembers(FomReadOnlyList<T> items, Dictionary<string, T> byName) {
        Items = items;
        _byName = byName;
    }

    /// <summary>The members, inherited ones first.</summary>
    public FomReadOnlyList<T> Items { get; }

    /// <summary>Finds a member by name, ordinal.</summary>
    public bool TryGet(string name, [NotNullWhen(true)] out T? member) => _byName.TryGetValue(name, out member);
}
