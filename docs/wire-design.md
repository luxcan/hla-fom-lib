# Lxn.Hla.Fom.Wire — design

Status: implemented. [wire-reference.md](wire-reference.md) lists the public surface type by type. `src/Lxn.Hla.Fom.Wire/PublicAPI.Shipped.txt` is the source of truth for signatures, as it is for Lxn.Hla.Fom.

Diagnostic codes: the FOMnxxx ranges (FOM1xxx to FOM8xxx) are frozen from 0.1.0 on; they are never reused. Wire does not touch them. It never creates a `FomDiagnostic`, never uses the FOM prefix, and adds no `FomDiagnosticCategory`. Its findings carry their own prefix, WIRE, in their own ranges (see "Findings and codes"), and those freeze the same way from Wire's first published version.

## Basis

The evidence for the encoding rules: each IEEE 1516.2-2010 rule was checked against the open-source encoder implementations we could read (four independent ones plus one port). A hand-built 60-octet RPR `Spatial` value in the tests is only a check that decoding, building and paths are consistent with each other. The standard's text itself was not at hand, so every rule carries a status saying what it rests on.

## Decisions at a glance

- **One model, built once.** `WireModel.Create(FomDocument)` resolves every datatype the document defines, every MIM catalogue type, the HLA 1.3 primitives (1.3 and Unknown documents only) and every attribute and parameter, eagerly. Afterwards it is read-only, lock-free and safe for concurrent reads. FOM content never throws; it becomes findings and unresolved types.
- **Member types, not datatype names, on the hot path.** `TryGetMemberType(FomAttribute)` returns the wire type of the member's value. It differs from the datatype when an HLA 1.3 cardinality changes the shape (`0+` becomes a length-from-buffer array), and it covers NA and `.fed`-only members without special cases.
- **Layout is part of the API.** Every type has `FixedSize`, `MinimumSize`, `Boundary`, a name-blind `Signature` and its `Assumptions`. Records give field offsets; arrays give the first element's offset, the stride and the size for n elements; variants give the payload boundary and each alternative's payload offset.
- **One finding type for everything.** Model problems, decode findings, path errors and builder errors are all `WireFinding`, with one `WireFindingKind` enum whose value equals its code number (WIRE1001...). This mirrors Lxn.Hla.Fom's one `FomDiagnostic` list.
- **The decoder never throws on bytes.** `WireDecoder.Decode` returns a value tree and findings; `WireDecoder.Validate` returns findings only and allocates nothing on well-formed input. Both take `(byte[], offset, count)` so RTI callback buffers are not copied first.
- **Paths are plain field paths.** `Spatial.WorldLocation.X`, `Foo[2].Bar`, `a[1][2]`; variant choices and array counts travel in one immutable `WireChoices` value, keyed by path as spelt, ignoring case.
- **Encoding is a builder.** `WireValueBuilder` sets values by path in each type's own byte order, writes counts, discriminants and zero padding, and range-checks instead of truncating. Parsing values from text stays with the caller.
- **Conventions are explicit, never silent.** HLA 1.3 and RPR conventions are on (there is no options type in 0.1). Each one marks the types it shaped through `WireAssumptions`; anything Wire cannot lay out by a rule or a named convention is unresolved, never guessed.
- **Small and dependency-free.** One namespace, `Lxn.Hla.Fom.Wire`; 23 public types; netstandard2.0; usable from C# 7.3; depends only on `netstandard` and `Lxn.Hla.Fom`. It reuses `Endianness`, `PrimitiveKind`, `DiagnosticSeverity`, `FomCardinality` and `EnumeratorValue` from Lxn.Hla.Fom.Model.

## Principles

- **The standard is the authority.** IEEE 1516.2-2010 decides the rules. Where other implementations differ from a rule, Wire follows the rule.
- **Never guess.** A custom encoding not in the registry, a record `Include`, an HLA 1.3 `string`, a multi-dimensional cardinality: each resolves to a `WireUnresolvedType` with a reason. The decoder still decodes everything up to that point.
- **Rules, conventions and policy are kept apart.** A rule comes from the standard (with a status saying how it was checked). A convention comes from RPR or HLA 1.3 practice and sets an `Assumptions` flag on the types it shaped. A policy is Wire's own choice where the standard is silent (how severe trailing bytes are). The docs label each.
- **Unverified rules are flagged in code, tests and docs, not at run time.** They are statements about the rule, not faults in the data, so they raise no findings. A type laid out by one carries `WireAssumptions.UnverifiedLayoutRule`, so a caller can still say so.
- **Programmer errors throw; content never does.** A null argument, an offset or count outside the buffer, or a negative count throws. Bad bytes, bad FOM content and bad paths are findings.
- **Same rules everywhere.** Layout, decoder, path resolution and builder share one implementation of each rule, so a value the builder writes always decodes without findings.
- **Add something only when it is needed.** Everything left out is listed under "Deferred" with its non-breaking way back.

## Examples

The samples follow each other in one method. `fom` is a loaded document with the RPR FOM 2.0 class `BaseEntity`; its attribute `Spatial` is a variant record.

**Create the model and decode a value**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire;

FomDocument fom = FomLoader.Load("rpr.xml").Document;
WireModel wire = WireModel.Create(fom);   // once per document; never throws on FOM content
foreach (WireFinding finding in wire.Findings) {
    Console.WriteLine(finding);           // a type that cannot be laid out is a finding, never a guess
}

if (!fom.TryGetObjectClass("BaseEntity", out var entity)
    || !entity.TryGetAttribute("Spatial", out var member)
    || !wire.TryGetMemberType(member.Attribute, out var spatial)) {
    return;
}

byte[] octets = new byte[60];             // the octets of one attribute value
octets[0] = 2;                            // DRM_FPW
WireDecodeResult decoded = WireDecoder.Decode(spatial, octets, 0, octets.Length, "Spatial");
if (decoded.Value.TryFind("Spatial.WorldLocation.X", out var x) && x.TryGetDouble(out double metres)) {
    Console.WriteLine(metres + " at octet " + x.Offset);   // 0 at octet 8
}
```

The findings of `Decode` give the place and the expected and actual octets. For this `Spatial` value (1-octet discriminant, payload boundary 8, `SpatialFPStruct` of 52 octets with boundary 8; 60 octets in all):

| Octets given | Code | Offset+Length | FieldPath | Expected | Actual |
|---|---|---|---|---|---|
| the 60-octet value | none | | | | |
| 59 octets | WIRE2001 TooShort | 56+4 | `Spatial.VelocityVector.ZVelocity` | `4 octets` | `3 octets` |
| 64 octets | WIRE2002 TrailingBytes | 60+4 | `Spatial` | `60 octets` | `64 octets` |
| octet 34 = 0x7F | WIRE2003 NonZeroPadding | 33+3 | `Spatial.Orientation` (padding belongs to what follows it) | `000000` | `007f00` |
| octet 0 = 0x0C, no `HLAother` | WIRE3001 EnumValueNotInFom, then WIRE3002 NoMatchingAlternative | 0+1 | `Spatial.DeadReckoningAlgorithm` | the enumerators | `12` |

**Check a value without building a tree**

```csharp
var findings = new List<WireFinding>();
bool valid = WireDecoder.Validate(spatial, octets, 0, octets.Length, "Spatial", findings);   // false when an Error was added; allocates nothing on a clean value
```

**Resolve a field path**

```csharp
WireChoices choices = WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW");
if (spatial.TryResolvePath("Spatial", "Spatial.WorldLocation.X", choices, out var location, out var error)) {
    Console.WriteLine(location.Offset + ", " + location.Type.FixedSize);   // 8, 8
}

