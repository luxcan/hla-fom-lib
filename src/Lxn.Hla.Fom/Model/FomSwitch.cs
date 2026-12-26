namespace Lxn.Hla.Fom.Model;

/// <summary>A row of the switches table.</summary>
public sealed class FomSwitch : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomSwitch() {
    }

    /// <summary>Creates a switch row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The switch name.</param>
    /// <param name="isEnabled">The raw enabled flag.</param>
    /// <param name="resignSwitch">The raw resign switch.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomSwitch(string name, string? isEnabled = null, string? resignSwitch = null, string? semantics = null, string? notes = null)
        : base(name, semantics, notes) {
        IsEnabled = isEnabled;
        ResignSwitch = resignSwitch;
    }

    public string? IsEnabled { get; internal set; }
    public string? ResignSwitch { get; internal set; }
}
