using System;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// The conventions and unverified rules a type's layout rests on, combined over every type
/// reachable from it. Values are explicit and never renumbered; there is deliberately no combined
/// default constant.
/// </summary>
[Flags]
public enum WireAssumptions {
    /// <summary>Laid out by verified or agreed rules only.</summary>
    None = 0,

    /// <summary>A multi-octet basic type had no stated byte order; big-endian was used.</summary>
    ByteOrderAssumed = 1,

    /// <summary>A basic type's interpretation came from Wire's internal name table.</summary>
    InterpretationFromName = 2,

    /// <summary>An HLA 1.3 enumeration's width came from its name: an EnumNN suffix, <c>RPRboolean</c> (8 bits), or the 32-bit default.</summary>
    EnumWidthFromName = 4,

    /// <summary>
    /// An array takes its count from the remaining octets (<c>RPRlengthlessArray</c> with a Dynamic
    /// or range cardinality, or an HLA 1.3 member or component cardinality such as <c>0+</c> or <c>1+</c>).
    /// A list keeps the flag of its type in a record where an earlier field gives its count or length.
    /// </summary>
    LengthFromBuffer = 8,

    /// <summary>An HLA 1.3 member or component cardinality made a fixed array.</summary>
    Hla13Cardinality = 16,

    /// <summary>An HLA 1.3 complex type was laid out exactly as listed, with no padding the FOM does not list.</summary>
    Hla13ExactPacking = 32,

    /// <summary>An IEEE 1516 array with no encoding was taken as <c>HLAfixedArray</c> from its fixed cardinality.</summary>
    ArrayEncodingInferred = 64,

    /// <summary>A rule not yet checked against the standard's text shaped the layout (variant padding R9, odd basic sizes R2a).</summary>
    UnverifiedLayoutRule = 128,

    /// <summary>
    /// A convention of the RPR FOM (SISO-STD-001-2015) shaped the layout: a null-terminated string,
    /// padding to a boundary, a list whose count or length another field gives, a variant record that states its payload's
    /// size, or an HLA 1.3 complex type that stands
    /// for a variant record or an array.
    /// </summary>
    RprEncoding = 256,
}