if (!spatial.TryResolvePath("Spatial", "Spatial.WorldLocation.X", WireChoices.Empty, out location, out error)) {
    Console.WriteLine(error.Code + ": " + string.Join(", ", error.Choices));   // WIRE4006 and the enumerators to choose from
}
```

An offset that depends on the data is WIRE4008; it comes from the decoded value, `WireValue.Offset`.

**Show a type's layout**

```csharp
if (wire.TryGetType("SpatialFPStruct", out var type) && type is WireRecordType record) {
    Console.WriteLine(record.FixedSize + " octets, boundary " + record.Boundary + ", " + record.Signature);
    foreach (WireField field in record.Fields) {
        Console.WriteLine(field.Name + " at " + field.Offset + ": " + field.Type.FixedSize);   // padding is the gap between two fields
    }
}
```

Two types with equal signatures encode the same way, whatever their names, unless a part is unresolved (`IsResolved` is false).

**Build a value**

```csharp
var builder = new WireValueBuilder(spatial, "Spatial", choices);   // writes the discriminant of the chosen alternative
if (!builder.TrySet("Spatial.WorldLocation.X", -2500000.0, out error)) {
    Console.WriteLine(error);
}

var unset = new List<WireFinding>();
byte[] value = builder.ToBytes(unset);    // 60 octets; one WIRE5006 (Info) for each field left at zero
Console.WriteLine(value.Length + " octets, " + unset.Count(f => f.Kind == WireFindingKind.ValueNotSet) + " fields not set");
```

`MarkingData` of the RPR `MarkingStruct` is an array of octets, not of characters, so it is set with `TrySetBytes`; `TrySetText` is WIRE5002 there.

**An HLA 1.3 document**

```csharp
WireModel hla13 = WireModel.Create(FomLoader.Load("harbour.fed", "harbour.omt").Document);
foreach (WireType assumed in hla13.Types.Where(t => (t.Assumptions & WireAssumptions.ByteOrderAssumed) != 0)) {
    Console.WriteLine(assumed.Name + ": " + assumed.Assumptions);   // HLA 1.3 states no byte order, so big-endian is assumed
}
```

## Resolution: from a FOM datatype to a wire type

`WireModel.Create` maps every datatype once:

| FOM datatype | Wire type | Notes |
|---|---|---|
| `BasicDataType` | `WireScalarType` | `SizeInBits` must be a positive multiple of 8 (else WIRE1004). Byte order from `Endianness`; when Unspecified on a type wider than one octet, big-endian with `ByteOrderAssumed` (and WIRE1009 for an IEEE 1516 document). |
| `SimpleDataType` | `WireScalarType` | The representation's scalar, under the simple type's own name. Chains of simple types are followed; anything that does not end in a basic type is WIRE1005. |
| `EnumeratedDataType` | `WireEnumType` | Size, boundary and byte order of its representation (which must be an integer-like scalar, else WIRE1005). HLAboolean is one. |
| `ArrayDataType` named `HLAASCIIstring` or `HLAunicodeString`, or an `HLAvariableArray` whose element is named `HLAASCIIchar` or `HLAunicodeChar` | `WireStringType` (a `WireArrayType`) | Recognised by name only, never by element shape, so octet arrays such as `HLAopaqueData` and `HLAoctetPairLE` arrays stay generic arrays. |
| `ArrayDataType` with `RPRnullTerminatedArray` | `WireStringType` | Layout NullTerminated (see conventions). |
| `ArrayDataType` (other) | `WireArrayType` | Layout from `EncodingKind` and the registry (see conventions). |
| `FixedRecordDataType` | `WireRecordType` | A blank `Encoding`, or `HLAfixedRecord` ignoring case and trimmed; anything else is WIRE1002. A non-blank `Include` is WIRE1004. An HLA 1.3 complex type that stands for a RPR string, padding, array or variant becomes a `WireStringType`, `WireArrayType` or `WireVariantType` instead (see conventions). |
| `VariantRecordDataType` | `WireVariantType` | Same encoding check against `HLAvariantRecord`; `RPRextendedVariantRecord` is accepted too (see conventions). The discriminant must be an enumeration (or, for non-standard FOMs, an integer scalar), else WIRE1006. |
| anything that cannot be laid out | `WireUnresolvedType` | `Reason` is the WIRE1xxx kind, and the same finding is in `WireModel.Findings`. |

- Lookup follows `FomDocument.TryResolveDataType`: ignoring case, the document's tables first, then the MIM catalogue, then the HLA 1.3 primitives (Hla13 and Unknown documents only). The types the IEEE 1516-2025 MIM adds are the exception: they are resolved where a member or datatype refers to them, but `Types` does not list them and `TryGetType` does not find them.
- **Interpretation** (`WireScalarType.PrimitiveKind`): the basic type's own `PrimitiveKind`; otherwise the MIM entry of the same name (a FOM that redeclares the MIM keeps the standard meaning); otherwise the 1.3 primitive of the same name; otherwise Wire's fixed internal name table (`RPRunsignedInteger8BE`, `16BE`, `32BE` and `64BE`, the basic types of RPR 2.0, are UnsignedInteger; simple types named `HLAASCIIchar` and `HLAunicodeChar` are Character), flagged `InterpretationFromName`; otherwise null, meaning raw octets of a known size. Nothing is guessed from `Interpretation` text.
- **Enumerator values** come from `EnumeratorValue.NumericValues`. When they are empty (non-decimal text, or an HLA 1.3 enumerator with no `Representation` whose type does not auto-sequence, or auto-sequences but gives some other enumerator an explicit `Representation`; Lxn.Hla.Fom fills auto-sequenced values when it parses the OMT, and leaves that mixed case unnumbered rather than guess how the two interact) the type has `HasKnownValues` false and WIRE1008 is raised. Such an enumeration still decodes as its representation, without the membership check; a variant that needs it as its discriminant is unresolved (it cannot choose an alternative).
- **Numbers above a signed maximum:** a FOM from before the unsigned basic types may number an enumerator from 2^(n-1) to 2^n - 1 over a signed representation of n bits (33660 over `HLAinteger16BE`). The number is then the bit pattern: decoding, membership, discriminants, choices and building all match the octets (`837c`), and every number shown for the enumerator is the FOM's own (33660, not -31876). `TryGetEnumerator` and `TryGetAlternative` take either. Two numbers of the same octets, such as -1 and 65535, are one value, which the first keeps. A value no enumerator has is shown as the representation reads it. This covers representations of 8 to 32 bits: a number above 9223372036854775807 is not read, so an enumerator with one has no known value (WIRE1008).
- **Variants:** each alternative's `EnumeratorNames` are mapped to the discriminant's values. A name not in the discriminant type is ignored with WIRE1007; an enumerator claimed by two alternatives goes to the first, with WIRE1007, and so does an enumerator whose value an earlier alternative already holds (two enumerators of one value): the later one is left out whole, so every value selects one alternative. `HLAother` is the default alternative. An alternative with no datatype, or NA, carries no data. Range notation (`[A..C]`) is WIRE1004.
- **Members:** the member's datatype, except where an HLA 1.3 cardinality changes it (see conventions). A null datatype (a `.fed` read without its `.omt`) gives a `WireUnresolvedType` with Reason NoTypeInformation; NA gives one with Reason NotApplicable. Neither raises a model finding.
- **Catalogue findings:** a catalogue type (MIM or HLA 1.3 primitive) raises findings only when a document datatype or member uses it. An unused one that cannot be laid out, such as the HLA 1.3 `string`, `wstring` or `long double`, is still in `Types` and found by `TryGetType` as a `WireUnresolvedType`, but raises nothing and does not set `HasErrors`.
- **Guards:** all size arithmetic is 64-bit, and a size above `int.MaxValue` is WIRE1004. A cycle is WIRE1003. Nesting deeper than 32 levels is WIRE1004. A signature longer than 65,536 characters (64 Ki) is WIRE1004: a signature copies its parts' signatures, so a type holding one lower type twice doubles at each level, and a 30-line FOM could otherwise need more than the largest string. A type whose value holds more than 1,048,576 items (see "Limits" under Decoding: fields, array elements, discriminants and payloads, counted with every counted or length-from-buffer array empty and every variant at its largest alternative) is WIRE1004 too, because no decoder call could walk it: it bounds the work of decoding, building and sizing a value whatever the FOM, such as one whose records each hold the one below them twice, which the signature guard does not catch when it writes a run of identical fields as `T*n`. The type is unresolved with signature `?`, so the types above it stay laid out with `IsResolved` false.
- **Assumptions propagate upwards:** a record whose field was shaped by a convention carries that flag too, and `IsResolved` is false if anything reachable is unresolved.

## Encoding rules

Offsets are measured from the start of the attribute or parameter value. "Boundary" is the octet boundary; Pad(x, b) rounds x up to a multiple of b.

Status:
- **Verified**: checked against a primary source, the public IEEE 1516-2010 MIM file (see the catalogue check in api-design.md).
- **Implementations agree**: the open-source implementations we checked agree, but the IEEE 1516.2-2010 text has not been read for this rule. It counts as unverified: the code carries an `UNVERIFIED: IEEE 1516.2-2010` comment and its test name contains `UnverifiedRule`.
- **Policy**: Wire's own choice where the standard is silent or the input is non-standard.

| # | Rule | Status | Evidence |
|---|---|---|---|
| R1 | Offsets and padding are computed from the start of the attribute or parameter value. | Implementations agree | All four implementations align relative to the start of the value. |
| R2 | A basic type's boundary is its size in octets; its byte order is its own (`Endianness`); integers are two's complement and floats IEEE 754. | Implementations agree | Four independent implementations. |
| R2a | A basic type whose size is not a power of two (for example 3 octets) has its boundary rounded up to the next power of two (3 octets: boundary 4). | Unverified, no evidence | No implementation covers it. Rounding up keeps every boundary a power of two, so the largest boundary in a record, array or variant is a multiple of every other one and padding measured from the aggregate's start agrees with padding from the start of the value (R1); with boundary = size, a 3-octet field beside a 2-octet one would be placed differently by the two. Such types carry `UnverifiedLayoutRule`. |
| R3 | `HLAoctet` is one octet (byte order irrelevant, declared Big); `HLAtoken` is a fixed array of `HLAbyte` with cardinality 0, so its size is 0 and its boundary 1. | Verified | MIM file (see api-design.md). |
| R4 | Simple and enumerated types encode as their representation (size, boundary, byte order). | Implementations agree | The one implementation with a generic enumeration helper; the others encode HLAboolean as its representation. |
| R5 | `HLAboolean` is an enumeration over `HLAinteger32BE`, false 0 and true 1. | Verified (layout) | MIM file; four implementations agree. Decoding non-zero as true and reporting other values as WIRE3001 is Policy. |
| R6 | Fixed record: pad before each field to that field's boundary; the record's boundary is the largest field boundary; nothing after the last field. | Implementations agree | Three conformant implementations; a fourth adds no padding anywhere and is non-standard. |
| R7 | `HLAfixedArray`: no count; each element starts on the element boundary (stride = element size padded to the element boundary); nothing after the last element; the array's boundary is the element's. | Implementations agree | Three conformant implementations; one non-standard encoder writes a count before fixed arrays. |
| R8 | `HLAvariableArray`: an `HLAinteger32BE` count, then padding up to the element boundary, then the elements as in R7; the array's boundary is max(4, element boundary), taken from the element type even with zero elements. | Implementations agree | Three implementations; the non-standard encoder writes no padding after the count. |
| R9 | `HLAvariantRecord`: V = max(1, the largest boundary over all alternatives that have a datatype, `HLAother` included); the payload starts at Pad(discriminant size, V); the record's boundary is max(discriminant boundary, V); a no-data alternative still has its padding written. | Implementations agree (3 of 3 that pad) | The three implementations with variant code that pad all use every alternative's boundary, never only the chosen one's. Types carry `UnverifiedLayoutRule`. |
| R10 | `HLAASCIIstring`: count = octets, Latin-1. | Verified (layout); Implementations agree (Latin-1) | MIM file: variable array of `HLAASCIIchar` over `HLAoctet`. |
| R11 | `HLAunicodeString`: count = UTF-16 code units, UTF-16BE, no BOM. | Verified (layout); Implementations agree (no BOM) | MIM file: variable array of `HLAunicodeChar` over `HLAoctetPairBE`. One implementation writes a BOM and counts it; tolerating that is Policy (WIRE3004). |
| R12 | Trailing octets after the root value are a Warning (WIRE2002); non-zero padding is a Warning (WIRE2003); neither stops decoding. | Policy | None of the implementations checks either; some senders leave both. |
| R13 | A value that ends exactly where padding would precede nothing (a no-data alternative, an empty `HLAvariableArray`) is accepted with WIRE2008 Info. | Policy | Two implementations write that padding; a third omits it. |
| R14 | Multi-dimensional cardinality, record `Include` (IEEE 1516-2025) and variant range notation are not laid out (WIRE1004). | Policy until verified | No checked source; never guessed. |

## HLA 1.3 and RPR conventions

"GRIM" is SISO-STD-001-2015, the guidance for RPR FOM 2.0; it says the HLA 1.3 and IEEE 1516 forms of that FOM encode identically. All conventions are on in 0.1 (no options type). Each marks the types it shaped through `WireAssumptions`, so a caller can show it; none raises a finding unless something is actually wrong.

| Convention | Rule | Flag |
|---|---|---|
| Byte order | HLA 1.3 primitives wider than one octet, and IEEE 1516 basic types with no `<endian>`, are big-endian (the RPR and network convention). For 1516 a missing `<endian>` is also WIRE1009 Warning, because the FOM should state it. | `ByteOrderAssumed` |
| Interpretation by name | `RPRunsignedInteger8BE`, `16BE`, `32BE` and `64BE` (GRIM 6.8.4), `HLAASCIIchar`, `HLAunicodeChar` from a fixed internal table (see resolution). | `InterpretationFromName` |
| `EnumNN` width | An HLA 1.3 enumeration has no representation: `…Enum8/16/32/64` gives an unsigned integer of that width; `RPRboolean` 8 bits (the RPR FOM 2.0 IEEE 1516 file makes it an `HLAoctet`, and SISO-STD-001-2015 says both forms encode identically); otherwise 32 bits. Always unsigned. RPR 1.0 also states widths in notes (9, 10 and 11: 8, 16 and 32 bits); where a note and the name differ, the name is used. | `EnumWidthFromName` |
| 1.3 member cardinality `0+` / `1+` | The member's type becomes a length-from-buffer array named `X[]` (the common `<type>[]` convention). `1+` with no elements is WIRE2006. | `LengthFromBuffer` |
| 1.3 member cardinality n > 1 | The member's type becomes a fixed array `X[n]`. Policy, where this table is otherwise silent: (1) any fixed count other than 1, including 0 and `[0..0]`, gives a fixed array `X[n]`; (2) any other stated count (a range `[a..b]` with a ≠ b, `n+` for n ≥ 2, Dynamic) gives a length-from-buffer array `X[]`; (3) these member and component conventions also apply to documents of unknown standard; (4) IEEE 1516 documents ignore a member or field cardinality; (5) a synthesised array adds one nesting level, counted against the limit of 32; (6) a bare `0-1` is read as `[0..1]`: an absent value is an empty array and a present one is `X[0]`. Octets after that one value are read as further elements: a whole second element is WIRE2006, and octets that do not fill one are WIRE2007; neither is WIRE2002. | `Hla13Cardinality` |
| 1.3 component cardinality | n > 1 gives a fixed-array field `F` with element paths `F[i]`, the same octets and paths as expanding the components inline. `0+`, `1+` and Dynamic give a length-from-buffer field, allowed only in tail position. Policy: the six rules of the member row apply to components too (a fixed count other than 1 gives a fixed-array field, any other stated count a length-from-buffer field). | `Hla13Cardinality`, `LengthFromBuffer` |
| 1.3 cardinality that names its count | `0+ (Field)` and `1+ (Field)` on a component: as many elements as the earlier field says, under the conditions of a count note (below). When the field is not such a count, for example because it is in the parent record, has no fixed offset or already counts another list, the record is WIRE1004: the tail rule never replaces a count the FOM names. | `LengthFromBuffer`, and `RprEncoding` on the record |
| 1.3 exact packing | GRIM 6.8.3: the HLA 1.3 form lists all its padding, and a sender adds none. So in an HLA 1.3 document a complex type is laid out exactly as listed: no padding of its own between fields (R6), between elements of an array a cardinality or a RPR array shape makes (R7), or before a payload (R9). `Boundary` stays the natural one but places nothing there. A type that states an encoding, such as a standard type, keeps the padding that encoding has, measured from where the type starts. Documents of unknown standard keep R6, R7 and R9. | `Hla13ExactPacking` on the record |
| 1.3 `string`, `wstring`, `long double` | No known encoding rule: unresolved (WIRE1004), never guessed. The one exception is a RPR object ID or user-defined tag, below. | |
| `RPRlengthlessArray` | No count (GRIM 6.8.5.1). A fixed cardinality gives that many elements (the HLAfixedArray layout); Dynamic or a range gives a length-from-buffer array, WIRE2006 outside the range. The GRIM counts padding octets in the array's size but refers to `HLAfixedArray` for them, which has none after the last element (R7), so a value may end with or without the whole padding of its last element: it belongs to the array, and is WIRE2003 when not zero. The builder writes none. All RPR encodings are compared ignoring case and trimmed. | `LengthFromBuffer` (not for a fixed cardinality) |
| `RPRnullTerminatedArray` | Characters, then one zero octet the cardinality does not count; the empty string is the zero octet alone (GRIM 6.8.5.2). Only over a one-octet `HLAASCIIchar`, for which alone the GRIM defines the NULL element, with a variable cardinality; anything else is WIRE1004. A value that ends without the zero octet is WIRE3005, a value of no octets included; a field after such a string is WIRE2001. A terminator missing before a later zero octet cannot be told. Text is read as Latin-1. | `RprEncoding` |
| `RPRpaddingTo32Array`, `RPRpaddingTo64Array` | Zero octets up to the next multiple of 4 or 8, measured from the start of the record that holds them (GRIM 6.8.5.3 and 6.8.5.4, and the FOM's own text). Only as a field of a record whose boundary is at least that, so on its boundary this is also a multiple from the start of the value; otherwise WIRE1004. Not zero: WIRE2003. Absent at the end of the value: WIRE2008 (R13). The GRIM's example for `IrregularGridAxisStruct` gives 6 octets for one element and none for eight; that leaves out the 4-octet count and would not end on a 64-bit boundary, so the rule (2 and 4) is followed. | `RprEncoding` |
| Count note | `RPRlengthlessArrayLength=Field` in a note a record field refers to: the lengthless list has as many elements as the earlier field says. The field must be an unsigned scalar of at most 4 octets at a known offset, and count one list only. A formula (`Order*Order+2*Order+1`) is not read, so such a record keeps the tail rule. | `RprEncoding` on the record |
| 1.3 RPR object IDs | A complex type of one `string` named `RTIobjectId` or `RPRUserDefinedTag` (RPR 2.0) is a null-terminated string. So is `RTIObjectIdStruct` in a RPR 1.0 FOM, recognised by its ID list of cardinality `1+ (Length)`: RPR 1.0 states the terminator only for the strings of that list (note 5), and Wire applies the RPR 2.0 rule to a single ID too. Not applied when the list has another shape. | `RprEncoding` |
| RPR 1.0 object ID list | Note 5. `RTIObjectIdArrayStruct`, exactly `Length` (`unsigned short`), then `ID` (`RTIObjectIdStruct`, `1+ (Length)`): `Length` is the octets of `ID`, which is null-terminated strings back to back, then one more NULL that ends the list (layout NullTerminatedList). An empty list is `0001 00`. A length of more than remains is WIRE2001. When its last octet is not zero, or a NULL stands where a string would start before that octet, WIRE2011 and a stop. A length of 0, or strings that fill the length without the closing NULL, is WIRE3005 and decoding goes on after the length. | `RprEncoding` |
| RPR 1.0 opaque values | The type `any` has no known encoding (WIRE1004) except in two records, recognised by exact name and fields, where it is an array of octets. `VariableDatumStruct` (notes 46 and 47): `DatumLength` is the length of `DatumValue` in bits, rounded up to whole octets, and `Padding` brings the value to a multiple of 64 bits; the value is always 8 octets into its record, so this is padding to 8 from the record's start, wherever the datum itself starts. `AttributePairStruct`: `ValueLength` is the octets of `Value`, with no padding before the next pair. Each octet is one item, so a value of more than 1,048,576 octets is WIRE2010. | `LengthFromBuffer`, and `RprEncoding` on the record |
| RPR 1.0 modulation | Note 52. `ModulationStruct` has one field, of cardinality `0-1`, present only for one value of a sibling attribute, which Wire cannot see. On its own it takes no octets or one value (`SINCGARModulation[0]`). An absent one leaves no octets, so in a member list (`0+`, `1+` or Dynamic) no element can be absent: the element is the same record with its field present, and the list may be empty (cardinality `0+`), which is what a value without the field looks like. Paths are `ModulationParameters[0].SINCGARModulation.FHNetID`. The same holds for any complex type whose only field is a bare `0-1`. In any other place, such as a member of a stated number of them, it is WIRE1004. The element type of such a list is therefore not the instance `WireModel.TryGetType` gives for the name. | `LengthFromBuffer` |
| RPR 1.0 spherical harmonic antenna | Note 12: taken from DIS as it is, off the usual alignment. `SphericalHarmonicAntennaStruct`, recognised by exact name and fields: `Order` (a `char` in the FOM, read as an unsigned number of one octet), `Coefficients` (`float`), then `ReferenceSystem` (one octet). For order N there are (N + 1) * (N + 1) coefficients. **That count comes from DIS and RPR 2.0, not from RPR 1.0**, which only says `1+`. The builder writes the order from the coefficients; a number that is no such square, none included, is WIRE5001 on `Order`. The RPR 2.0 type starts with another `Order` and is not matched. | `LengthFromBuffer`, and `RprEncoding` on the record |
| 1.3 RPR arrays | GRIM page 180, note 6: arrays become complex types with the same encoding. A complex type of only a `0+` or `1+` field with its own name is the lengthless array; `NumberOf…` (`unsigned long`), then exactly the padding an `HLAvariableArray` has, then such a field is the counted array. Any other shape stays a record. | `LengthFromBuffer`, `RprEncoding` |
| 1.3 RPR variants | GRIM 6.8.7, RPR 1.0 notes 7 and 34. A complex type of an enumeration, any listed padding, and fields `0-1 (Field = Enumerator)` that each name the enumeration and a different value is the variant record, its payload right after the listed padding. In a document of unknown standard the padding must be exactly what a variant has (R9). RPR 1.0 note 8: for `Other` and `OmniDirectional` the `AntennaPatternStruct` is empty, so each that the enumeration has and no field claims is an alternative without data. Any other shape is WIRE1004, among them a condition on a field of the parent record. | `RprEncoding` |
| 1.3 RPR padding by name | `OctetPadding32Array` and `OctetPadding64Array` (GRIM 6.8.1.4), and `octet` `0+` fields named `AutoPaddingTo16` and `AutoPaddingTo32`, as the padding arrays above. The HLA 1.3 form of RPR 2.0 files uses these field names; the GRIM asks for explicit padding fields (page 181, note 7) but does not name them. | `RprEncoding` |
| An enumerator with no alternative | Except for the antenna patterns of RPR 1.0 note 8 (above), no source says what follows a discriminant whose enumerator the FOM declares without giving it an alternative (and with no `HLAother`). When the value ends there, or has only zero octets from there to its end, it is read as carrying no data, with WIRE3006 (Info): the GRIM (9.7.4.2) has an entity that is part of no other set all of `IsPartOf` to zero, and does not say how long the location then is. With any other octet after it, WIRE3002, because FOMs do leave out alternatives that carry data. In a list without a count, zeros could be further elements, so there the value must end. | |
| `RPRextendedVariantRecord` | The discriminant, a 32-bit big-endian unsigned size of the payload in octets, the payload (GRIM 6.8.5.5). Only after a 4-octet discriminant and with a payload boundary of at most 8, where alignment and "immediately after" agree, and with no payload that takes every remaining octet; otherwise WIRE1004. A size of more than remains is WIRE2001, one the payload does not have WIRE2011. A payload no alternative describes is kept as opaque octets and decoding goes on after it: a value the FOM does not declare is WIRE3001 only, a declared one WIRE3006 when its payload is empty and WIRE3002 when it is not. The size has no path; the builder writes it. In HLA 1.3, the variant shape above with an `unsigned long` field `AlternativeLengthInBytes` in place of the padding, a name the HLA 1.3 form of RPR 2.0 files uses and the GRIM does not give. | `RprEncoding` |
| Other custom encodings | Unresolved (WIRE1002), never treated as lengthless. | |
| No `<encoding>` on a 1516 array | Fixed cardinality: HLAfixedArray. Any other cardinality: unresolved (WIRE1002). | `ArrayEncodingInferred` |

**Tail position.** A length-from-buffer array takes every remaining octet of its region, so it is laid out only where its region ends at the end of the value: as the member's own type, as the last field of a record that is itself in tail position, or as a variant payload in tail position. Anywhere else the containing type is unresolved (WIRE1004), except a record field whose count or length an earlier field gives. The element count is the remaining length divided by the stride; a cut-off last element is WIRE2007, but the whole padding of the last element may follow it (see `RPRlengthlessArray`).

## Field paths and choices

- **Grammar:** segments separated by `.`; each name may carry any number of `[i]` subscripts (`a[1][2]` indexes nested arrays); a path may start with `[i]` when the root is an array. Indexes are non-negative decimal integers. Names match ordinally, ignoring case.
- **Root name:** `TryResolvePath(rootName, path, …)` with a root name expects the path's first segment to be that name (ignoring case), the member-first form. With null, the path is relative to the type and `""` is the root. The same rule gives finding and value paths in `Decode` and `Validate`: findings are relative when the root name is null, prefixed when it is given.
- **Records:** a segment names a field.
- **Arrays:** a subscript indexes an element. Fixed arrays are range-checked against `FixedCount`; counted and length-from-buffer arrays against the count in `WireChoices` when one is given, otherwise against the cardinality's maximum when it has one. Element i is at `FirstElementOffset + i * ElementStride`.
- **Variants,** in this order of precedence:
  1. A segment naming the discriminant addresses it, at offset 0, with no choice needed.
  2. Otherwise the alternative comes from `WireChoices`, keyed by the variant's path as reached so far, subscripts included, ignoring case. A missing choice is WIRE4006, whose `Choices` lists the enumerators that select an alternative (all of them when there is an `HLAother`). The choice is an enumerator name; an enumerator no alternative claims selects `HLAother` when there is one (otherwise WIRE4007). There is no implicit choice, even when only one alternative carries data.
  3. A record payload's fields are addressed directly under the variant (`Spatial.WorldLocation`).
  4. A non-record payload is addressed by an enumerator name of the chosen alternative (`RFModulationType.Amplitude`). Choices and counts below it are keyed by the enumerator chosen for the variant, whichever of the alternative's enumerators the path uses, as the decoder names the payload: with `Mod` claiming `AM` and `FM` and `AM` chosen, `FM.P` and `AM.P` both reach the payload's `P`, whose choice is keyed `AM`.
  The path never names the alternative itself.
- **Static offsets only:** a location after a variable-size item has no static offset (WIRE4008); its real offset comes from the decoded value. When the earlier item is, or holds, a type with no layout, it is WIRE4010, as no decoded value gives the offset either; a variant counts only with the alternative chosen for it, so one that merely has such an alternative is WIRE4008. The builder sets a location after any variant: `ToBytes` reports the payload it cannot write (WIRE5007).
- **`WireChoices`** is an immutable value: alternatives by variant path and counts by array path, keys spelt as the caller spells them and compared ignoring case. It has value equality, and its `ToString` is a canonical sorted form a caller can use as a cache key: keys upper-cased, so equal choices give equal text however their keys are spelt, and `\`, `;`, `=` and `#` in keys and names escaped with `\`, so different choices never give the same text. `FromAlternatives` accepts any `IEnumerable<KeyValuePair<string, string>>`, so an `IDictionary<string, string>` passes straight in from C# 7.3.

