namespace Lxn.Hla.Fom.Model;

/// <summary>A row of the notes table.</summary>
public sealed class FomNote : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomNote() {
    }

    /// <summary>Creates a note row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The note name.</param>
    /// <param name="label">The note label.</param>
    /// <param name="text">The note text.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomNote(string name, string? label = null, string? text = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Label = label;
        Text = text;
    }

    public string? Label { get; internal set; }
    public string? Text { get; internal set; }
}
