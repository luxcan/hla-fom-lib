using System;
using System.Collections.Generic;
using System.Globalization;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// What a variant's discriminant can be, and how an alternative's enumerator name maps to its
/// values: through the enumeration, or, for a non-standard FOM with an integer discriminant, by
/// reading the name as a decimal integer.
/// </summary>
internal static class Discriminants {
    /// <summary>
    /// True for an enumeration whose values are all known, or a signed or unsigned integer scalar of
    /// at most 8 octets (non-standard FOMs).
    /// </summary>
    public static bool CanSelect(WireType discriminant) => discriminant switch {
        WireEnumType enumeration => enumeration.HasKnownValues,
        WireScalarType scalar => scalar.FixedSize <= sizeof(long) &&
                                 scalar.PrimitiveKind is PrimitiveKind.SignedInteger or PrimitiveKind.UnsignedInteger,
        _ => false,
    };

    /// <summary>The scalar a variant's discriminant is read and written as: an enumeration's representation, or the integer scalar itself.</summary>
    public static WireScalarType ScalarOf(WireVariantType variant) => ScalarOf(variant.DiscriminantType);

    /// <summary>The same for a discriminant type <see cref="CanSelect"/> accepts.</summary>
    public static WireScalarType ScalarOf(WireType discriminant) => discriminant switch {
        WireEnumType enumeration => enumeration.Representation,
        WireScalarType scalar => scalar,
        _ => throw new InvalidOperationException($"'{discriminant.Name}' is a discriminant the model never lays out."),
    };

    /// <summary>
    /// The FOM's own number for a discriminant value read from octets: its enumerator's, or the one an
    /// alternative claims for an integer discriminant; <paramref name="value"/> itself when there is none.
    /// </summary>
    public static long NumberOf(WireVariantType variant, long value) {
        if (variant.DiscriminantType is WireEnumType enumeration) {
            return enumeration.NumberOf(value);
        }

        if (variant.TryGetAlternative(value, out var alternative)) {
            var numbers = alternative.DiscriminantValues;
            for (var index = 0; index < numbers.Count; index++) {
                if (ScalarReader.AsRead(numbers[index], ScalarOf(variant)) == value) {
                    return numbers[index];
                }
            }
        }

        return value;
    }

    /// <summary>
    /// The values <paramref name="name"/> stands for under <paramref name="discriminant"/>, which
    /// <see cref="CanSelect"/> accepts, and the key that identifies it (the enumerator's own name, or
    /// the value in decimal) so two spellings of one enumerator are recognised as the same.
    /// </summary>
    /// <returns>False when the name is not an enumerator of the discriminant.</returns>
    public static bool TryGetValues(WireType discriminant, string name, out string key, out IReadOnlyList<long> values) {
        if (discriminant is WireEnumType enumeration) {
            if (enumeration.TryGetEnumerator(name.Trim(), out var enumerator) && enumerator.NumericValues.Count > 0) {
                key = enumerator.Name;
                values = enumerator.NumericValues;
                return true;
            }
        } else if (discriminant is WireScalarType && TryParseInteger(name.Trim(), out var value)) {
            key = value.ToString(CultureInfo.InvariantCulture);
            values = new[] { value };
            return true;
        }

        key = "";
        values = Array.Empty<long>();
        return false;
    }

    /// <summary>A decimal integer; an unsigned value above <see cref="long.MaxValue"/> gives its bit pattern.</summary>
    private static bool TryParseInteger(string text, out long value) {
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)) {
            return true;
        }

        if (ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var unsigned)) {
            value = unchecked((long)unsigned);
            return true;
        }

        return false;
    }
}
