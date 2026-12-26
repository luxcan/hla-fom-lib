namespace Lxn.Hla.Fom.Model;

/// <summary>The typed reading of an <see cref="ArrayDataType.Encoding"/>.</summary>
/// <remarks>
/// Arrays only. If record encodings are added later, they take the next free values after
/// <see cref="Custom"/>. Applications store the values as integers: once released, never renumber
/// or reorder them.
/// </remarks>
public enum FomEncodingKind {
    /// <summary>No encoding text, or only white space.</summary>
    Unspecified = 0,

    /// <summary><c>HLAfixedArray</c>.</summary>
    HlaFixedArray = 1,

    /// <summary><c>HLAvariableArray</c>.</summary>
    HlaVariableArray = 2,

    /// <summary>Any other encoding name; <see cref="ArrayDataType.Encoding"/> keeps it.</summary>
    Custom = 3,
}
