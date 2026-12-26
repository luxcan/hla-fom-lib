namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// What a <see cref="WireFinding"/> is. Each value equals its code number (<c>WIRE1001</c> is 1001);
/// values are explicit and never renumbered or reused from 0.1.0 on.
/// </summary>
/// <remarks>
/// Ranges: 1xxx model, 2xxx layout at decode, 3xxx content at decode, 4xxx paths, 5xxx builder;
/// 6xxx to 9xxx are reserved. Severities and triggers are listed in docs/wire-design.md, "Findings and codes".
/// </remarks>
public enum WireFindingKind {
    /// <summary>Never raised; the enum's zero.</summary>
    Unspecified = 0,

    /// <summary>A referenced datatype is defined nowhere. Error.</summary>
    UndefinedDataType = 1001,

    /// <summary>
    /// An encoding that is neither standard nor a registered convention: a custom array encoding, a
    /// record encoding that is not the standard one, a variant encoding that is neither the standard one nor
    /// <c>RPRextendedVariantRecord</c>, or an IEEE 1516 array with no encoding
    /// and a cardinality that is not fixed. Error.
    /// </summary>
    UnsupportedEncoding = 1002,

    /// <summary>The type graph has a cycle. Error.</summary>
    RecursiveType = 1003,

    /// <summary>
    /// A construct Wire does not lay out: a basic size that is missing, zero or not whole octets, a
    /// record <c>Include</c>, a multi-dimensional or unusable cardinality, one that names a count field Wire
    /// cannot use, the HLA 1.3 type <c>any</c> outside the RPR records Wire knows, variant range notation, a
    /// length-from-buffer array outside tail position, a size above <see cref="int.MaxValue"/>,
    /// more than 1,048,576 items for a decoder to walk, nesting deeper than 32 levels, or a signature
    /// longer than 65,536 characters. Error.
    /// </summary>
    UnsupportedConstruct = 1004,

    /// <summary>A simple or enumerated representation that is not a usable scalar. Error.</summary>
    InvalidRepresentation = 1005,

    /// <summary>A discriminant that cannot select alternatives: not an enumeration or integer scalar, or an enumeration whose values are unknown. Error.</summary>
    InvalidDiscriminant = 1006,

    /// <summary>An alternative names an enumerator the discriminant does not have (ignored), or two alternatives claim one enumerator or one value (the first wins). Warning.</summary>
    InconsistentDefinition = 1007,

    /// <summary>Enumerator values unreadable or missing; the membership check is skipped. Warning.</summary>
    EnumeratorValuesUnknown = 1008,

    /// <summary>An IEEE 1516 basic type wider than one octet states no byte order; big-endian is used. Warning.</summary>
    ByteOrderNotStated = 1009,

    /// <summary>
    /// The member's datatype is NA. Info. A reason only (<see cref="WireUnresolvedType.Reason"/>), never
    /// in <see cref="WireModel.Findings"/>.
    /// </summary>
    NotApplicable = 1010,

    /// <summary>
    /// The member has no datatype (an HLA 1.3 <c>.fed</c> read without its <c>.omt</c>). Info. A reason
    /// only (<see cref="WireUnresolvedType.Reason"/>), never in <see cref="WireModel.Findings"/>.
    /// </summary>
    NoTypeInformation = 1011,

    /// <summary>
    /// Fewer octets than the item needs. <see cref="WireFinding.Offset"/> and <see cref="WireFinding.Length"/>
    /// give the item; Expected and Actual the octets needed and present. For an object ID list the octets
    /// needed are those its length states. Error; decoding stops.
    /// </summary>
    TooShort = 2001,

    /// <summary>Octets left after the root value. Warning.</summary>
    TrailingBytes = 2002,

    /// <summary>A padding run holds a non-zero octet; reported on the item the padding precedes. Warning.</summary>
    NonZeroPadding = 2003,

    /// <summary>An array count needs more octets than remain. Error; decoding stops.</summary>
    CountExceedsRemaining = 2004,

    /// <summary>An <c>HLAvariableArray</c> count below zero. Error; decoding stops.</summary>
    NegativeCount = 2005,

    /// <summary>A count outside the array's cardinality, or an HLA 1.3 <c>1+</c> array with no elements. Warning.</summary>
    CountOutsideCardinality = 2006,

    /// <summary>A length-from-buffer array ends inside an element. Error; decoding stops.</summary>
    PartialElement = 2007,

    /// <summary>The value ends where only padding would follow (a no-data alternative, an empty counted array). Info.</summary>
    PaddingAbsent = 2008,

    /// <summary>
    /// The decoder reached a type that cannot be laid out; the rest of the value is opaque. Warning, or
    /// Info when the type's reason is <see cref="NotApplicable"/> or <see cref="NoTypeInformation"/>.
    /// </summary>
    UnresolvedType = 2009,

