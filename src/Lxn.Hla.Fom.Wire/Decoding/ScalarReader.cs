using System;
using System.Globalization;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire.Decoding;

/// <summary>
/// Reads scalar octets in their own byte order. Callers check that the octets lie inside the array;
/// nothing here allocates except <see cref="ReadSingle"/>, which the decoder's walk never calls.
/// </summary>
internal static class ScalarReader {
    /// <summary>The UTF-16 byte order mark, U+FEFF, which text leaves out.</summary>
    public const char ByteOrderMark = '\uFEFF';

    /// <summary>
    /// The <paramref name="size"/> octets at <paramref name="offset"/> (at most 8) as an unsigned
    /// number, little-endian when <paramref name="endianness"/> is Little and big-endian otherwise
    /// (a one-octet scalar states no byte order).
    /// </summary>
    public static ulong ReadBits(byte[] data, int offset, int size, Endianness endianness) {
        // UNVERIFIED: IEEE 1516.2-2010 R2. A basic type is read in its own byte order, integers in two's
        // complement and floats in IEEE 754 (implementations agree).
        ulong bits = 0;
        if (endianness == Endianness.Little) {
            for (var index = size - 1; index >= 0; index--) {
                bits = (bits << 8) | data[offset + index];
            }
        } else {
            for (var index = 0; index < size; index++) {
                bits = (bits << 8) | data[offset + index];
            }
        }

        return bits;
    }

    /// <summary>
    /// The integer value of <paramref name="scalar"/> (at most 8 octets) at <paramref name="offset"/>:
    /// sign-extended when it is a signed integer, otherwise its unsigned bit pattern.
    /// </summary>
    public static long ReadInteger(byte[] data, int offset, WireScalarType scalar) {
        var size = scalar.FixedSize!.Value;
        var bits = ReadBits(data, offset, size, scalar.Endianness);
        return IsSigned(scalar) ? SignExtend(bits, size) : unchecked((long)bits);
    }

    /// <summary>
    /// The value <see cref="ReadInteger"/> gives for the octets of an enumerator the FOM numbers
    /// <paramref name="number"/>. Over a signed scalar of n bits a number from 2^(n-1) to 2^n - 1 is the bit
    /// pattern, as HLA 2000 FOMs without unsigned types write it, and reads as a negative value; any other number is
    /// returned as it is. (One above the signed 64-bit maximum never gets here: the enumerator has no numeric value.)
    /// </summary>
    public static long AsRead(long number, WireScalarType scalar) {
        var bits = 8 * scalar.FixedSize!.Value;
        return IsSigned(scalar) && bits < 64 && number >= 1L << (bits - 1) && number < 1L << bits
            ? number - (1L << bits)
            : number;
    }

    /// <summary>A 32-bit signed integer, big-endian: an <c>HLAinteger32BE</c> count.</summary>
    public static int ReadInt32BigEndian(byte[] data, int offset) =>
        unchecked((int)(uint)ReadBits(data, offset, sizeof(int), Endianness.Big));

    /// <summary>A UTF-16 code unit, big-endian.</summary>
    public static char ReadUtf16BigEndian(byte[] data, int offset) => (char)ReadBits(data, offset, sizeof(char), Endianness.Big);

    /// <summary>An IEEE 754 binary64 value.</summary>
    public static double ReadDouble(byte[] data, int offset, Endianness endianness) =>
        BitConverter.Int64BitsToDouble(unchecked((long)ReadBits(data, offset, sizeof(double), endianness)));

    /// <summary>An IEEE 754 binary32 value, through the octets in machine order (netstandard2.0 has no Int32BitsToSingle).</summary>
    public static float ReadSingle(byte[] data, int offset, Endianness endianness) =>
        BitConverter.ToSingle(BitConverter.GetBytes(unchecked((uint)ReadBits(data, offset, sizeof(float), endianness))), 0);

    /// <summary>True when the scalar's values are two's-complement signed integers.</summary>
    public static bool IsSigned(WireScalarType scalar) => scalar.PrimitiveKind == PrimitiveKind.SignedInteger;

    /// <summary>
    /// The decimal text of an integer <see cref="ReadInteger"/> returned for <paramref name="scalar"/>:
    /// signed, or unsigned for an unsigned bit pattern.
    /// </summary>
    public static string Decimal(long value, WireScalarType scalar) =>
        IsSigned(scalar)
            ? value.ToString(CultureInfo.InvariantCulture)
            : unchecked((ulong)value).ToString(CultureInfo.InvariantCulture);

    private static long SignExtend(ulong bits, int size) {
        var unused = 64 - (8 * size);
        return unchecked((long)(bits << unused)) >> unused;
    }
}
