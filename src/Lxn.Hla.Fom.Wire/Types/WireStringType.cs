using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// <c>HLAASCIIstring</c> or <c>HLAunicodeString</c>, recognised by name (the array's, or an
/// <c>HLAvariableArray</c> element named <c>HLAASCIIchar</c> or <c>HLAunicodeChar</c>), never by
/// element shape, with <see cref="WireArrayType.Layout"/> VariableCounted and
/// <see cref="WireType.Boundary"/> 4; or a RPR FOM null-terminated string, with Layout NullTerminated
/// and Boundary 1.
/// </summary>
public sealed class WireStringType : WireArrayType {
    internal WireStringType(string name, FomDataType dataType, WireType elementType, ArrayGeometry geometry, WireTextEncoding textEncoding, WireAssumptions assumptions)
        : base(name, dataType, elementType, geometry, TypeSignature.OfString(textEncoding, geometry.Layout), assumptions) {
        TextEncoding = textEncoding;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.CharacterString;

    /// <summary>Latin1 (count in octets; every null-terminated string) or Utf16BigEndian (count in UTF-16 code units, no byte order mark).</summary>
    public WireTextEncoding TextEncoding { get; }
}
