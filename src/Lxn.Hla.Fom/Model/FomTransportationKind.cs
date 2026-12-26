namespace Lxn.Hla.Fom.Model;

/// <summary>
/// The typed reading of a transportation: <see cref="FomAttribute.Transportation"/> or
/// <see cref="FomInteractionClass.Transportation"/>.
/// </summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomTransportationKind {
    /// <summary>No transportation text, or only white space.</summary>
    Unspecified = 0,

    /// <summary><c>HLAreliable</c> (HLA 1.3: <c>reliable</c>).</summary>
    Reliable = 1,

    /// <summary><c>HLAbestEffort</c> (HLA 1.3: <c>best_effort</c>).</summary>
    BestEffort = 2,

    /// <summary>
    /// Any other name: normally a transportation type the document lists in
    /// <see cref="FomDocument.Transportations"/>. The raw transportation keeps it.
    /// </summary>
    Custom = 3,
}
