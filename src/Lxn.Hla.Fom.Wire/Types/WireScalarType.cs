using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// A basic or simple type: <see cref="WireType.FixedSize"/> octets with a byte order and an
/// interpretation. A simple type keeps its own <see cref="WireType.Name"/> and
/// <see cref="WireType.DataType"/> and takes everything else from its representation.
/// </summary>
/// <remarks>
/// <see cref="WireType.FixedSize"/> is always set and <see cref="WireType.Boundary"/> equals it (R2), rounded
/// up to the next power of two when it is not one (R2a: 3 octets have boundary 4).
/// </remarks>
public sealed class WireScalarType : WireType {
    internal WireScalarType(
        string name,
        FomDataType dataType,
        int size,
        Endianness endianness,
        PrimitiveKind? primitiveKind,
        WireAssumptions assumptions)
        : base(name, dataType, size, size, Alignment.BoundaryOf(size), TypeSignature.OfScalar(size, endianness, primitiveKind), assumptions, isResolved: true) {
        Endianness = endianness;
        PrimitiveKind = primitiveKind;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Scalar;

    /// <summary>
    /// Big or Little; Unspecified only when the size is one octet. Decoded and built in this order.
    /// When the FOM states none for a wider type, Big with <see cref="WireAssumptions.ByteOrderAssumed"/>.
    /// </summary>
    public Endianness Endianness { get; }

    /// <summary>
    /// What the bits mean: the basic type's own kind, the MIM or HLA 1.3 primitive of the same
    /// name, or Wire's internal name table (<see cref="WireAssumptions.InterpretationFromName"/>).
    /// Null means unknown: the value is kept as octets only.
    /// </summary>
    public PrimitiveKind? PrimitiveKind { get; }
}
