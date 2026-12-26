using System.Collections.ObjectModel;

namespace Lxn.Hla.Fom.Internal;

/// <summary>A mutable list that refuses null items, for the lists builders hand out.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class NonNullCollection<T> : Collection<T>
    where T : class {
    /// <exception cref="System.ArgumentNullException"><paramref name="item"/> is null.</exception>
    protected override void InsertItem(int index, T item) {
        Guard.NotNull(item);
        base.InsertItem(index, item);
    }

    /// <exception cref="System.ArgumentNullException"><paramref name="item"/> is null.</exception>
    protected override void SetItem(int index, T item) {
        Guard.NotNull(item);
        base.SetItem(index, item);
    }
}
