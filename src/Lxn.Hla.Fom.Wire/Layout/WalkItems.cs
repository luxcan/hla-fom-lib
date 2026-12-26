using System;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// The work bound the decoder, the builder and the model share (docs/wire-design.md, "Limits"): the
/// items one walk over a value visits below its root. Every record field, array element,
/// discriminant and non-record variant payload is one item, those of no octets included; the
/// characters of a string are not items.
/// </summary>
internal static class WalkItems {
    /// <summary>The most items one decode, validation or build walks (WIRE2010 or WIRE5001 beyond it).</summary>
    public const int Limit = 1_048_576;

    /// <summary>
    /// <paramref name="items"/> capped just past <see cref="Limit"/>: a type keeps its count of items
    /// this way, so the sums and products of counts over a type graph never overflow.
    /// </summary>
    public static int Saturated(long items) => (int)Math.Min(items, Limit + 1L);
}
