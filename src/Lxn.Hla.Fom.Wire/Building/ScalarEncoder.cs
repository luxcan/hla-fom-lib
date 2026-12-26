using System;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;

namespace Lxn.Hla.Fom.Wire.Building;

/// <summary>
/// Writes numbers as scalar octets in the scalar's own byte order, the mirror of <see cref="ScalarReader"/>,
/// with the range checks the builder applies first: a value is never truncated.
/// </summary>
internal static class ScalarEncoder {
    /// <summary>
    /// The scalar an integer is written as at <paramref name="location"/>: an integer, octet or boolean
    /// scalar of at most 8 octets, or an enumeration's representation (R4); null for any other location.
    /// </summary>
    public static WireScalarType? IntegerScalar(WireType location) => location switch {
        // UNVERIFIED: IEEE 1516.2-2010 R4. An enumeration is encoded as its representation (implementations agree).
        WireEnumType enumeration => enumeration.Representation,
        WireScalarType {
            FixedSize: <= sizeof(long),
            PrimitiveKind: PrimitiveKind.SignedInteger or PrimitiveKind.UnsignedInteger or PrimitiveKind.Octet or PrimitiveKind.Boolean,
        } integer => integer,
        _ => null,
    };

    /// <summary>The IEEE 754 binary32 or binary64 scalar at <paramref name="location"/>; null for any other location.</summary>
    public static WireScalarType? FloatScalar(WireType location) =>
        location is WireScalarType { PrimitiveKind: PrimitiveKind.FloatingPoint, FixedSize: sizeof(float) or sizeof(double) } scalar
            ? scalar
            : null;

    /// <summary>True when <paramref name="value"/> fits <paramref name="scalar"/>: two's complement when it is signed, otherwise unsigned.</summary>
    public static bool Fits(WireScalarType scalar, long value) =>
        ScalarReader.IsSigned(scalar)
            ? value >= MinimumSigned(scalar) && value <= MaximumSigned(scalar)
            : value >= 0 && Fits(scalar, unchecked((ulong)value));

    /// <summary>True when <paramref name="value"/> fits <paramref name="scalar"/>.</summary>
    public static bool Fits(WireScalarType scalar, ulong value) =>
        ScalarReader.IsSigned(scalar)
            ? value <= (ulong)MaximumSigned(scalar)
            : value <= MaximumUnsigned(scalar);

    /// <summary>
    /// True when <paramref name="value"/>, as <c>EnumeratorValue.NumericValues</c> and variants keep it,
    /// fits <paramref name="scalar"/>: a value or bit pattern of a signed scalar (<see cref="ScalarReader.AsRead"/>),
    /// otherwise an unsigned value's bit pattern.
    /// </summary>
    public static bool FitsEnumeratorValue(WireScalarType scalar, long value) =>
        ScalarReader.IsSigned(scalar) ? Fits(scalar, ScalarReader.AsRead(value, scalar)) : Fits(scalar, unchecked((ulong)value));

    /// <summary>The range <paramref name="scalar"/> holds, for a finding's Expected text, for example <c>"0 to 255"</c>.</summary>
    public static string Range(WireScalarType scalar) =>
        ScalarReader.IsSigned(scalar)
            ? FormattableString.Invariant($"{MinimumSigned(scalar)} to {MaximumSigned(scalar)}")
            : FormattableString.Invariant($"0 to {MaximumUnsigned(scalar)}");

    /// <summary>The low <see cref="WireType.FixedSize"/> octets of <paramref name="bits"/> in the scalar's byte order.</summary>
    public static byte[] Integer(WireScalarType scalar, ulong bits) {
        var octets = new byte[scalar.FixedSize!.Value];
        WriteBits(octets, 0, octets.Length, scalar.Endianness, bits);
        return octets;
    }

    /// <summary>
    /// <paramref name="value"/> as the binary32 or binary64 value of <paramref name="scalar"/>, which
    /// <see cref="FloatScalar"/> accepted; a binary32 value is rounded to the nearest float.
    /// </summary>
    public static byte[] Float(WireScalarType scalar, double value) {
        // netstandard2.0 has no SingleToInt32Bits: the float's octets are read back in machine order.
        var bits = scalar.FixedSize == sizeof(float)
            ? BitConverter.ToUInt32(BitConverter.GetBytes((float)value), 0)
            : unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        return Integer(scalar, bits);
    }

    /// <summary>True when <paramref name="value"/> lies outside the finite range of <paramref name="scalar"/> (binary32 only).</summary>
    public static bool IsOutsideFloatRange(WireScalarType scalar, double value) =>
        scalar.FixedSize == sizeof(float) && !double.IsInfinity(value) && Math.Abs(value) > float.MaxValue;

    /// <summary>
    /// Writes the low <paramref name="size"/> octets of <paramref name="bits"/> at <paramref name="offset"/>,
    /// little-endian when <paramref name="endianness"/> is Little and big-endian otherwise (a one-octet
    /// scalar states no byte order).
    /// </summary>
    public static void WriteBits(byte[] target, int offset, int size, Endianness endianness, ulong bits) {
        // UNVERIFIED: IEEE 1516.2-2010 R2. A basic type is written in its own byte order, integers in two's
        // complement and floats in IEEE 754 (implementations agree).
        for (var index = 0; index < size; index++) {
            var octet = (byte)(bits >> (8 * index));
            target[endianness == Endianness.Little ? offset + index : offset + size - 1 - index] = octet;
        }
    }

    private static long MinimumSigned(WireScalarType scalar) => scalar.FixedSize == sizeof(long) ? long.MinValue : -(1L << ((8 * scalar.FixedSize!.Value) - 1));

    private static long MaximumSigned(WireScalarType scalar) => scalar.FixedSize == sizeof(long) ? long.MaxValue : (1L << ((8 * scalar.FixedSize!.Value) - 1)) - 1;

    private static ulong MaximumUnsigned(WireScalarType scalar) => scalar.FixedSize == sizeof(long) ? ulong.MaxValue : (1UL << (8 * scalar.FixedSize!.Value)) - 1;
}
