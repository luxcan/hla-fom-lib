namespace Lxn.Hla.Fom.Wire;

/// <summary>How an array's element count is known. Values are explicit and never renumbered.</summary>
public enum WireArrayLayout {
    /// <summary>
    /// <c>HLAfixedArray</c>, or <c>RPRlengthlessArray</c> with a fixed cardinality:
    /// <see cref="WireArrayType.FixedCount"/> elements and no count (R7).
    /// </summary>
    Fixed = 0,

    /// <summary><c>HLAvariableArray</c>: an <c>HLAinteger32BE</c> count, padding to the element boundary, then the elements (R8).</summary>
    VariableCounted = 1,

    /// <summary>
    /// <c>RPRlengthlessArray</c> with a Dynamic or range cardinality, or an HLA 1.3 <c>0+</c>/<c>1+</c>
    /// array: no count; the elements fill the rest of the value. Only laid out in tail position, or as a
    /// record field whose count or length an earlier field gives.
    /// </summary>
    LengthFromBuffer = 2,

    /// <summary>
    /// <c>RPRnullTerminatedArray</c>, or an HLA 1.3 RPR object ID: one-octet characters, then one zero
    /// octet that is not part of the count. Always a <see cref="WireStringType"/>.
    /// </summary>
    NullTerminated = 3,

    /// <summary>
    /// <c>RPRpaddingTo32Array</c>, <c>RPRpaddingTo64Array</c>, or HLA 1.3 RPR padding known by name: as
    /// many zero octets as bring the next field to its boundary. It has no elements to address; only
    /// laid out as a record field.
    /// </summary>
    PaddingToBoundary = 4,

    /// <summary>
    /// The <c>ID</c> list of the RPR FOM 1.0 <c>RTIObjectIdArrayStruct</c>: null-terminated strings back to
    /// back, then one more zero octet that ends the list. The field before it gives its octets, the last
    /// one included; an empty list is that zero octet alone. Only laid out as that record field.
    /// </summary>
    NullTerminatedList = 5,
}
