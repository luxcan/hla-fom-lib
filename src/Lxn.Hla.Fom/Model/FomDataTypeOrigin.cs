namespace Lxn.Hla.Fom.Model;

/// <summary>Where a <see cref="FomDataType"/> came from.</summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomDataTypeOrigin {
    /// <summary>Parsed from, or built into, a document.</summary>
    Document = 0,

    /// <summary>From the IEEE 1516 standard MIM catalogue.</summary>
    StandardMim = 1,

    /// <summary>From the HLA 1.3 primitive catalogue.</summary>
    Hla13Primitive = 2,
}