## Signatures

`WireType.Signature` is a name-blind, deterministic description of the wire format, computed at `Create`. Two types with equal signatures encode the same way. It is stable within a minor version; a change is release-noted.

| Shape | Signature | Example |
|---|---|---|
| Scalar | interpretation letter (`i` signed, `u` unsigned, `f` float, `c` character, `b` boolean, `x` octets or unknown), bits, then `be` or `le` above 8 bits | `i32be`, `f64le`, `u8`, `x16be` |
| Enumeration | `e(` representation `)` | `e(u8)`, `e(i32be)` for HLAboolean |
| String | `sa` (HLAASCIIstring), `su` (HLAunicodeString), `sz` (null-terminated) | |
| Fixed array | element, then `[n]` | `f32be[3]` |
| Counted array | element, then `[#]` | `f64be[#]` |
| Length-from-buffer array | element, then `[*]` | `{u16be,u16be}[*]` |
| List counted by another field | element, then `[=i]`, the counting field being at position i of the record | `{u16be,i32be[=0]}` |
| List whose length another field gives | `[=ib]` for a length in bits, `[=iz]` for the octets of a null-terminated list, `[=ih]` for a harmonic order; on its own a null-terminated list is `[z]` | `{e(u32be),u32be,x8[=1b],x8[pad8]}`, `{u16be,sz[=0z]}`, `{u8,~f32be[=0h],e(u8)}` |
| Padding to a boundary of n octets | element, then `[padn]` | `x8[pad4]` |
| Record | `{` fields `}`, records nested, never flattened; a run of identical adjacent fields is `T*n` | `{f64be*3}` |
| Field off its boundary (HLA 1.3) | `~` before a field that some value has off its natural boundary, measured from the start of the record | `{x8,~f64be}` |
| Elements off their boundary (HLA 1.3) | `~` after the bracket of an array in which an element after the first can start off its boundary | `{x8,~f64be}[~*]`, `[~4]`, `[~=0]` |
| Variant | `<`, the discriminant, `+u32be` when a payload size follows it, or `@n` when an HLA 1.3 FOM lists a payload offset n other than R9's, `\|`, the alternatives separated by `;`, then `>`. Each alternative is its discriminant values, as the octets read, joined by `/`, a `:`, then its type or `-` for no data. First the alternatives a value selects, sorted by smallest value; then, in declaration order, every other alternative that has a datatype (a second `HLAother`, or one whose enumerators were all dropped with WIRE1007), written with no values, because its boundary still counts towards V in R9; then `*` for the `HLAother` default. An alternative that is neither selected nor carries data changes no octet and is left out | `<e(u8)\|1:-;2/3:{f64be*3};*:->`, `<e(u8)\|1:i16be;:f64be>` |
| Unresolved | `?` | |

