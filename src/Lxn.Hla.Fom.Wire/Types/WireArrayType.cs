using System;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// An array: element type, layout, count and element placement. Not sealed, because
/// <see cref="WireStringType"/> derives from it; it has no public or protected constructor, so
/// it cannot be derived from outside the library.
/// </summary>
public class WireArrayType : WireType {
    /// <summary>An array with the given <paramref name="signature"/>, which the resolver or a string builds.</summary>
    internal WireArrayType(
        string name,
        FomDataType? dataType,
        WireType elementType,
        ArrayGeometry geometry,
        string signature,
        WireAssumptions assumptions)
        : base(
            name,
            dataType,
            geometry.FixedSize,
            geometry.MinimumSize,
            geometry.Boundary,
            signature,
            elementType.Assumptions | assumptions,
            elementType.IsResolved,
            geometry.FixedCount is { } count && geometry.Layout == WireArrayLayout.Fixed
                ? WalkItems.Saturated(count * (1L + elementType.ItemsBelow))
                : 0,
            Math.Min(Placement.MultipleOf(geometry.FirstElementOffset), elementType.SizeMultiple)) {
        ElementType = elementType;
        Layout = geometry.Layout;
        Cardinality = geometry.Cardinality;
        FixedCount = geometry.FixedCount;
        FirstElementOffset = geometry.FirstElementOffset;
        ElementStride = geometry.ElementStride;
        PaddingBoundary = geometry.PaddingBoundary;
        IsPacked = geometry.IsPacked;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Array;

    /// <summary>The element type.</summary>
    public WireType ElementType { get; }

    /// <summary>Fixed, VariableCounted, LengthFromBuffer, NullTerminated, PaddingToBoundary or NullTerminatedList.</summary>
    public WireArrayLayout Layout { get; }

    /// <summary>
    /// The FOM cardinality as parsed by Lxn.Hla.Fom; for an array synthesised from an HLA 1.3 member or
    /// component, that member's or component's cardinality, without the count field it may name and with
    /// <c>0-1</c> as <c>[0..1]</c>. A list that may be empty by its length field is <c>0+</c>.
    /// </summary>
    public FomCardinality Cardinality { get; }

    /// <summary>The element count when <see cref="Layout"/> is Fixed; otherwise null.</summary>
    public int? FixedCount { get; }

    /// <summary>
    /// Octets before element 0: 0 for every layout but VariableCounted; for VariableCounted, the 4-octet
    /// count plus padding to the element boundary (4 or 8). It is also the size of an empty counted array.
    /// </summary>
    public int FirstElementOffset { get; }

    /// <summary>
    /// The distance between element starts: the element's <see cref="WireType.FixedSize"/> padded to
    /// the element boundary, or the FixedSize alone in an HLA 1.3 array; null when the element's size is variable.
    /// </summary>
    public int? ElementStride { get; }

    /// <summary>
    /// The size of an array of <paramref name="count"/> elements: 0 elements gives
    /// <see cref="FirstElementOffset"/>; otherwise FirstElementOffset + (count - 1) × ElementStride +
    /// the element's size, with nothing after the last element. A NullTerminated string or
    /// NullTerminatedList has one octet more, its terminator, whatever the count. Any count is accepted, whatever the layout and cardinality.
    /// </summary>
    /// <param name="count">The element count.</param>
    /// <returns>The size in octets; null when the element's size is variable (and count is not 0) or the size exceeds <see cref="int.MaxValue"/>.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public int? GetEncodedSize(int count) {
        Guard.NotNegative(count);

        if (count == 0) {
            return FirstElementOffset + TerminatorSize;
        }

        if (ElementStride is not { } stride) {
            return null;
        }

        var size = FirstElementOffset + ArrayGeometry.SpanOf(count, stride, ElementType.FixedSize!.Value) + TerminatorSize;
        return Alignment.IsOversize(size) ? null : (int)size;
    }

    /// <summary>For PaddingToBoundary, the boundary the padding reaches, in octets; otherwise 0.</summary>
    internal int PaddingBoundary { get; }

    /// <summary>
    /// For PaddingToBoundary, the octets of a padding field at <paramref name="position"/> in a record that
    /// starts at <paramref name="recordStart"/>, from where the boundary is measured.
    /// </summary>
    internal long PaddingLengthAt(long recordStart, long position) =>
        Alignment.StartOf(recordStart, position, PaddingBoundary, isPacked: false) - position;

    /// <summary>True when the elements follow one another without padding (an HLA 1.3 array).</summary>
    internal bool IsPacked { get; }

    /// <summary>The octets after the last element that belong to the array: 1 for NullTerminated and NullTerminatedList, otherwise 0.</summary>
    internal int TerminatorSize => ArrayGeometry.TerminatorSizeOf(Layout);

    /// <summary>
    /// False for an array read and written only as a whole, whose elements have no paths and no count
    /// to set: a null-terminated string or padding.
    /// </summary>
    internal bool HasAddressableElements => Layout is not (WireArrayLayout.NullTerminated or WireArrayLayout.PaddingToBoundary);

    /// <inheritdoc/>
    internal override bool TakesRemainder => Layout == WireArrayLayout.LengthFromBuffer;
}
