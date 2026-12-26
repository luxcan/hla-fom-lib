# Lxn.Hla.Fom.Wire — public API reference

Every public type and member of `Lxn.Hla.Fom.Wire` 0.1, as designed in [wire-design.md](wire-design.md). Status: implemented. `src/Lxn.Hla.Fom.Wire/PublicAPI.Shipped.txt` is the source of truth for signatures; this page was checked against it, as [api-reference.md](api-reference.md) is for Lxn.Hla.Fom.

## Contents

- **Lxn.Hla.Fom.Wire** — model: [WireModel](#wiremodel-sealed-class); types: [WireType](#wiretype-abstract-class), [WireTypeKind](#wiretypekind-enum), [WireScalarType](#wirescalartype-sealed-class--wiretype), [WireEnumType](#wireenumtype-sealed-class--wiretype), [WireArrayType](#wirearraytype-class--wiretype), [WireArrayLayout](#wirearraylayout-enum), [WireStringType](#wirestringtype-sealed-class--wirearraytype), [WireTextEncoding](#wiretextencoding-enum), [WireRecordType](#wirerecordtype-sealed-class--wiretype), [WireField](#wirefield-sealed-class), [WireVariantType](#wirevarianttype-sealed-class--wiretype), [WireAlternative](#wirealternative-sealed-class), [WireUnresolvedType](#wireunresolvedtype-sealed-class--wiretype), [WireAssumptions](#wireassumptions-flags-enum); paths: [WireChoices](#wirechoices-sealed-class), [WireFieldLocation](#wirefieldlocation-sealed-class); decoding: [WireDecoder](#wiredecoder-static-class), [WireDecodeResult](#wiredecoderesult-sealed-class), [WireValue](#wirevalue-sealed-class); findings: [WireFinding](#wirefinding-sealed-class), [WireFindingKind](#wirefindingkind-enum); encoding: [WireValueBuilder](#wirevaluebuilder-sealed-class)
- Reused from Lxn.Hla.Fom.Model, not redeclared: `FomDocument`, `FomAttribute`, `FomParameter`, `FomDataType`, `EnumeratorValue`, `FomCardinality`, `Endianness`, `PrimitiveKind`, `DiagnosticSeverity`.

**23 public types (18 classes, 5 enums) in one namespace and 186 declared members**, counting a property once and each enum value as a member: 115 members on classes and 71 enum values. Inherited members (`WireStringType` inherits the 7 members of `WireArrayType`; every type subclass inherits the 12 of `WireType`) are listed once, on the declaring type. That is 216 entries in PublicAPI.Shipped.txt: 23 type entries and 193 member entries, every property being get-only. The 7 extra member entries are the `Kind` overrides of the seven `WireType` subclasses, which this page lists once, on `WireType`.

## Namespace `Lxn.Hla.Fom.Wire`

Bytes on the wire for a loaded FOM: resolved types with their layout, a decoder that never throws on bad bytes and reports findings with offsets and field paths, field-path resolution, and a value builder. netstandard2.0, usable from C# 7.3, depending only on `netstandard` and `Lxn.Hla.Fom`. Content problems never throw: FOM content, octets and paths become `WireFinding`s. Only programmer errors throw.

| Type | Kind | Purpose |
|---|---|---|
| [WireModel](#wiremodel-sealed-class) | sealed class | The entry point: every datatype and member of one document resolved once into wire types. Read-only, safe for concurrent reads. |
| [WireType](#wiretype-abstract-class) | abstract class | The common base of the resolved types: name, kind, size, boundary, signature, assumptions, path and size resolution. |
| [WireTypeKind](#wiretypekind-enum) | enum | Which subclass a WireType is. |
| [WireScalarType](#wirescalartype-sealed-class--wiretype) | sealed class : WireType | A basic or simple type: a fixed number of octets with a byte order and an interpretation. |
| [WireEnumType](#wireenumtype-sealed-class--wiretype) | sealed class : WireType | An enumeration over a scalar representation. |
| [WireArrayType](#wirearraytype-class--wiretype) | class : WireType | An array: element type, layout, count and element placement. |
| [WireArrayLayout](#wirearraylayout-enum) | enum | How an array's element count is known. |
| [WireStringType](#wirestringtype-sealed-class--wirearraytype) | sealed class : WireArrayType | HLAASCIIstring, HLAunicodeString or a null-terminated string. |
| [WireTextEncoding](#wiretextencoding-enum) | enum | The text encoding of a WireStringType. |
| [WireRecordType](#wirerecordtype-sealed-class--wiretype) | sealed class : WireType | A fixed record with its fields. |
| [WireField](#wirefield-sealed-class) | sealed class | One field of a WireRecordType. |
| [WireVariantType](#wirevarianttype-sealed-class--wiretype) | sealed class : WireType | A variant record: discriminant and alternatives. |
| [WireAlternative](#wirealternative-sealed-class) | sealed class | One alternative of a WireVariantType. |
| [WireUnresolvedType](#wireunresolvedtype-sealed-class--wiretype) | sealed class : WireType | A type Wire cannot lay out, with the reason. |
| [WireAssumptions](#wireassumptions-flags-enum) | [Flags] enum | The conventions and unverified rules a type's layout rests on. |
| [WireChoices](#wirechoices-sealed-class) | sealed class (`IEquatable<WireChoices>`) | Chosen variant alternatives and array counts, keyed by path. Immutable. |
| [WireFieldLocation](#wirefieldlocation-sealed-class) | sealed class | Where a field path lands: its type and static offset. |
| [WireDecoder](#wiredecoder-static-class) | static class | Decodes or validates octets against a WireType. Never throws on content. |
| [WireDecodeResult](#wiredecoderesult-sealed-class) | sealed class | A decoded value tree with its findings. |
| [WireValue](#wirevalue-sealed-class) | sealed class | One node of a decoded value tree. |
| [WireFinding](#wirefinding-sealed-class) | sealed class | One finding from the model, the decoder, a path or the builder. |
| [WireFindingKind](#wirefindingkind-enum) | enum | What a finding is; each value equals its code number. Never renumbered. |
| [WireValueBuilder](#wirevaluebuilder-sealed-class) | sealed class | Builds one value from values set by path, with the decoder's rules. Mutable. |

Conventions on this page: `out` parameters of Try methods carry `[NotNullWhen(true)]` on the result and `[NotNullWhen(false)]` on the error (supplied at build time by PolySharp). Paths use the grammar in wire-design.md, "Field paths and choices". Offsets are measured from the start of the attribute or parameter value.

### WireModel sealed class

Every datatype and member of one document resolved once into wire types. Immutable after Create; all resolution is eager, so concurrent reads need no locks.

*How to get one:* WireModel.Create(document) (no public ctor)

| Member | What it does |
|---|---|
| `public static WireModel Create(FomDocument document)` | Resolves every datatype the document defines, every MIM catalogue type, the HLA 1.3 primitives (Hla13 and Unknown documents only) and every declared attribute and parameter. Never throws on content: problems become Findings and WireUnresolvedType instances. A null document throws ArgumentNullException. |
| `IReadOnlyList<WireFinding> Findings { get; }` | Model findings (WIRE1001 to WIRE1009), Offset and Length null. Order: types in Types order, then members in class pre-order and declaration order. A catalogue type (MIM or HLA 1.3 primitive) raises findings only when a document datatype or member uses it. Never null. |
| `bool HasErrors { get; }` | True when a type the document uses is unresolved, that is, when any finding in Findings is an Error. An unused unresolved catalogue type (for example the HLA 1.3 `string`, which is still in Types as a WireUnresolvedType) does not count. |
| `IReadOnlyList<WireType> Types { get; }` | Every named resolved type: the document's own datatypes in AllDataTypes() order, then the MIM catalogue, then the 1.3 primitives, skipping names an earlier entry hides (ignoring case). Synthesised member types are not listed. |
| `bool TryGetType(string dataTypeName, out WireType? type)` | Looks a datatype up as FomDocument.TryResolveDataType does (ignoring case; document, MIM, 1.3 primitives), except for the types the IEEE 1516-2025 MIM adds: they are resolved where a member or datatype refers to them, but not found here or listed in Types. False for those, for an empty, NA or undefined name and for synthesised names such as "X[]"; a name that is defined but cannot be laid out returns true with a WireUnresolvedType. A null name throws ArgumentNullException. |
| `bool TryGetMemberType(FomAttribute attribute, out WireType? type)` | The wire type of the attribute's value: its datatype, or a synthesised array when an HLA 1.3 cardinality changes it ("X[n]" for a fixed count other than 1, "X[]" for any other stated count). A null datatype or NA gives a WireUnresolvedType (Reason NoTypeInformation or NotApplicable). False only when the attribute is not part of this model's document (keyed by reference, so an attribute of a second load of the same FOM returns false). O(1). A null attribute throws ArgumentNullException. |
| `bool TryGetMemberType(FomParameter parameter, out WireType? type)` | The same for a parameter. |

- No options in 0.1: the HLA 1.3 and RPR conventions are always on, and each type shows what it rests on through Assumptions. Options come back as a new overload Create(FomDocument, WireModelOptions).
- The model does not expose its document (deferred); callers keep the FomDocument beside it.

### WireType abstract class

The common base of every resolved type, so callers can switch once on Kind or on the class.

*How to get one:* WireModel.TryGetType, TryGetMemberType, Types, or a property of another WireType (no public ctor)

| Member | What it does |
|---|---|
| `string Name { get; }` | The FOM datatype name as defined, or a synthesised name for HLA 1.3 member and component arrays ("X[]", "X[4]"), or the referenced name for an undefined type; for a member with datatype NA, the NA text as written; for a member with no datatype, the empty string. |
| `WireTypeKind Kind { get; }` | Which subclass this is. |
| `FomDataType? DataType { get; }` | The source definition; null for synthesised types and for undefined names. |
| `int? FixedSize { get; }` | The encoded size in octets when it does not depend on the data (no padding after the last field or element); null for counted and length-from-buffer arrays, variants, unresolved types and anything containing them. |
| `int MinimumSize { get; }` | A lower bound on the octets a value takes, assuming every padding run that would precede nothing is absent (R13): a counted array 4, a length-from-buffer array or null-terminated list 0, a variant its discriminant's size (and its payload size field, where it has one), an unresolved type 0, a record or fixed array the sum of its parts' minimums with the padding between them. Exact (the fewest octets without a TooShort finding) for a value with no variant or counted array before another item; where one is followed by something, the padding up to its payload or first element is required, so such a value can need more. |
| `int Boundary { get; }` | The natural octet boundary, at least 1 (rules R2 to R9). An HLA 1.3 complex type, and an array an HLA 1.3 cardinality makes, place their parts exactly as listed, not by this boundary. |
| `string Signature { get; }` | The name-blind shape, computed at Create (grammar in wire-design.md, "Signatures"). Equal signatures mean the same wire format, in either HLA generation: a part that an HLA 1.3 type leaves off its boundary is marked. |
| `WireAssumptions Assumptions { get; }` | The conventions and unverified rules this type's layout rests on, combined over every type reachable from it. |
| `bool IsResolved { get; }` | False if this type or any type reachable from it is a WireUnresolvedType. |
| `bool TryResolvePath(string? rootName, string path, WireChoices? choices, out WireFieldLocation? location, out WireFinding? error)` | The static location of a field path in a value of this type. With a root name, the path's first segment must be that name (the member-first form); with null, the path is relative and "" is the root. choices supplies variant alternatives and counts (null = none). On failure error is a WIRE4xxx finding (Offset null). Never throws on the path; a null path throws ArgumentNullException. |
| `bool TryGetEncodedSize(string? rootName, WireChoices? choices, out int size, out WireFinding? error)` | The size of a whole value of this type given the chosen alternatives and array counts. Fails with WIRE4006 or WIRE4007 for a variant without a usable choice, WIRE4009 for a missing count, WIRE4010 for an unresolved part, and WIRE4005 when the counts make the value larger than int.MaxValue octets. |
| `override string ToString()` | For example "Spatial (Variant, boundary 8)". For debugging only, with no wording contract. |

### WireTypeKind enum

Which subclass a WireType is. Values are explicit and never renumbered.

*How to get one:* WireType.Kind

| Member | What it does |
|---|---|
| `Unresolved = 0` | WireUnresolvedType. |
| `Scalar = 1` | WireScalarType (basic and simple types). |
| `Enumerated = 2` | WireEnumType. |
| `CharacterString = 3` | WireStringType (also a WireArrayType). "String" is avoided as a member name (CA1720), as in PrimitiveKind. |
| `Array = 4` | WireArrayType. |
| `Record = 5` | WireRecordType. |
| `Variant = 6` | WireVariantType. |

### WireScalarType sealed class : WireType

A basic or simple type: FixedSize octets with a byte order and an interpretation. A simple type keeps its own Name and DataType and takes everything else from its representation.

*How to get one:* a WireType whose Kind is Scalar; WireEnumType.Representation

| Member | What it does |
|---|---|
| `Endianness Endianness { get; }` | Big or Little; Unspecified only when FixedSize is 1. Decoded and built in this order. When the FOM states none, Big with ByteOrderAssumed. |
| `PrimitiveKind? PrimitiveKind { get; }` | What the bits mean: the basic type's own PrimitiveKind, the MIM or 1.3 primitive of the same name, or Wire's internal name table (InterpretationFromName). Null means unknown: the value is kept as octets only. |

- FixedSize is always set and Boundary equals it (R2), rounded up to the next power of two when it is not one (R2a: 3 octets have boundary 4).

### WireEnumType sealed class : WireType

An enumeration: the size, boundary and byte order of its representation, plus its enumerators. HLAboolean is one.

*How to get one:* a WireType whose Kind is Enumerated

| Member | What it does |
|---|---|
| `WireScalarType Representation { get; }` | The representation (inferred from an EnumNN name for HLA 1.3, with EnumWidthFromName). |
| `IReadOnlyList<EnumeratorValue> Enumerators { get; }` | The FOM's enumerators in declaration order (Lxn.Hla.Fom's own type). |
| `bool HasKnownValues { get; }` | False when any enumerator's NumericValues are empty: unreadable or missing values (WIRE1008); then the decoder skips the membership check. HLA 1.3 AutoSequence values count as known: Lxn.Hla.Fom fills them when it parses the OMT, except in a type that also gives some enumerator an explicit `Representation`, which stays unnumbered (WIRE1008). |
| `bool TryGetEnumerator(long value, out EnumeratorValue? enumerator)` | The enumerator with this numeric value. Unsigned 64-bit values are passed as their bit pattern. Over a signed representation of n bits, a number the FOM gives from 2^(n-1) to 2^n - 1 is the bit pattern: that number and the negative value of the same octets both find the enumerator. O(1). |
| `bool TryGetEnumerator(string name, out EnumeratorValue? enumerator)` | The enumerator with this name, ordinal ignoring case. A null name throws ArgumentNullException. |

### WireArrayType class : WireType

An array. Not sealed, because WireStringType derives from it; it has no public or protected constructor, so it cannot be derived from outside the library.

*How to get one:* a WireType whose Kind is Array or CharacterString

| Member | What it does |
|---|---|
| `WireType ElementType { get; }` | The element type. |
| `WireArrayLayout Layout { get; }` | Fixed, VariableCounted, LengthFromBuffer, NullTerminated, PaddingToBoundary or NullTerminatedList. |
| `FomCardinality Cardinality { get; }` | The FOM cardinality as parsed by Lxn.Hla.Fom (for a synthesised 1.3 array, the member's or component's cardinality, without the count field it may name and with `0-1` as `[0..1]`). A list that may be empty by its length field is `0+`. |
| `int? FixedCount { get; }` | The element count when Layout is Fixed; otherwise null. |
| `int FirstElementOffset { get; }` | Octets before element 0: 0 for every layout but VariableCounted; 4 plus padding to the element boundary for VariableCounted (4 or 8). |
| `int? ElementStride { get; }` | The distance between element starts: the element's FixedSize padded to the element boundary, or the FixedSize alone in an HLA 1.3 array; null when the element's size is variable. |
| `int? GetEncodedSize(int count)` | The size of an array of count elements: 0 elements gives FirstElementOffset; otherwise FirstElementOffset + (count - 1) × ElementStride + the element's size, with nothing after the last element. A NullTerminated string or NullTerminatedList has one octet more, its terminator. Null when the element's size is variable or the result exceeds int.MaxValue. A negative count throws ArgumentOutOfRangeException. |

### WireArrayLayout enum

How an array's element count is known. Values are explicit and never renumbered.

*How to get one:* WireArrayType.Layout

| Member | What it does |
|---|---|
| `Fixed = 0` | HLAfixedArray, or RPRlengthlessArray with a fixed cardinality: FixedCount elements, no count (R7). |
| `VariableCounted = 1` | HLAvariableArray: an HLAinteger32BE count, padding to the element boundary, then the elements (R8). |
| `LengthFromBuffer = 2` | RPRlengthlessArray with a Dynamic or range cardinality, or an HLA 1.3 0+/1+ array: no count; the elements fill the rest of the value. Only laid out in tail position, or as a record field whose count or length an earlier field gives. |
| `NullTerminated = 3` | RPRnullTerminatedArray or an HLA 1.3 RPR object ID: one-octet characters, then one zero octet that is not counted. Always a WireStringType. |
| `PaddingToBoundary = 4` | RPRpaddingTo32Array, RPRpaddingTo64Array or HLA 1.3 RPR padding known by name: as many zero octets as bring the next field to its boundary. No elements to address; only laid out as a record field. |
| `NullTerminatedList = 5` | The ID list of the RPR FOM 1.0 RTIObjectIdArrayStruct: null-terminated strings back to back, then one more zero octet that ends the list. The field before it gives its octets, that last one included. Only laid out as that record field. |

### WireStringType sealed class : WireArrayType

HLAASCIIstring or HLAunicodeString, recognised by name (the array's, or an HLAvariableArray element named HLAASCIIchar or HLAunicodeChar), never by element shape, with Layout VariableCounted and Boundary 4; or a RPR FOM null-terminated string, with Layout NullTerminated and Boundary 1.

*How to get one:* a WireType whose Kind is CharacterString

| Member | What it does |
|---|---|
| `WireTextEncoding TextEncoding { get; }` | Latin1 (count in octets; every null-terminated string) or Utf16BigEndian (count in UTF-16 code units, no BOM). |

### WireTextEncoding enum

The text encoding of a WireStringType. Values are explicit and never renumbered.

*How to get one:* WireStringType.TextEncoding

| Member | What it does |
|---|---|
| `Latin1 = 0` | HLAASCIIstring: one octet per character, ISO 8859-1 (R10). |
| `Utf16BigEndian = 1` | HLAunicodeString: UTF-16BE code units, no BOM (R11). |

### WireRecordType sealed class : WireType

A fixed record (an IEEE 1516 fixed record or an HLA 1.3 complex type).

*How to get one:* a WireType whose Kind is Record

| Member | What it does |
|---|---|
| `IReadOnlyList<WireField> Fields { get; }` | The fields in declaration order. |
| `bool TryGetField(string name, out WireField? field)` | The field with this name, ordinal ignoring case. A null name throws ArgumentNullException. |

### WireField sealed class

One field of a WireRecordType.

*How to get one:* WireRecordType.Fields or TryGetField

| Member | What it does |
|---|---|
| `string Name { get; }` | The field name. |
| `WireType Type { get; }` | The field's type (a synthesised array for an HLA 1.3 component with a cardinality). |
| `int? Offset { get; }` | The offset from the start of the record: after padding to the field's boundary, or, in an HLA 1.3 complex type, right after the field before it; null once an earlier field has a variable size (the field is unaddressable). |

### WireVariantType sealed class : WireType

A variant record: a discriminant followed by the payload of the alternative it selects. FixedSize is always null; use GetEncodedSize for one alternative. A RPRextendedVariantRecord also has the payload's size, 4 octets, between the discriminant and the payload; it has no path or node of its own: the decoder checks it and the builder writes it.

*How to get one:* a WireType whose Kind is Variant

| Member | What it does |
|---|---|
| `string DiscriminantName { get; }` | The discriminant's name, addressable as a path segment at offset 0. |
| `WireType DiscriminantType { get; }` | A WireEnumType, or a WireScalarType integer for non-standard FOMs. |
| `IReadOnlyList<WireAlternative> Alternatives { get; }` | The alternatives in declaration order, HLAother included. |
| `WireAlternative? OtherAlternative { get; }` | The HLAother default, or null. |
| `int PayloadBoundary { get; }` | V = max(1, the largest boundary over every alternative that has a datatype) (R9, carries UnverifiedLayoutRule). |
| `bool TryGetAlternative(string enumeratorName, out WireAlternative? alternative)` | The alternative that claims this enumerator name (ignoring case); otherwise OtherAlternative when the name is an enumerator of the discriminant; otherwise false. A null name throws ArgumentNullException. |
| `bool TryGetAlternative(long discriminantValue, out WireAlternative? alternative)` | The alternative whose DiscriminantValues contain the value; otherwise OtherAlternative; otherwise false. A number and the negative value of the same octets are one value, as for WireEnumType.TryGetEnumerator. |
| `int? GetEncodedSize(WireAlternative alternative)` | PayloadOffset plus the alternative's FixedSize (PayloadOffset alone for a no-data alternative); null when the alternative's size is variable. An alternative of another variant throws ArgumentException. |

### WireAlternative sealed class

One alternative of a WireVariantType.

*How to get one:* WireVariantType.Alternatives, OtherAlternative or TryGetAlternative

| Member | What it does |
|---|---|
| `string Name { get; }` | The alternative's own name in the FOM (for display). |
| `IReadOnlyList<string> EnumeratorNames { get; }` | The enumerators it claims, split on commas and trimmed; empty for HLAother. A name the discriminant does not have, or one an earlier alternative claims by name or by value (two enumerators of one value), is left out (WIRE1007). |
| `IReadOnlyList<long> DiscriminantValues { get; }` | The numeric values of those enumerators, as the FOM numbers them; empty for HLAother. |
| `bool IsOther { get; }` | True for the HLAother default. |
| `WireType? Type { get; }` | The payload type; null when the alternative carries no data. |
| `int PayloadOffset { get; }` | Where the payload starts, from the start of the variant: Pad(discriminant size, PayloadBoundary), or 8 for a RPRextendedVariantRecord, after the discriminant and the payload's size. In an HLA 1.3 complex type it is where the FOM lists the payload. The same for every alternative under R9; kept per alternative so a different verified rule changes no signature. |

### WireUnresolvedType sealed class : WireType

A type Wire cannot lay out. Boundary 1, FixedSize null, MinimumSize 0, Signature "?". The decoder turns its region into an opaque value with WIRE2009.

*How to get one:* a WireType whose Kind is Unresolved

| Member | What it does |
|---|---|
| `WireFindingKind Reason { get; }` | Why: a WIRE1xxx kind (NotApplicable and NoTypeInformation appear only here). |
| `string Message { get; }` | The same text as the model finding, for logs. No wording contract. |

### WireAssumptions [Flags] enum

The conventions and unverified rules a type's layout rests on, combined over every type reachable from it. Values are explicit and never renumbered; there is deliberately no combined default constant.

*How to get one:* WireType.Assumptions

| Member | What it does |
|---|---|
| `None = 0` | Laid out by verified or agreed rules only. |
| `ByteOrderAssumed = 1` | A multi-octet basic type had no stated byte order; big-endian was used. |
| `InterpretationFromName = 2` | A basic type's interpretation came from Wire's internal name table. |
| `EnumWidthFromName = 4` | An HLA 1.3 enumeration's width came from its name: an EnumNN suffix, RPRboolean (8 bits), or the 32-bit default. |
| `LengthFromBuffer = 8` | An array takes its count from the remaining octets (RPRlengthlessArray Dynamic or range, HLA 1.3 0+/1+). |
| `Hla13Cardinality = 16` | An HLA 1.3 member or component cardinality made a fixed array. |
| `Hla13ExactPacking = 32` | An HLA 1.3 complex type was laid out exactly as listed, with no padding the FOM does not list. |
| `ArrayEncodingInferred = 64` | An IEEE 1516 array with no encoding was taken as HLAfixedArray from its fixed cardinality. |
| `UnverifiedLayoutRule = 128` | A rule not yet checked against the standard's text shaped the layout (variant padding R9, odd basic sizes R2a). |
| `RprEncoding = 256` | A convention of the RPR FOM (SISO-STD-001-2015) shaped the layout: a null-terminated string, padding to a boundary, a list whose count or length another field gives, a variant record that states its payload's size, or an HLA 1.3 complex type that stands for a variant record or an array. |

### WireChoices sealed class

Chosen variant alternatives and array counts, keyed by path. Immutable, with value equality (`IEquatable<WireChoices>`).

*How to get one:* WireChoices.Empty, then the With methods; or FromAlternatives

| Member | What it does |
|---|---|
| `public static WireChoices Empty { get; }` | No choices. |
| `public static WireChoices FromAlternatives(IEnumerable<KeyValuePair<string, string>> alternatives)` | Variant path → enumerator name, for example an `IDictionary<string, string>`. A later duplicate key (ignoring case) replaces an earlier one. A null sequence, key or value throws ArgumentNullException. |
| `WireChoices WithAlternative(string variantPath, string enumeratorName)` | A copy with this alternative set (replacing any for the same path). Null arguments throw ArgumentNullException. |
| `WireChoices WithCount(string arrayPath, int count)` | A copy with this array count set. A negative count throws ArgumentOutOfRangeException. |
| `bool TryGetAlternative(string variantPath, out string? enumeratorName)` | The chosen enumerator name for this path, ignoring case. |
| `bool TryGetCount(string arrayPath, out int count)` | The count for this path, ignoring case. |
| `bool Equals(WireChoices? other)` | Same alternatives and counts, keys compared ignoring case, values ordinal. |
| `override bool Equals(object? obj)` | As Equals(WireChoices). |
| `override int GetHashCode()` | Consistent with Equals. |
| `override string ToString()` | The canonical form: alternatives as "PATH=Name" and counts as "PATH#n", sorted by key and joined by ";". Keys are upper-cased (invariant), so equal choices give equal text however their keys are spelt; enumerator names keep their spelling, as Equals does. A `\`, `;`, `=` or `#` in a key or name is escaped with `\`, so different choices never give the same text. Stable, so a caller can use it as a cache key. |

- Keys are paths as the caller spells them, subscripts included ("Spatial", "Foo[2].Bar"); they must match the path reached during resolution, ignoring case. Below a non-record variant payload the payload segment is the enumerator chosen for that variant, whichever of the alternative's enumerators a path uses.

### WireFieldLocation sealed class

Where a field path lands.

*How to get one:* WireType.TryResolvePath (no public ctor)

| Member | What it does |
|---|---|
| `string Path { get; }` | The path as resolved, root name included when one was given. |
| `WireType Type { get; }` | The type at that location (a field's type, an element type, the discriminant type, a payload type). |
| `int Offset { get; }` | The static offset from the start of the value. Locations whose offset depends on the data are WIRE4008 instead. |

### WireDecoder static class

Decodes or validates octets against a WireType, with the same rules the builder writes. Stateless and thread-safe. Never throws on content.

*How to get one:* static

| Member | What it does |
|---|---|
| `public static WireDecodeResult Decode(WireType type, byte[] value)` | Decodes the whole array; paths are relative (no root name). |
| `public static WireDecodeResult Decode(WireType type, byte[] buffer, int offset, int count, string? rootName)` | Decodes buffer[offset .. offset + count). Finding and value offsets are relative to offset; paths start with rootName when it is given. Copies the range once; the tree never references buffer. |
| `public static bool Validate(WireType type, byte[] buffer, int offset, int count, string? rootName, ICollection<WireFinding> findings)` | The same walk without a value tree: adds findings to findings and returns true when none of them is an Error. Allocates nothing on well-formed input. |

- A null type, buffer or findings throws ArgumentNullException; an offset or count outside buffer throws ArgumentOutOfRangeException; a read-only findings collection throws ArgumentException.
- Recoverable findings let the walk go on; unrecoverable ones (TooShort, NegativeCount, CountExceedsRemaining, PartialElement, PayloadSizeMismatch, NoMatchingAlternative unless the payload's size is stated, UnresolvedType, LimitExceeded) stop it, and the item where it stopped becomes one opaque value to the end of the range.
- At most 1,048,576 items (fields, array elements, discriminants and payloads, those of no octets included) are walked per call below the root; beyond that, WIRE2010. Elements of no octets need no octets, so Decode can build that many value nodes from a 4-octet count; Validate builds none.

### WireDecodeResult sealed class

A decoded value tree with its findings.

*How to get one:* WireDecoder.Decode (internal ctor)

| Member | What it does |
|---|---|
| `WireValue Value { get; }` | The root value; never null. |
| `IReadOnlyList<WireFinding> Findings { get; }` | Decode findings (WIRE2xxx, WIRE3xxx) in walk order, which rises with offset. Never null. |
| `bool HasErrors { get; }` | True when any finding is an Error. |
| `int ConsumedLength { get; }` | Octets the value occupies according to the data (count minus trailing octets); after a stop, the whole range. |

### WireValue sealed class

One node of a decoded value tree: a scalar, an enumeration value, a string, a record, an array, a variant or an opaque region.

*How to get one:* WireDecodeResult.Value, Children, TryFind (internal ctor)

| Member | What it does |
|---|---|
| `WireType Type { get; }` | The type of this node. |
| `string FieldPath { get; }` | The node's path in the TryResolvePath grammar ("" for the root when no root name was given). |
| `int Offset { get; }` | From the start of the decoded range. |
| `int Length { get; }` | Octets covered, padding before it excluded. |
| `IReadOnlyList<WireValue> Children { get; }` | A record's fields; an array's elements; a variant's discriminant, then its payload's fields (a record payload) or its one payload node (any other payload). Empty for scalars, enumerations, strings and opaque values. Never null. |
| `bool IsOpaque { get; }` | True when the octets were kept but not interpreted: after a stop, for a type that cannot be laid out, or for a payload of stated size that no alternative describes, after which decoding goes on. |
| `int? CountAsWritten { get; }` | The count read for a counted array or string, the element count of a length-from-buffer array or of a list another field counts, or the characters of a null-terminated string; null otherwise. |
| `EnumeratorValue? Enumerator { get; }` | For an enumeration value, the matching enumerator; null when the value is not in the FOM, and for other nodes. |
| `WireAlternative? Alternative { get; }` | For a variant, the alternative the discriminant selected; null otherwise. |
| `bool TryGetInt64(out long value)` | Integer, octet, boolean and enumeration values that fit a long. A value that has an enumerator is the FOM's own number for it, also above the maximum of a signed representation; TryGetUInt64, TryGetDouble and GetDisplayText give the same number. |
| `bool TryGetUInt64(out ulong value)` | The same values when non-negative. |
| `bool TryGetDouble(out double value)` | Floating-point values, and integer values converted (exact up to 2^53). |
| `bool TryGetText(out string? text)` | Strings, and arrays of character scalars (Latin-1 or UTF-16BE), exactly as written; a BOM is left out. |
| `byte[] GetBytes()` | A copy of the node's octets. |
| `string GetDisplayText()` | Invariant text: floats with "R", integers and enumeration values as decimals, booleans as true/false, text without trailing NULs, anything else as lowercase hex without separators. |
| `bool TryFind(string path, out WireValue? value)` | The descendant at this path (same grammar as TryResolvePath, relative to this node or starting with the root name), following indexes and the alternative actually decoded. A null path throws ArgumentNullException. |

### WireFinding sealed class

One finding from the model, the decoder, path resolution or the builder. Immutable.

*How to get one:* WireModel.Findings, WireDecodeResult.Findings, Validate's list, the error of a Try method, WireValueBuilder.ToBytes' list (no public ctor in 0.1)

| Member | What it does |
|---|---|
| `WireFindingKind Kind { get; }` | What the finding is. |
| `string Code { get; }` | "WIRE" and the kind's value in four digits, for example "WIRE2003". Stable. |
| `DiagnosticSeverity Severity { get; }` | Fixed per kind (WIRE2009 is Info for NA and no-type members). Reused from Lxn.Hla.Fom.Model. |
| `int? Offset { get; }` | Where in the value, never past the end of a decoded range; null for model and path findings. |
| `int? Length { get; }` | How many octets; null when Offset is null. |
| `string FieldPath { get; }` | The path concerned ("" for the whole value or type; the path reached so far for a path error; a field within the type for a model finding). Never null. |
| `string? TypeName { get; }` | The datatype at that location, or the type a model finding is about. |
| `string? Expected { get; }` | Display text (invariant culture), for example "4 octets" or the enumerators; no wording contract. |
| `string? Actual { get; }` | Display text of what was found, for example "3 octets", "12" or hex. |
| `IReadOnlyList<string> Choices { get; }` | For WIRE4006 and WIRE4007, the enumerator names that select an alternative (all of the discriminant's when it has an HLAother; for an integer discriminant, the values the alternatives claim); empty otherwise. Never null; a read-only copy. |
| `string Message { get; }` | A readable sentence; no wording contract. |
| `override string ToString()` | For example "WIRE2003 Warning @33+3 Spatial.Orientation: ...". For logs, with no wording contract. |

### WireFindingKind enum

What a finding is. Each value equals its code number; values are explicit and never renumbered or reused from 0.1.0 on. Ranges: 1xxx model, 2xxx layout at decode, 3xxx content at decode, 4xxx paths, 5xxx builder; 6xxx to 9xxx reserved. Severities and triggers are in wire-design.md, "Findings and codes".

*How to get one:* WireFinding.Kind, WireUnresolvedType.Reason

| Member | What it does |
|---|---|
| `Unspecified = 0` | Never raised; the enum's zero. |
| `UndefinedDataType = 1001` | A referenced datatype is defined nowhere. Error. |
| `UnsupportedEncoding = 1002` | An encoding that is neither standard nor a registered convention. Error. |
| `RecursiveType = 1003` | The type graph has a cycle. Error. |
| `UnsupportedConstruct = 1004` | A construct Wire does not lay out (sizes, Include, multi-dimensional, a cardinality that names a count field Wire cannot use, range alternatives, 1.3 string, the 1.3 type `any` outside the RPR records Wire knows, tail rule, oversize, more than 1,048,576 items, depth, signature length). Error. |
| `InvalidRepresentation = 1005` | A representation that is not a usable scalar. Error. |
| `InvalidDiscriminant = 1006` | A discriminant that cannot select alternatives. Error. |
| `InconsistentDefinition = 1007` | An unknown or doubly claimed alternative enumerator (by name or by value). Warning. |
| `EnumeratorValuesUnknown = 1008` | Enumerator values unreadable or missing. Warning. |
| `ByteOrderNotStated = 1009` | An IEEE 1516 multi-octet basic type without endian. Warning. |
| `NotApplicable = 1010` | Reason only: the member's datatype is NA. |
| `NoTypeInformation = 1011` | Reason only: the member has no datatype. |
| `TooShort = 2001` | Fewer octets than the item needs (for an object ID list, those its length states). Error. When the value ends inside the padding before the item, Offset is where the value ends and Length covers the absent padding and the item. |
| `TrailingBytes = 2002` | Octets after the root value. Warning. |
| `NonZeroPadding = 2003` | A padding octet is not zero. Warning. |
| `CountExceedsRemaining = 2004` | A count needs more octets than remain. Error. |
| `NegativeCount = 2005` | A count below zero. Error. |
| `CountOutsideCardinality = 2006` | A count outside the cardinality. Warning. |
| `PartialElement = 2007` | A length-from-buffer array ends inside an element (not when only the whole padding of its last element follows it). Error. |
| `PaddingAbsent = 2008` | The value ends where only padding would follow. Info. |
| `UnresolvedType = 2009` | The decoder reached an unresolved type. Warning, or Info for NA and no-type members. |
| `LimitExceeded = 2010` | More than 1,048,576 items in one call, or a length-from-buffer array of elements of no octets. Warning. |
| `PayloadSizeMismatch = 2011` | A RPRextendedVariantRecord states another payload size than its payload has, or the length of a RPR FOM 1.0 object ID list is not where the zero octet that ends it is. Error. |
| `EnumValueNotInFom = 3001` | A value matches no enumerator. Warning. |
| `NoMatchingAlternative = 3002` | The discriminant selects no alternative and there is no HLAother (see NoAlternativeDefined for the one exception). Error. |
| `InvalidString = 3003` | A lone UTF-16 surrogate. Warning. |
| `ByteOrderMarkPresent = 3004` | An HLAunicodeString starts with a BOM. Warning. |
| `StringNotTerminated = 3005` | A null-terminated string ends with the value, without its zero octet, or an object ID list lacks the zero octet that ends it. Warning. |
| `NoAlternativeDefined = 3006` | The value ends, or has only zero octets, after a discriminant whose enumerator the FOM declares without an alternative; read as no data. Info. |
| `PathSyntax = 4001` | Malformed path text. Error. |
| `RootNameMismatch = 4002` | The first segment is not the root name. Error. |
| `UnknownField = 4003` | No such field, discriminant or enumerator. Error. |
| `NotIndexable = 4004` | A subscript on a non-array. Error. |
| `IndexOutOfRange = 4005` | An index beyond the count. Error. |
| `VariantChoiceRequired = 4006` | A variant on the path has no choice. Error. |
| `UnknownAlternative = 4007` | The choice selects no alternative. Error. |
| `OffsetDependsOnData = 4008` | The location follows a variable-size item. Error. |
| `CountRequired = 4009` | A size needs a count that was not given. Error. |
| `UnresolvedPath = 4010` | The path goes through an unresolved type, or comes after an item that is, or holds, one with the alternatives chosen. Error. |
| `ValueOutOfRange = 5001` | The value does not fit the field, a discriminant set by path selects another alternative than the one chosen, a count or length field disagrees with its list or cannot state its number of elements (a harmonic order needs a square number of them), or the value is too large to build. Error. |
| `WrongValueKind = 5002` | The value's kind does not fit the field. Error. |
| `UnknownEnumerator = 5003` | No such enumerator. Error. |
| `TextNotEncodable = 5004` | A character the text encoding cannot hold, or an empty string in a null-terminated list. Error. |
| `WrongByteCount = 5005` | Raw octets of the wrong length. Error. |
| `ValueNotSet = 5006` | A leaf, or characters of a counted string, were never set and are written as zeros. Info. |
| `TypeNotEncodable = 5007` | An unresolved part has no octets set. Error. |

### WireValueBuilder sealed class

Builds one value of a type from values set by path, with the decoder's layout rules. Mutable and not thread-safe; use one per value.

*How to get one:* public ctor

| Member | What it does |
|---|---|
| `public WireValueBuilder(WireType type, string? rootName)` | A builder for type; paths start with rootName when it is given (the member-first form). A null type throws ArgumentNullException. |
| `public WireValueBuilder(WireType type, string? rootName, WireChoices? choices)` | The same, with alternatives and counts chosen up front (the discriminants are written from them). |
| `bool TryChooseAlternative(string variantPath, string enumeratorName, out WireFinding? error)` | Chooses the alternative for the variant at that path and writes the discriminant as the enumerator's first numeric value. Choosing again, even the same alternative, replaces the payload. |
| `bool TrySetCount(string arrayPath, int count, out WireFinding? error)` | Fixes an array's count, which may lie outside the cardinality (negative tests). Without it the count is the highest index set plus one. A negative count throws ArgumentOutOfRangeException. |
| `bool TrySet(string path, long value, out WireFinding? error)` | A signed value into an integer, octet, boolean or enumeration location, range-checked (WIRE5001), never truncated. An enumeration accepts values not in the FOM, and the FOM's own number of an enumerator that is the bit pattern of a signed representation. |
| `bool TrySet(string path, ulong value, out WireFinding? error)` | The same for an unsigned value. |
| `bool TrySet(string path, double value, out WireFinding? error)` | A floating-point location (float32 is range-checked), or an integer location when the value is integral. |
| `bool TrySet(string path, bool value, out WireFinding? error)` | 1 or 0 into a boolean, integer or enumeration location (HLAboolean included). |
| `bool TrySetEnumerator(string path, string enumeratorName, out WireFinding? error)` | An enumeration location set by enumerator name (ignoring case); WIRE5003 when unknown. |
| `bool TrySetText(string path, string text, out WireFinding? error)` | A string location (count or terminator written, Latin-1 or UTF-16BE without BOM), or a fixed array of characters (padded with zeros, WIRE5001 when too long). WIRE5004 for an unencodable character, a zero character in a null-terminated string included. |
| `bool TrySetBytes(string path, byte[] bytes, out WireFinding? error)` | Raw octets at a location; the length must equal its FixedSize (WIRE5005), except for variable-size and unresolved locations. `ToBytes` refuses a list of more elements than a decoder walks (WIRE5001). The array is copied. |
| `byte[] ToBytes(ICollection<WireFinding>? findings)` | Lays the value out: zero padding, counts and discriminants written, each field in its own byte order. Unset leaves are zero, one WIRE5006 Info each (none for a leaf of no octets, such as HLAtoken, and one for all the unset characters of a counted string); an unresolved part without octets is WIRE5007; a variant without a usable choice is WIRE4006 or WIRE4007; a discriminant set by path that selects another alternative than the one chosen is WIRE5001, its octets written as set; more than 1,048,576 items (fields, array elements, discriminants, payloads and string characters never set), or more octets than a byte array holds, is WIRE5001 and no octets. Findings go to findings when it is given. Never throws on content; may be called repeatedly. |

- Paths use the TryResolvePath grammar; a null path, text or bytes argument throws ArgumentNullException. Path errors are WIRE4xxx findings.
- A value ToBytes writes with no Error findings decodes with no findings, provided the values set lie in their types' domains (enumerators of the FOM), every count written lies within the cardinality (whether set with TrySetCount, taken from the highest index set, or 0 for an array never set), and raw octets set for a location are a valid encoding of it.
- Parsing numbers from text is not here: callers convert text to long, ulong, double, bool, string or byte[] themselves.

## Reused from Lxn.Hla.Fom

- `DiagnosticSeverity` (WireFinding.Severity), `Endianness` (WireScalarType), `PrimitiveKind` (WireScalarType), `FomCardinality` (WireArrayType), `EnumeratorValue` (WireEnumType, WireValue), `FomDataType` (WireType.DataType), and `FomDocument`, `FomAttribute`, `FomParameter` as inputs.
- Not used: `FomDiagnostic`, `FomDiagnosticCategory` and the FOM1xxx to FOM8xxx codes. Wire's findings have their own type and the WIRE prefix.
- No internal access: Wire uses only Lxn.Hla.Fom's public surface and has no InternalsVisibleTo from it.

## Deferred until an app needs it

Each comes back later without breaking callers (details in wire-design.md, "Deferred until an app needs it").

- WireModelOptions and Create(FomDocument, WireModelOptions): conventions off, another default byte order, more length-from-buffer encodings, a public encoding registry.
- Decode and Validate overloads with options (limits, padding and trailing checks).
- `ReadOnlySpan<byte>` and `Memory<byte>` overloads (would need System.Memory).
- A public WireFinding constructor; typed Expected and Actual values.
- WireModel.ResolveType(name) and a Document property.
- WireField.PaddingBefore and Index; WireArrayType.GetElementOffset(i) and a count-prefix size.
- Encoding from a WireValue; batch, streaming and lazy-tree helpers.
- Laying out multi-dimensional arrays, record Include, variant range notation and HLA 1.3 string/wstring (behaviour only; no API change).
- A "non-padded encoder" heuristic finding (a new WireFindingKind value).
