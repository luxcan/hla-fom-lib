namespace Lxn.Hla.Fom.Wire;

/// <summary>Which subclass a <see cref="WireType"/> is. Values are explicit and never renumbered.</summary>
public enum WireTypeKind {
    /// <summary>A <see cref="WireUnresolvedType"/>.</summary>
    Unresolved = 0,

    /// <summary>A <see cref="WireScalarType"/> (basic and simple types).</summary>
    Scalar = 1,

    /// <summary>A <see cref="WireEnumType"/>.</summary>
    Enumerated = 2,

    /// <summary>
    /// A <see cref="WireStringType"/> (also a <see cref="WireArrayType"/>). "String" is avoided as a
    /// member name (CA1720), as in <see cref="Model.PrimitiveKind"/>.
    /// </summary>
    CharacterString = 3,

    /// <summary>A <see cref="WireArrayType"/>.</summary>
    Array = 4,

    /// <summary>A <see cref="WireRecordType"/>.</summary>
    Record = 5,

    /// <summary>A <see cref="WireVariantType"/>.</summary>
    Variant = 6,
}