Padding is implied by the rules, so it is not written. An HLA 1.3 type has only the padding it lists; where a value then differs from the aligned layout, a `~` or `@n` says so, so an unmarked signature means the same octets in either HLA generation. An unresolved part (`?`) claims nothing, so nothing is marked because of it. Records are nested (nesting changes padding) and byte order is included, so a record of three float32 does not equal `float32[3]`, and LE does not equal BE.

## Decoding

- **Walk:** one pass with a running offset, using R1 to R13. Each item is checked for length before it is read; the check for an array is done in 64-bit arithmetic: for fixed-size elements `FirstElementOffset + (n - 1) * stride + size`, otherwise `n * element.MinimumSize`. `MinimumSize` is a lower bound, so this check never rejects a value that fits.
- **Recoverable** (the finding is recorded and decoding goes on): non-zero padding, an enumeration value not in the FOM, a count outside the cardinality, invalid string data, a BOM, missing final padding (R13), a string or object ID list without its zero octet (WIRE3005), a declared enumerator with no alternative and nothing but zeros after it (WIRE3006), a payload of stated size that no alternative describes.
- **Unrecoverable** (decoding stops): too short, a negative count, a count larger than the remaining octets, a discriminant with no alternative and no `HLAother` (except WIRE3006, or where the variant states its payload's size), a payload size its payload does not have, an object ID list that does not end where its length says, a cut-off element of a length-from-buffer array, an unresolved type, the item limit. The item where it stopped becomes one opaque value from its offset to the end of the buffer; enclosing records and arrays are closed there. No TrailingBytes finding follows a stop.
- **Padding ownership:** padding is reported on the path of the item it precedes: the next field, the first payload item after a discriminant (the variant itself for a no-data alternative), element `[0]` after a count.
- **Limits:** at most 1,048,576 items walked per call below the root: every record field, array element, discriminant and non-record variant payload counts as one, those of no octets (such as `HLAtoken` or an empty record) included; a string's characters do not. Beyond that WIRE2010 and a stop: before any element is walked when an array's count times the items each element holds at least is past the limit, otherwise at the item where the limit is reached. A length-from-buffer array whose elements take no octets is WIRE2010 at once ("unbounded"). The model does not lay out a type whose value would always hold more (WIRE1004), so the work of a call is bounded whatever the FOM. Elements of no octets need no octets, so a `Decode` of up to 1,048,576 of them, about 250 MB of value nodes, can come from a 4-octet count; a caller that needs a tighter bound on untrusted input should call `Validate`, which builds no nodes. Depth is bounded by the model's 32 levels. Both are internal constants in 0.1. Findings are not capped: each bad octet can add one, but each costs the same whatever the type (an enumeration's WIRE3001 Expected text is built once and shared).
- **Strings:** HLAASCIIstring text is Latin-1. HLAunicodeString text is UTF-16BE; a lone surrogate becomes U+FFFD with WIRE3003; a leading FE FF is left out of the text with WIRE3004, and the count is taken as written (that encoder counts it). Null-terminated text is Latin-1 up to the first zero octet.
- **Values:** integers and enumerations read in their own byte order; floats through the byte-swap and `BitConverter` route (no `BinaryPrimitives` on netstandard2.0). Scalars with an unknown interpretation keep their octets only.
- **Ownership:** `Decode` copies the decoded range once into a private array; no `WireValue` references the caller's buffer, so RTI callback buffers can be reused at once. `Validate` copies nothing.

