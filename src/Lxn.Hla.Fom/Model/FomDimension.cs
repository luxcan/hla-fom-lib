namespace Lxn.Hla.Fom.Model;

/// <summary>A normalisation/routing dimension (1516 only).</summary>
public sealed class FomDimension : FomNode {
    /// <summary>Creates an empty row for the parsers and mergers, which fill it through the internal setters.</summary>
    internal FomDimension() {
    }

    /// <summary>Creates a dimension row, to add to a <see cref="FomDocumentBuilder"/>.</summary>
    /// <param name="name">The dimension name.</param>
    /// <param name="dataType">The raw datatype name.</param>
    /// <param name="upperBound">The raw upper bound.</param>
    /// <param name="normalization">The raw normalization function.</param>
    /// <param name="value">The raw default value.</param>
    /// <param name="semantics">The semantics text.</param>
    /// <param name="notes">The note references.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public FomDimension(
        string name,
        string? dataType = null,
        string? upperBound = null,
        string? normalization = null,
        string? value = null,
        string? semantics = null,
        string? notes = null)
        : base(name, semantics, notes) {
        DataType = dataType;
        UpperBound = upperBound;
        Normalization = normalization;
        Value = value;
    }

    public string? DataType { get; internal set; }
    public string? UpperBound { get; internal set; }
    public string? Normalization { get; internal set; }
    public string? Value { get; internal set; }
}
