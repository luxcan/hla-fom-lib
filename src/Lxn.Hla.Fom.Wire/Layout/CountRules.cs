using System;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// The arithmetic of each <see cref="CountRule"/>, shared by the decoder and the builder. An extent is what
/// a list is walked by: its element count, or for <see cref="CountRule.Octets"/> its octets. A field
/// states at most 32 bits, and an order at most 8, so nothing here overflows 64.
/// </summary>
internal static class CountRules {
    /// <summary>The extent a field with the value <paramref name="stated"/> gives its list; bits that do not fill an octet take a whole one.</summary>
    public static long ExtentOf(CountRule rule, long stated) => rule switch {
        CountRule.Elements or CountRule.Octets => stated,
        CountRule.Bits => (stated + 7) / 8,
        CountRule.HarmonicOrder => (stated + 1) * (stated + 1),
        _ => throw Unknown(rule),
    };

    /// <summary>The value a field states for a list of <paramref name="extent"/>; null when no value gives that extent.</summary>
    public static long? StatedFor(CountRule rule, long extent) => rule switch {
        CountRule.Elements or CountRule.Octets => extent,
        CountRule.Bits => extent * 8,
        CountRule.HarmonicOrder => OrderOf(extent),
        _ => throw Unknown(rule),
    };

    /// <summary>What a field of <paramref name="rule"/> does for the list <paramref name="list"/>, for a message.</summary>
    public static string Describe(CountRule rule, string list) => rule switch {
        CountRule.Elements => $"counts the elements of {list}",
        CountRule.Octets => $"gives the length of {list} in octets",
        CountRule.Bits => $"gives the length of {list} in bits",
        CountRule.HarmonicOrder => $"gives the order N of {list}, which has (N + 1) * (N + 1) elements",
        _ => throw Unknown(rule),
    };

    /// <summary>The order of <paramref name="coefficients"/> coefficients; null when that is not the square of a number of at least 1.</summary>
    private static long? OrderOf(long coefficients) {
        var root = (long)Math.Round(Math.Sqrt(coefficients));
        return root > 0 && root * root == coefficients ? root - 1 : null;
    }

    private static ArgumentOutOfRangeException Unknown(CountRule rule) => new(nameof(rule), rule, "The count rule is not known.");
}
