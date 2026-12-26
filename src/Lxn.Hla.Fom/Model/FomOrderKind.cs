namespace Lxn.Hla.Fom.Model;

/// <summary>The typed reading of an order: <see cref="FomAttribute.Order"/> or <see cref="FomInteractionClass.Order"/>.</summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomOrderKind {
    /// <summary>No order text, or only white space.</summary>
    Unspecified = 0,

    /// <summary><c>Receive</c> (HLA 1.3: <c>receive</c>).</summary>
    Receive = 1,

    /// <summary><c>TimeStamp</c> (HLA 1.3: <c>timestamp</c>).</summary>
    TimeStamp = 2,

    /// <summary>Any other text; the raw order keeps it.</summary>
    Unrecognized = 3,
}
