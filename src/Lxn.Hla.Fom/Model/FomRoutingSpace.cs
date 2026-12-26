using System.Collections.Generic;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>An HLA 1.3 routing space, declared in the FED <c>(spaces …)</c> block.</summary>
public sealed class FomRoutingSpace : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomRoutingSpace() {
    }

    /// <summary>Creates a routing space, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The routing space name.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <param name="dimensions">The dimension names, in order; they are copied.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="System.ArgumentException"><paramref name="dimensions"/> holds a null item.</exception>
    public FomRoutingSpace(string name, string? semantics = null, string? notes = null, IEnumerable<string>? dimensions = null)
        : base(name, semantics, notes) {
        ChildLists.AddNames(Dimensions, dimensions, nameof(dimensions));
    }

    public FomReadOnlyList<string> Dimensions { get; } = new();
}
