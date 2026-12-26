using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Walks a class tree without recursion.</summary>
internal static class TreeWalk {
    /// <summary>
    /// Makes a class forest a tree: walks it in pre-order and removes every link to a class that
    /// already has its place, so each class appears once and none is its own ancestor.
    /// </summary>
    /// <param name="roots">The root list. A root already placed under an earlier root is removed from it.</param>
    /// <param name="children">Reads a class's children; links are removed from this list.</param>
    /// <param name="place">Called once per class in pre-order with its parent (null for a root) and depth.</param>
    /// <param name="dropped">
    /// Called for each removed link with the parent (null for the root list), the class, and true
    /// when the link closed a cycle (the class is an ancestor of that parent) rather than repeating
    /// a class placed elsewhere.
    /// </param>
    /// <returns>Every class in pre-order: the same order <see cref="PreOrder{T}(IEnumerable{T}, Func{T, IReadOnlyList{T}})"/> gives.</returns>
    /// <remarks>
    /// The first place a class is found wins, as in <see cref="PreOrder{T}(IEnumerable{T}, Func{T, IReadOnlyList{T}})"/>.
    /// A null root or child is removed from its list without a call to <paramref name="dropped"/>,
    /// as <see cref="PreOrder{T}(IEnumerable{T}, Func{T, IReadOnlyList{T}})"/> skips it.
    /// An explicit path replaces recursion, so a deep tree cannot overflow the call stack.
    /// </remarks>
    public static List<T> PruneToTree<T>(
        FomReadOnlyList<T> roots,
        Func<T, FomReadOnlyList<T>> children,
        Action<T, T?, int> place,
        Action<T?, T, bool> dropped)
        where T : class {
        var order = new List<T>();
        var placed = new HashSet<T>(ReferenceEqualityComparer.Instance);
        var onPath = new HashSet<T>(ReferenceEqualityComparer.Instance);
        var path = new List<T>();
        var nextChild = new List<int>();

        var r = 0;
        while (r < roots.Count) {
            var root = roots[r];
            if (root is null) {
                roots.RemoveAt(r);
                continue;
            }

            if (!placed.Add(root)) {
                dropped(null, root, false);
                roots.RemoveAt(r);
                continue;
            }

            r++;
            place(root, null, 0);
            order.Add(root);
            path.Add(root);
            nextChild.Add(0);
            onPath.Add(root);

            while (path.Count > 0) {
                var top = path.Count - 1;
                var node = path[top];
                var below = children(node);
                if (nextChild[top] >= below.Count) {
                    onPath.Remove(node);
                    path.RemoveAt(top);
                    nextChild.RemoveAt(top);
                    continue;
                }

                var child = below[nextChild[top]];
                if (child is null) {
                    below.RemoveAt(nextChild[top]);
                    continue;
                }

                if (!placed.Add(child)) {
                    dropped(node, child, onPath.Contains(child));
                    below.RemoveAt(nextChild[top]);
                    continue;
                }

                nextChild[top]++;
                place(child, node, path.Count);
                order.Add(child);
                path.Add(child);
                nextChild.Add(0);
                onPath.Add(child);
            }
        }

        return order;
    }

    /// <summary>
    /// Yields <paramref name="root"/> and every node below it in pre-order, children in list order.
    /// </summary>
    /// <remarks>See <see cref="PreOrder{T}(IEnumerable{T}, Func{T, IReadOnlyList{T}})"/>.</remarks>
    public static IEnumerable<T> PreOrder<T>(T root, Func<T, IReadOnlyList<T>> children) where T : class =>
        PreOrder(new[] { root }, children);

    /// <summary>
    /// Yields each of <paramref name="roots"/> and every node below it in pre-order, roots and
    /// children in list order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An explicit stack replaces nested iterators, so the depth of the tree costs stack entries
    /// rather than one nested enumerator per level, and a deep tree cannot overflow the call stack.
    /// </para>
    /// <para>
    /// One visited set, by reference as in <c>FomInheritance</c>, spans every root: a node reached
    /// twice — shared between two roots, listed as a root and as a child, or made its own descendant
    /// by a malformed document — is yielded once, and a cycle stops instead of walking for ever.
    /// </para>
    /// <para>
    /// Null roots and null children are skipped. A node's children are read once, when the node is
    /// yielded and the caller asks for the next one, and copied onto the stack: later changes to
    /// that list do not affect the walk, and making them mid-walk does not throw. The roots are
    /// enumerated as the walk goes, so changing that collection mid-walk is the caller's concern.
    /// </para>
    /// </remarks>
    public static IEnumerable<T> PreOrder<T>(IEnumerable<T> roots, Func<T, IReadOnlyList<T>> children) where T : class {
        var pending = new Stack<T>();
        var visited = new HashSet<T>(ReferenceEqualityComparer.Instance);

        foreach (var root in roots) {
            if (root is not null) {
                pending.Push(root);
            }

            while (pending.Count > 0) {
                var node = pending.Pop();
                if (!visited.Add(node)) {
                    continue;
                }

                yield return node;

                var below = children(node);
                for (var i = below.Count - 1; i >= 0; i--) {
                    if (below[i] is not null) {
                        pending.Push(below[i]);
                    }
                }
            }
        }
    }
}
