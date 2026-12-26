namespace Lxn.Hla.Fom.Model;

/// <summary>A row of the update rate table.</summary>
public sealed class FomUpdateRate : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomUpdateRate() {
    }

    /// <summary>Creates an update rate row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The update rate name.</param>
    /// <param name="rate">The raw rate.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomUpdateRate(string name, string? rate = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        Rate = rate;
    }

    public string? Rate { get; internal set; }
}
