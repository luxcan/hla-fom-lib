namespace Lxn.Hla.Fom.Wire;

/// <summary>The text encoding of a <see cref="WireStringType"/>. Values are explicit and never renumbered.</summary>
public enum WireTextEncoding {
    /// <summary><c>HLAASCIIstring</c>: one octet per character, ISO 8859-1 (R10).</summary>
    Latin1 = 0,

    /// <summary><c>HLAunicodeString</c>: UTF-16BE code units, no byte order mark (R11).</summary>
    Utf16BigEndian = 1,
}