## Encoding

- `WireValueBuilder` is created for one type, an optional root name and optional `WireChoices`. Values are set by path, with the same grammar as `TryResolvePath`.
- **Range-checked, never truncated:** `TrySet(path, 300)` on an 8-bit unsigned field is WIRE5001. An enumeration field accepts any integer that fits its representation, including values not in the FOM, so negative tests can be written, and the FOM's own number of an enumerator above the maximum of a signed one. `TrySetBytes` writes raw octets; its length must equal the location's fixed size (WIRE5005), except for variable-size and unresolved locations, which take any length.
- **Structure:** `TryChooseAlternative` picks an alternative and writes the discriminant as the first numeric value of the named enumerator. `TrySetCount` fixes an array's count, which may be outside the cardinality (for negative tests). Without it the count is the highest index set plus one.
- **Written without being set:** padding arrays, the terminator of a null-terminated string or list, and a field that gives the count or length of a list (from the list's elements, its chosen count, or its raw octets when they are whole elements). A length in bits is written as 8 times the octets; one set by path may be any number of bits that takes the same octets. A harmonic order N is written for (N + 1) * (N + 1) coefficients, so a list of them never set is WIRE5001. A count set by path that disagrees with the list, one that does not fit its field, or raw octets that do not show the count is WIRE5001. A count in `WireChoices` for a null-terminated string gives its size only; `ToBytes` without its text is WIRE5002. A null-terminated string and padding are set only as a whole: a subscript is WIRE4004 and `TrySetCount` WIRE5002. A string without text in a null-terminated list would end it, so it is WIRE5004.
- **`ToBytes`:** lays the value out with the decoder's rules: each field in its own byte order, zero padding, counts and discriminants written, HLAunicodeString without a BOM, padding after the discriminant of a no-data alternative written. Unset fields are zero, with one WIRE5006 Info per unset leaf (array elements included; a leaf of no octets, such as `HLAtoken`, has nothing written and no finding; an array never set and given no count is written empty, with one WIRE5006; the characters of a counted string that were never set are one WIRE5006 for the string). An unresolved part with no bytes set is WIRE5007 Error and contributes no octets. A variant with no usable choice is WIRE4006 or WIRE4007. A discriminant set by path that selects another alternative than the one chosen is WIRE5001; its octets are still written as set, for negative tests. It never throws on content and can be called again. A value of more items than the decoder's limit (1,048,576 fields, array elements, discriminants and payloads, those below raw octets for a fixed-size location, and for a list whose elements have a fixed size, included, and the characters of a counted string never set, which only a count asks for), or too long for a byte array, is WIRE5001 and gives no octets.
- A value `ToBytes` writes with no Error findings decodes with no findings (a property test), provided the values set lie in their types' domains (enumerators of the FOM), every count written lies within the cardinality (whether set with `TrySetCount`, taken from the highest index set, or 0 for an array never set), and raw octets set for a location are a valid encoding of it. An array never set is written empty with only a WIRE5006 Info, so one whose cardinality's minimum is above 0 decodes with WIRE2006.

## Findings and codes

`WireFindingKind` values equal their code numbers: `Code` is `"WIRE"` followed by the value in four digits. Values are explicit and never renumbered or reused from 0.1.0 on, the same rule as FOM1xxx to FOM8xxx. The ranges are by stage: 1xxx model, 2xxx layout at decode, 3xxx content at decode, 4xxx paths, 5xxx builder; 6xxx to 9xxx are reserved. Severity is fixed per kind except WIRE2009. Model findings about a catalogue type (MIM or HLA 1.3 primitive) are raised only when the document uses it (see "Resolution").

| Code | Kind | Severity | Raised when |
|---|---|---|---|
| WIRE1001 | UndefinedDataType | Error | A referenced datatype is defined nowhere (once per name; `TypeName` is the missing name). |
| WIRE1002 | UnsupportedEncoding | Error | A custom array encoding not in the registry; a record encoding that is not the standard one; a variant encoding that is neither the standard one nor `RPRextendedVariantRecord`; an IEEE 1516 array with no encoding and a non-fixed cardinality. |
| WIRE1003 | RecursiveType | Error | The type graph has a cycle. |
| WIRE1004 | UnsupportedConstruct | Error | Basic size missing, zero or not whole octets; record `Include`; a cardinality Wire does not support, such as a multi-dimensional one, or one that names a count field Wire cannot use; the 1.3 type `any` outside the RPR records Wire knows; a Range cardinality on HLAfixedArray with Minimum ≠ Maximum; variant range notation; 1.3 `string`, `wstring`, `long double`; a length-from-buffer array outside tail position; a null-terminated array over anything but one-octet `HLAASCIIchar`, or with a fixed count; padding outside a record, or to a larger boundary than the record's; HLA 1.3 conditional fields of no known shape; a size above `int.MaxValue`; more than 1,048,576 items for a decoder to walk; nesting deeper than 32; a signature longer than 65,536 characters. |
| WIRE1005 | InvalidRepresentation | Error | A simple or enumerated representation that does not resolve to an integer-like or basic scalar. |
| WIRE1006 | InvalidDiscriminant | Error | A discriminant that is not an enumeration or integer scalar, or an enumeration whose values are unknown. |
| WIRE1007 | InconsistentDefinition | Warning | An alternative names an enumerator the discriminant does not have (ignored), or two alternatives claim one enumerator or one value (the first wins). |
| WIRE1008 | EnumeratorValuesUnknown | Warning | Enumerator values not readable as decimals, or missing (an HLA 1.3 enumerator with no `Representation` and no AutoSequence value, including every such enumerator of an AutoSequence type that also states an explicit `Representation`); the membership check is skipped. |
| WIRE1009 | ByteOrderNotStated | Warning | An IEEE 1516 basic type wider than one octet has no `<endian>`; big-endian is used. |
| WIRE1010 | NotApplicable | Info | Reason only (`WireUnresolvedType.Reason`): the member's datatype is NA. Never in `Findings`. |
| WIRE1011 | NoTypeInformation | Info | Reason only: the member has no datatype (a 1.3 `.fed` read without its `.omt`). Never in `Findings`. |
| WIRE2001 | TooShort | Error | Fewer octets than the item needs. `Offset`/`Length` = the item; when the value ends inside the padding before the item, they start where the value ends and cover the absent padding and the item, so `Offset` never lies past the range. Expected/Actual = octets the item needs and present. For an object ID list, the octets its length states. |
| WIRE2002 | TrailingBytes | Warning | Octets left after the root value. |
| WIRE2003 | NonZeroPadding | Warning | A padding run holds a non-zero octet. |
| WIRE2004 | CountExceedsRemaining | Error | An array count needs more octets than remain (64-bit arithmetic). |
| WIRE2005 | NegativeCount | Error | An HLAvariableArray count below zero. |
| WIRE2006 | CountOutsideCardinality | Warning | A count outside the Range cardinality, or a 1.3 `1+` array with no elements. |
| WIRE2007 | PartialElement | Error | A length-from-buffer array ends inside an element, and not just after the padding of the last whole one. |
| WIRE2008 | PaddingAbsent | Info | The value ends where only padding would follow (R13). |
| WIRE2009 | UnresolvedType | Warning (Info when the reason is NotApplicable or NoTypeInformation) | The decoder reached an unresolved type; the rest is opaque. |
| WIRE2010 | LimitExceeded | Warning | More than 1,048,576 items (fields, array elements, discriminants and payloads) below the root in one call, or a length-from-buffer array of elements of no octets ("unbounded"). |
| WIRE2011 | PayloadSizeMismatch | Error | A `RPRextendedVariantRecord` states another payload size than its payload has, or the length of a RPR 1.0 object ID list is not where the zero octet that ends the list is. |
| WIRE3001 | EnumValueNotInFom | Warning | A value matches no enumerator (HLAboolean other than 0 and 1 included; non-zero still reads as true). Expected is the enumerator list, one string shared by every finding on the type. |
| WIRE3002 | NoMatchingAlternative | Error | The discriminant selects no alternative and there is no `HLAother`, except where WIRE3006 applies. |
| WIRE3003 | InvalidString | Warning | A lone UTF-16 surrogate in an HLAunicodeString. |
| WIRE3004 | ByteOrderMarkPresent | Warning | An HLAunicodeString starts with FE FF (written by a non-standard encoder). |
| WIRE3005 | StringNotTerminated | Warning | A null-terminated string ends with the value, without its zero octet. `Offset` is where the zero octet should be. Also an object ID list without the zero octet that ends it; decoding goes on after its length. |
| WIRE3006 | NoAlternativeDefined | Info | The value ends, or has only zero octets, after a discriminant whose enumerator the FOM declares without an alternative; read as no data. |
| WIRE4001 | PathSyntax | Error | The path text is malformed. |
| WIRE4002 | RootNameMismatch | Error | The first segment is not the given root name. |
| WIRE4003 | UnknownField | Error | No such field (or discriminant, or enumerator of the chosen alternative). |
| WIRE4004 | NotIndexable | Error | A subscript on something that is not an array. |
| WIRE4005 | IndexOutOfRange | Error | An index beyond the fixed count, the given count or the cardinality's maximum. |
| WIRE4006 | VariantChoiceRequired | Error | A path or size goes through a variant with no choice; `Choices` lists the enumerators that select an alternative. |
| WIRE4007 | UnknownAlternative | Error | The choice names no enumerator of the discriminant, or one no alternative claims and there is no `HLAother`; `Choices` lists the enumerators that select an alternative. |
| WIRE4008 | OffsetDependsOnData | Error | The location comes after a variable-size item. |
| WIRE4009 | CountRequired | Error | A size needs the count of an array whose count is not fixed, or the length of a null-terminated string, and `WireChoices` has none. |
| WIRE4010 | UnresolvedPath | Error | The path goes through an unresolved type, or comes after an item that is, or holds, one with the alternatives chosen. |
| WIRE5001 | ValueOutOfRange | Error | The value does not fit the field (or text is too long for a fixed array); a discriminant set by path selects another alternative than the one chosen; a count or length field disagrees with its list or cannot state its number of elements (a harmonic order needs a square number of them); the value would hold more than 1,048,576 items (characters of a string never set included) or more octets than a byte array. |
| WIRE5002 | WrongValueKind | Error | The value's kind does not fit the field (a number into a record, text into a float). |
| WIRE5003 | UnknownEnumerator | Error | `TrySetEnumerator` or `TryChooseAlternative` with a name the type does not have. |
| WIRE5004 | TextNotEncodable | Error | A character above U+00FF for Latin-1, a lone surrogate, a zero character in a null-terminated string, or an empty string in a null-terminated list. |
| WIRE5005 | WrongByteCount | Error | `TrySetBytes` with a length other than the location's fixed size. |
| WIRE5006 | ValueNotSet | Info | A leaf was never set and is written as zeros; once for all such characters of a counted string. |
| WIRE5007 | TypeNotEncodable | Error | An unresolved part has no bytes set. |

`WireFindingKind.Unspecified = 0` exists only to give the enum a zero (CA1008); it is never raised.

## Threading, determinism and performance

- **Immutable after creation:** `WireModel`, every `WireType` subclass, `WireField`, `WireAlternative`, `WireChoices`, `WireFieldLocation`, `WireDecodeResult`, `WireValue` and `WireFinding`. All resolution happens inside `Create`; the one cache filled later, an enumeration's WIRE3001 Expected text, is built on first use and published by a single reference write, so a race only builds an equal string twice and concurrent reads need no locks.
- **Stateless:** `WireDecoder` is static and thread-safe.
- **Not thread-safe:** `WireValueBuilder`; use one per value.
- **Deterministic:** the same document gives the same types, the same `Types` order (the document's own datatypes in `AllDataTypes()` order, then the MIM catalogue, then the 1.3 primitives, skipping names an earlier entry hides), the same signatures and the same `Findings` in the same order (types in `Types` order, then members in class pre-order and declaration order; catalogue types only when the document uses them, see "Resolution"). The same type and octets give the same findings in walk order, which rises with offset.
- **Costs:** `Create` is linear in types plus members. `TryGetType` is a case-insensitive dictionary lookup; `TryGetMemberType` is a reference-keyed lookup, so it returns false for a member of a second load of the same FOM (documented on the method). Enumerator membership uses sets built at `Create`. `Decode` is linear in octets plus nodes and copies the range once. `Validate` allocates nothing on well-formed input; it allocates only the findings it adds and their path strings.
- **Tested:** a concurrent-read stress test on both targets, and a net10 test asserting zero allocated bytes (`GC.GetAllocatedBytesForCurrentThread`) for `Validate` on the `Spatial` sample value and on fixed records, enumerations, variants and arrays.

## Deferred until an app needs it

Each comes back later without breaking callers.

| Item | Use instead | How it comes back |
|---|---|---|
| `WireModelOptions` (conventions off, another default byte order, more length-from-buffer encodings, a custom encoding registry) | The 0.1 conventions, visible through `Assumptions` | New overload `Create(FomDocument, WireModelOptions)` with options required |
| Decode options (limits, turning padding or trailing checks off) | Filter findings by `Kind` | New overloads of `Decode` and `Validate` |
| `ReadOnlySpan<byte>` / `Memory<byte>` overloads | `byte[]` with offset and count | New overloads, once a System.Memory dependency is accepted |
| Public `WireFinding` constructor | Wire creates every finding | New constructor or factory |
| Typed Expected and Actual values | `Expected`, `Actual` display text | New properties |
| A throwing `ResolveType(name)` and a `Document` back-reference | `TryGetType`; keep the document beside the model | New method and property |
| `WireField.PaddingBefore` and `Index`, `WireArrayType.GetElementOffset(i)`, a count-prefix size | Offset differences; `FirstElementOffset + i * ElementStride`; `Layout == VariableCounted` | New members |
| Encoding from a `WireValue` (round trip) | `WireValueBuilder` | New method |
| Batch, map, streaming and lazy-tree helpers | A loop over the values | New methods |
| Multi-dimensional arrays, record `Include`, variant range notation, 1.3 `string`/`wstring` other than RPR object IDs, count-note formulas, 1.3 `any` other than in the two RPR 1.0 records | Unresolved (WIRE1004) | Behaviour once each rule is verified: types that were unresolved resolve; no API change; release-noted |
| A "non-padded encoder" heuristic finding | Read the run of TooShort/TrailingBytes findings | New `WireFindingKind` value |
| Scaling, units and resolution | `SimpleDataType.Units`, `Resolution` | New properties |

## Source layout

`Types/` (the type classes), `Layout/` (rules, registry, signatures), `Paths/` (`WireChoices`, path resolution), `Decoding/` (the walk over the octets), `Building/` (the layout a builder writes) and `Internal/` (shared helpers); the entry points `WireModel.cs`, `WireDecoder.cs` and `WireValueBuilder.cs`, and `WireValue.cs`, `WireDecodeResult.cs`, `WireFinding.cs` and `WireFindingKind.cs` beside them.
