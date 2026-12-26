using System;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Where the count and the elements of an array go (rules R7 and R8, and the length-from-buffer
/// convention), computed in 64 bits by <see cref="TryCreate"/>.
/// </summary>
internal readonly struct ArrayGeometry {
    /// <summary>The size of an <c>HLAvariableArray</c> count, an <c>HLAinteger32BE</c>, which is also its boundary.</summary>
    public const int CountSize = 4;

    private ArrayGeometry(
        WireArrayLayout layout,
        FomCardinality cardinality,
        int? fixedCount,
        int firstElementOffset,
        int? elementStride,
        int? fixedSize,
        int minimumSize,
        int boundary,
        int paddingBoundary,
        bool isPacked) {
        Layout = layout;
        Cardinality = cardinality;
        FixedCount = fixedCount;
        FirstElementOffset = firstElementOffset;
        ElementStride = elementStride;
        FixedSize = fixedSize;
        MinimumSize = minimumSize;
        Boundary = boundary;
        PaddingBoundary = paddingBoundary;
        IsPacked = isPacked;
    }

    public WireArrayLayout Layout { get; }

    public FomCardinality Cardinality { get; }

    public int? FixedCount { get; }

    public int FirstElementOffset { get; }

    public int? ElementStride { get; }

    public int? FixedSize { get; }

    public int MinimumSize { get; }

    public int Boundary { get; }

    /// <summary>For PaddingToBoundary, the boundary the padding reaches, in octets; otherwise 0.</summary>
    public int PaddingBoundary { get; }

    /// <summary>True when the elements follow one another without padding (an HLA 1.3 array, whose FOM lists all its padding).</summary>
    public bool IsPacked { get; }

    /// <summary>The octets after the last element that belong to the array: the zero octet that ends a null-terminated string or list.</summary>
    public static int TerminatorSizeOf(WireArrayLayout layout) => layout is WireArrayLayout.NullTerminated or WireArrayLayout.NullTerminatedList ? 1 : 0;

    /// <summary>
    /// The geometry of an array of <paramref name="element"/>; false when a size or offset would
    /// exceed <see cref="int.MaxValue"/> octets.
    /// </summary>
    /// <param name="element">The element type.</param>
    /// <param name="layout">How the count is known.</param>
    /// <param name="cardinality">The FOM cardinality, kept for display and range checks.</param>
    /// <param name="fixedCount">The element count; required when <paramref name="layout"/> is Fixed, ignored otherwise.</param>
    /// <param name="paddingBoundary">The boundary reached; required when <paramref name="layout"/> is PaddingToBoundary, 0 otherwise.</param>
    /// <param name="isPacked">True when no padding goes between the elements.</param>
    /// <param name="geometry">The geometry, when it fits.</param>
    public static bool TryCreate(
        WireType element,
        WireArrayLayout layout,
        FomCardinality cardinality,
        int? fixedCount,
        int paddingBoundary,
        bool isPacked,
        out ArrayGeometry geometry) {
        var elementBoundary = element.Boundary;

        // UNVERIFIED: IEEE 1516.2-2010 R7. Each element starts on the element boundary: the stride is
        // the element size padded to that boundary, with nothing after the last element (implementations agree).
        // In a packed array the stride is the element size.
        long? stride = element.FixedSize is { } elementSize ? Alignment.StartOf(0, elementSize, elementBoundary, isPacked) : null;
        long firstElementOffset = 0;
        var boundary = elementBoundary;
        long? fixedSize = null;
        long minimumSize = 0;
        switch (layout) {
            case WireArrayLayout.Fixed:
                var count = fixedCount ?? throw new ArgumentException("A fixed array needs its count.", nameof(fixedCount));
                fixedSize = stride is { } fixedStride ? SpanOf(count, fixedStride, element.FixedSize!.Value) : null;
                minimumSize = SpanOf(count, Alignment.StartOf(0, element.MinimumSize, elementBoundary, isPacked), element.MinimumSize);
                break;

            case WireArrayLayout.VariableCounted:
                // UNVERIFIED: IEEE 1516.2-2010 R8. An HLAinteger32BE count, padding to the element boundary, then
                // the elements as in R7; the boundary is max(4, element boundary), even with zero elements
                // (implementations agree). A packed list is only taken as counted when it lists that padding.
                firstElementOffset = Alignment.Pad(CountSize, elementBoundary);
                boundary = Math.Max(CountSize, elementBoundary);
                minimumSize = CountSize;
                break;

            case WireArrayLayout.NullTerminated:
                minimumSize = TerminatorSizeOf(layout);
                break;
        }

        geometry = default;
        if (Alignment.IsOversize(stride) || Alignment.IsOversize(firstElementOffset) || Alignment.IsOversize(fixedSize) ||
            Alignment.IsOversize(minimumSize)) {
            return false;
        }

        geometry = new ArrayGeometry(
            layout,
            cardinality,
            layout == WireArrayLayout.Fixed ? fixedCount : null,
            (int)firstElementOffset,
            (int?)stride,
            (int?)fixedSize,
            (int)minimumSize,
            boundary,
            paddingBoundary,
            isPacked);
        return true;
    }

    /// <summary>The octets <paramref name="count"/> elements cover, with nothing after the last one.</summary>
    public static long SpanOf(int count, long stride, int lastElementSize) =>
        count == 0 ? 0 : ((count - 1) * stride) + lastElementSize;
}
