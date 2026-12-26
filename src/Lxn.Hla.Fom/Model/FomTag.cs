namespace Lxn.Hla.Fom.Model;

/// <summary>One of the OMT tag slots (updateReflectTag, sendReceiveTag, …).</summary>
public sealed class FomTag : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomTag() {
    }

    /// <summary>Creates a tag row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The tag slot name.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomTag(string name, string? dataType = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        DataType = dataType;
    }

    public string? DataType { get; internal set; }
}
