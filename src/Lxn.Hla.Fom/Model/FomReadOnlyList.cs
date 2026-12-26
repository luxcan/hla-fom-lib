using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Lxn.Hla.Fom.Model;

/// <summary>The read-only list type used for every collection in the model.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>
/// Consumers can read, count, index and enumerate it, but never change it. The library fills it
/// while a document is being read or built; once the document is sealed the list is frozen and
/// never changes again, so it is safe to read from many threads.
/// </remarks>
public sealed class FomReadOnlyList<T> : ReadOnlyCollection<T> {
    private readonly List<T> _items;
    private bool _isFrozen;

    internal FomReadOnlyList()
        : this(new List<T>()) {
    }

    private FomReadOnlyList(List<T> items)
        : base(items) {
        _items = items;
    }

    /// <summary>A shared frozen empty list, for computed values that have no items.</summary>
    internal static FomReadOnlyList<T> Empty { get; } = Frozen(new List<T>());

    /// <summary>Returns an enumerator over the items that does not allocate, so <c>foreach</c> is free.</summary>
    public new List<T>.Enumerator GetEnumerator() => _items.GetEnumerator();

    /// <summary>A frozen list holding <paramref name="items"/>, for values computed when a document is sealed.</summary>
    internal static FomReadOnlyList<T> Frozen(List<T> items) {
        var list = new FomReadOnlyList<T>(items);
        list.Freeze();
        return list;
    }

    internal void Add(T item) {
        ThrowIfFrozen();
        _items.Add(item);
    }

    internal void AddRange(IEnumerable<T> items) {
        ThrowIfFrozen();
        _items.AddRange(items);
    }

    internal void Insert(int index, T item) {
        ThrowIfFrozen();
        _items.Insert(index, item);
    }

    internal void Replace(int index, T item) {
        ThrowIfFrozen();
        _items[index] = item;
    }

    internal void RemoveAt(int index) {
        ThrowIfFrozen();
        _items.RemoveAt(index);
    }

    /// <summary>Makes every later change throw. Called when the owning document is sealed.</summary>
    internal void Freeze() => _isFrozen = true;

    private void ThrowIfFrozen() {
        if (_isFrozen) {
            throw new InvalidOperationException("The list belongs to a sealed document and cannot be changed.");
        }
    }
}
