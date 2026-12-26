namespace Lxn.Hla.Fom.Model;

/// <summary>Byte order of a multi-byte value on the wire.</summary>
public enum Endianness {
    /// <summary>Not stated.</summary>
    Unspecified = 0,

    /// <summary>Most significant byte first.</summary>
    Big = 1,

    /// <summary>Least significant byte first.</summary>
    Little = 2,
}
