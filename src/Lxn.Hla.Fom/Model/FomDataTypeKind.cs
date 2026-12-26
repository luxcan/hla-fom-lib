namespace Lxn.Hla.Fom.Model;

/// <summary>Which of the six datatype kinds a <see cref="FomDataType"/> is.</summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomDataTypeKind {
    /// <summary>A <see cref="BasicDataType"/>.</summary>
    Basic = 0,

    /// <summary>A <see cref="SimpleDataType"/>.</summary>
    Simple = 1,

    /// <summary>An <see cref="EnumeratedDataType"/>.</summary>
    Enumerated = 2,

    /// <summary>An <see cref="ArrayDataType"/>.</summary>
    Array = 3,

    /// <summary>A <see cref="FixedRecordDataType"/>.</summary>
    FixedRecord = 4,

    /// <summary>A <see cref="VariantRecordDataType"/>.</summary>
    VariantRecord = 5,
}
