namespace Lxn.Hla.Fom.Model;

/// <summary>The shape of a <see cref="FomCardinality"/>.</summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomCardinalityKind {
    /// <summary>No cardinality text, or only white space.</summary>
    Unspecified = 0,

    /// <summary>A fixed element count, such as <c>3</c>; <see cref="FomCardinality.Minimum"/> equals <see cref="FomCardinality.Maximum"/>.</summary>
    Fixed = 1,

    /// <summary><c>Dynamic</c>: the count is carried with the value.</summary>
    Dynamic = 2,

    /// <summary>A bounded range such as <c>[1..10]</c>, or an open one such as <c>1+</c> (no <see cref="FomCardinality.Maximum"/>).</summary>
    Range = 3,

    /// <summary>Any other text, including a multi-dimensional cardinality; <see cref="FomCardinality.Text"/> keeps it.</summary>
    Unrecognized = 4,
}
