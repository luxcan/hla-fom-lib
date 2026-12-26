namespace Lxn.Hla.Fom.Model;

/// <summary>A row of the transportation table.</summary>
public sealed class FomTransportation : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomTransportation() {
    }

    /// <summary>Creates a transportation row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The transportation name.</param>
    /// <param name="reliable">The raw reliable flag.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomTransportation(string name, string? reliable = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Reliable = reliable;
    }

    public string? Reliable { get; internal set; }
}
