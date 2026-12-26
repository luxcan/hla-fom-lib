namespace Lxn.Hla.Fom.Model;

/// <summary>A row of the synchronization point table.</summary>
public sealed class FomSynchronization : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomSynchronization() {
    }

    /// <summary>Creates a synchronization point row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The synchronization point label.</param>
    /// <param name="capability">The raw capability.</param>
    /// <param name="dataType">The raw tag datatype name.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomSynchronization(string name, string? capability = null, string? dataType = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Capability = capability;
        DataType = dataType;
    }

    public string? Capability { get; internal set; }
    public string? DataType { get; internal set; }
}