    /// <summary>
    /// More than 1,048,576 items (fields, array elements, discriminants and payloads) below the root in
    /// one call, or a length-from-buffer array of elements of no octets; decoding stops. Warning.
    /// </summary>
    LimitExceeded = 2010,

    /// <summary>
    /// A <c>RPRextendedVariantRecord</c> states another payload size than the payload its discriminant
    /// selects has, or the length of a RPR FOM 1.0 object ID list is not where the zero octet that ends the
    /// list is. Error; decoding stops.
    /// </summary>
    PayloadSizeMismatch = 2011,

    /// <summary>A value matches no enumerator (<c>HLAboolean</c> other than 0 and 1 included). Warning.</summary>
    EnumValueNotInFom = 3001,

    /// <summary>
    /// The discriminant selects no alternative and there is no <c>HLAother</c>. Error; decoding stops, or
    /// goes on after the payload where the variant states its size.
    /// <see cref="NoAlternativeDefined"/> is the one case where it is accepted.
    /// </summary>
    NoMatchingAlternative = 3002,

    /// <summary>A lone UTF-16 surrogate in an <c>HLAunicodeString</c>; the text holds U+FFFD instead. Warning.</summary>
    InvalidString = 3003,

    /// <summary>An <c>HLAunicodeString</c> starts with the byte order mark FE FF, which the text leaves out. Warning.</summary>
    ByteOrderMarkPresent = 3004,

    /// <summary>
    /// A null-terminated string ends with the value, without its zero octet; the text is what was there.
    /// Warning. A field after it is <see cref="TooShort"/>. Also an object ID list without the zero octet that
    /// ends it, an octet its length leaves no room for; decoding goes on after that length.
    /// </summary>
    StringNotTerminated = 3005,

    /// <summary>
    /// The value ends after a discriminant whose enumerator the FOM declares but gives no alternative, or
    /// has only zero octets after it, so it is read as a variant that carries no data. Info. With any other
    /// octet after it, it is <see cref="NoMatchingAlternative"/>.
    /// </summary>
    NoAlternativeDefined = 3006,

    /// <summary>The path text is malformed. Error.</summary>
    PathSyntax = 4001,

    /// <summary>The path's first segment is not the given root name. Error.</summary>
    RootNameMismatch = 4002,

    /// <summary>No such field, discriminant, or enumerator of the chosen alternative. Error.</summary>
    UnknownField = 4003,

    /// <summary>A subscript on something that is not an array. Error.</summary>
    NotIndexable = 4004,

    /// <summary>An index beyond the fixed count, the given count or the cardinality's maximum. Error.</summary>
    IndexOutOfRange = 4005,

    /// <summary>
    /// A path or size goes through a variant with no alternative chosen; <see cref="WireFinding.Choices"/>
    /// lists the enumerators that select an alternative. Error.
    /// </summary>
    VariantChoiceRequired = 4006,

    /// <summary>
    /// The choice names no enumerator of the discriminant, or one no alternative claims and there is no
    /// HLAother; <see cref="WireFinding.Choices"/> lists the enumerators that select an alternative. Error.
    /// </summary>
    UnknownAlternative = 4007,

    /// <summary>The location comes after a variable-size item, so its offset depends on the data. Error.</summary>
    OffsetDependsOnData = 4008,

    /// <summary>A size needs the count of an array whose count is not fixed, or the length of a null-terminated string, and none was given. Error.</summary>
    CountRequired = 4009,

    /// <summary>The path or size goes through an unresolved type, or the path comes after one. Error.</summary>
    UnresolvedPath = 4010,

    /// <summary>
    /// The value does not fit the field without truncation, text is too long for a fixed array, a
    /// discriminant set by path selects another alternative than the one chosen, a count or length field
    /// disagrees with its list or cannot state its number of elements, or the value would be too large to build. Error.
    /// </summary>
    ValueOutOfRange = 5001,

    /// <summary>The value's kind does not fit the field (a number into a record, text into a float). Error.</summary>
    WrongValueKind = 5002,

    /// <summary>An enumerator name the enumeration or discriminant does not have, or one with no known value. Error.</summary>
    UnknownEnumerator = 5003,

    /// <summary>A character the text encoding cannot hold: above U+00FF for Latin-1, a lone surrogate, a zero character in a null-terminated string, or an empty string in a list a zero octet ends. Error.</summary>
    TextNotEncodable = 5004,

    /// <summary>Raw octets of a length other than the location's fixed size. Error.</summary>
    WrongByteCount = 5005,

    /// <summary>A leaf, or characters of a counted string, were never set and are written as zeros. Info.</summary>
    ValueNotSet = 5006,

    /// <summary>A part that cannot be laid out has no octets set, so it is left out. Error.</summary>
    TypeNotEncodable = 5007,
}
