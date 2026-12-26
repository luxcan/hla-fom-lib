namespace Lxn.Hla.Fom.Model;

/// <summary>What the bits of a standard basic type or HLA 1.3 primitive mean.</summary>
public enum PrimitiveKind {
    /// <summary>A two's-complement signed integer.</summary>
    SignedInteger = 0,

    /// <summary>An unsigned integer.</summary>
    UnsignedInteger = 1,

    /// <summary>An IEEE 754 floating-point number.</summary>
    FloatingPoint = 2,

    /// <summary>Uninterpreted bytes (<c>HLAoctet</c>, <c>HLAoctetPair*</c>, the 1.3 <c>octet</c>).</summary>
    Octet = 3,

    /// <summary>A character.</summary>
    Character = 4,

    /// <summary>A true/false value.</summary>
    Boolean = 5,

    /// <summary>A run of characters of unstated length.</summary>
    CharacterString = 6,
}
