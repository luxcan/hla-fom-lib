using System.Globalization;
using System.Text;

namespace Lxn.Hla.Fom.Wire.Decoding;

/// <summary>Display text for octets and octet counts, in the invariant culture.</summary>
internal static class OctetText {
    private const string HexDigits = "0123456789abcdef";

    /// <summary>The <paramref name="length"/> octets at <paramref name="offset"/> as lowercase hex without separators.</summary>
    public static string Hex(byte[] data, int offset, int length) {
        var text = new StringBuilder(2 * length);
        for (var index = offset; index < offset + length; index++) {
            text.Append(HexDigits[data[index] >> 4]).Append(HexDigits[data[index] & 0xF]);
        }

        return text.ToString();
    }

    /// <summary>The hex text of <paramref name="length"/> zero octets.</summary>
    public static string Zeros(long length) => new('0', (int)(2 * length));

    /// <summary>For example <c>"4 octets"</c>.</summary>
    public static string Octets(long count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " octet" : " octets");
}
