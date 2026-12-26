using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// What a class actually has, once inheritance is applied: the members it declares itself, and the
/// ones it gets from its ancestors.
/// </summary>
/// <remarks>
/// <para>
/// This is the single statement of a rule every consumer has to agree on: a member list, a count
/// and a lookup on the same class must never disagree about which members it has. The classes
/// expose it as <see cref="FomObjectClass.EffectiveAttributes"/> and
/// <see cref="FomInteractionClass.EffectiveParameters"/>.
/// </para>
/// <para>
/// Inheritance in the OMT is by name. Ancestors are walked root-first and a name already seen is
/// skipped, so a member redeclared on a subclass is counted once, against the ancestor that
/// introduced it, and keeps that ancestor's position in the list: a subclass that redeclares
/// <c>privilegeToDelete</c> has not gained an attribute. Ordinal comparison, because HLA names are
/// case-sensitive identifiers.
/// </para>
/// </remarks>
internal static class FomInheritance {
    /// <summary>Every member <paramref name="self"/> has, inherited ones first, each paired with the class that introduced it.</summary>
    /// <typeparam name="TOwner">The class type: object class or interaction class.</typeparam>
    /// <typeparam name="TMember">The member type: attribute or parameter.</typeparam>
    /// <typeparam name="TEffective">The pair of owner and member handed to callers.</typeparam>
    /// <param name="self">The class whose effective members are wanted.</param>
    /// <param name="parent">Reads a class's superclass.</param>
    /// <param name="members">Reads the members a class declares itself.</param>
    /// <param name="name">Reads a member's name, which is what inheritance is keyed on.</param>
    /// <param name="pair">Makes the value handed out for a member and the class that introduced it.</param>
    /// <returns>The members in inheritance order, with an ordinal index by name.</returns>
    public static EffectiveMembers<TEffective> Collect<TOwner, TMember, TEffective>(
        TOwner self,
        Func<TOwner, TOwner?> parent,
        Func<TOwner, IReadOnlyList<TMember>> members,
        Func<TMember, string> name,
        Func<TOwner, TMember, TEffective> pair)
        where TOwner : class
        where TEffective : class {
        var items = new List<TEffective>();
        var byName = new Dictionary<string, TEffective>(StringComparer.Ordinal);

        foreach (var owner in RootFirstChain(self, parent)) {
            foreach (var member in members(owner)) {
                var key = name(member);
                if (!byName.ContainsKey(key)) {
                    var effective = pair(owner, member);
                    items.Add(effective);
                    byName.Add(key, effective);
                }
            }
        }

        return new EffectiveMembers<TEffective>(FomReadOnlyList<TEffective>.Frozen(items), byName);
    }

    /// <summary>
    /// The chain from the root down to <paramref name="node"/>, ending with it.
    /// </summary>
    /// <remarks>
    /// Climbs <c>Parent</c> and reverses, rather than searching down from the roots. A sealed
    /// document has no cycles, but a document still being assembled may; the visited set makes the
    /// climb stop there instead of walking for ever.
    /// </remarks>
    private static List<T> RootFirstChain<T>(T node, Func<T, T?> parent) where T : class {
        var chain = new List<T> { node };
        var visited = new HashSet<T>(ReferenceEqualityComparer.Instance) { node };

        for (var current = parent(node); current is not null && visited.Add(current); current = parent(current)) {
            chain.Add(current);
        }

        chain.Reverse();
        return chain;
    }
}
