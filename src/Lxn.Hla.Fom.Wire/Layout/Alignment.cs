namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Padding arithmetic for the layout rules (docs/wire-design.md, "Encoding rules"). Every size and
/// offset is computed in 64 bits, so a FOM can never overflow it; a result above
/// <see cref="int.MaxValue"/> is then reported instead of laid out.
/// </summary>
internal static class Alignment {
    /// <summary>Pad(x, b): <paramref name="offset"/> rounded up to a multiple of <paramref name="boundary"/> (at least 1).</summary>
    public static long Pad(long offset, int boundary) {
        // UNVERIFIED: IEEE 1516.2-2010 R1. Offsets and padding are measured from the start of the attribute
        // or parameter value (implementations agree). An offset from the start of a container on its own
        // boundary, which is a multiple of its parts' boundaries, gives the same padding.
        var remainder = offset % boundary;
        return remainder == 0 ? offset : offset + boundary - remainder;
    }

    /// <summary>
    /// Where a part of <paramref name="boundary"/> starts after <paramref name="position"/>, in a container
    /// that starts at <paramref name="containerStart"/>: at once in a packed container, which lists all its
    /// padding, otherwise on the next multiple of the boundary, measured from the container's start.
    /// </summary>
    public static long StartOf(long containerStart, long position, int boundary, bool isPacked) =>
        isPacked ? position : containerStart + Pad(position - containerStart, boundary);

    /// <summary>
    /// The boundary of a basic type of <paramref name="size"/> octets: the size itself (R2), or, when it
    /// is not a power of two, the next power of two (R2a, for example 3 octets gives 4).
    /// </summary>
    public static int BoundaryOf(int size) {
        // UNVERIFIED: IEEE 1516.2-2010 R2a. Rounding up keeps every boundary a power of two, so the largest
        // boundary in an aggregate is a multiple of all the others: padding measured from the aggregate's
        // start then agrees with padding measured from the start of the value (R1).
        var boundary = 1;
        while (boundary < size) {
            boundary <<= 1;
        }

        return boundary;
    }

    /// <summary>True when <paramref name="size"/>, if given, is too large to lay out (above <see cref="int.MaxValue"/> octets).</summary>
    public static bool IsOversize(long? size) => size > int.MaxValue;
}
