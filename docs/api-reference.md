# Lxn.Hla.Fom — public API reference

Every public type and member of `Lxn.Hla.Fom` 0.1.0, by namespace, as designed in [api-design.md](api-design.md). Status: implemented. `src/Lxn.Hla.Fom/PublicAPI.Shipped.txt` is the source of truth for signatures; this page was checked against it. Where the design left something unstated, *Details* at the end says what the implementation chose.

## Contents

- **Lxn.Hla.Fom** — [FomLoader](#fomloader-static-class), [FomLoadResult](#fomloadresult-sealed-class), [FomFileFormat](#fomfileformat-sealed-class)
- **Lxn.Hla.Fom.Model** — [FomDocument](#fomdocument-sealed-class), [FomObjectClass](#fomobjectclass-sealed-class--fomnode), [FomAttribute](#fomattribute-sealed-class--fomnode), [EffectiveAttribute](#effectiveattribute-sealed-class), [FomInteractionClass](#fominteractionclass-sealed-class--fomnode), [FomParameter](#fomparameter-sealed-class--fomnode), [EffectiveParameter](#effectiveparameter-sealed-class), [FomDataTypeTables](#fomdatatypetables-sealed-class), [FomDataType](#fomdatatype-abstract-class--fomnode), [BasicDataType](#basicdatatype-sealed-class--fomdatatype), [SimpleDataType](#simpledatatype-sealed-class--fomdatatype), [EnumeratedDataType](#enumerateddatatype-sealed-class--fomdatatype), [EnumeratorValue](#enumeratorvalue-sealed-class--fomnode), [ArrayDataType](#arraydatatype-sealed-class--fomdatatype), [FixedRecordDataType](#fixedrecorddatatype-sealed-class--fomdatatype), [RecordField](#recordfield-sealed-class--fomnode), [VariantRecordDataType](#variantrecorddatatype-sealed-class--fomdatatype), [VariantAlternative](#variantalternative-sealed-class--fomnode), [FomDocumentBuilder](#fomdocumentbuilder-sealed-class), [ModelIdentification](#modelidentification-sealed-class), [ModelIdentificationBuilder](#modelidentificationbuilder-sealed-class), [ModelReference](#modelreference-sealed-class), [FomDiagnostic](#fomdiagnostic-sealed-class), [FomDiagnosticCategory](#fomdiagnosticcategory-enum), [FomDiagnosticCodes](#fomdiagnosticcodes-static-class), [DiagnosticSnippet](#diagnosticsnippet-sealed-class), [DiagnosticSeverity](#diagnosticseverity-enum), [FomStandard](#fomstandard-enum), [FomNode](#fomnode-abstract-class), [`FomReadOnlyList<T>`](#fomreadonlylist-sealed-class), [FomCardinality](#fomcardinality-readonly-struct), [FomCardinalityKind](#fomcardinalitykind-enum), [FomDataTypeKind](#fomdatatypekind-enum), [FomDataTypeOrigin](#fomdatatypeorigin-enum), [FomEncodingKind](#fomencodingkind-enum), [FomOrderKind](#fomorderkind-enum), [FomTransportationKind](#fomtransportationkind-enum), [Endianness](#endianness-enum), [PrimitiveKind](#primitivekind-enum), [FomTime](#fomtime-sealed-class), [FomDimension](#fomdimension-sealed-class--fomnode), [FomRoutingSpace](#fomroutingspace-sealed-class--fomnode), [FomTransportation](#fomtransportation-sealed-class--fomnode), [FomSynchronization](#fomsynchronization-sealed-class--fomnode), [FomUpdateRate](#fomupdaterate-sealed-class--fomnode), [FomSwitch](#fomswitch-sealed-class--fomnode), [FomTag](#fomtag-sealed-class--fomnode), [FomNote](#fomnote-sealed-class--fomnode), [StandardDataTypes](#standarddatatypes-static-class), [HlaWellKnownNames](#hlawellknownnames-static-class)
- Lxn.Hla.Fom.Parsing has no public types (the parsers stay internal there).

**53 public types (3 in Lxn.Hla.Fom, 50 in Lxn.Hla.Fom.Model) and 394 declared members**, counting a property with a getter and a setter once and each enum value and constant as a member. That is 463 entries in PublicAPI.Shipped.txt: 53 type entries and 410 member entries, with getters and setters listed separately. The `FomReadOnlyList<T>` table also shows 3 members it inherits from `ReadOnlyCollection<T>`, which are not counted.

## Namespace `Lxn.Hla.Fom`

The entry point, everything a load reports about itself, and the supported file formats. Most callers need only this namespace plus Lxn.Hla.Fom.Model. Content and I/O problems never throw. Every issue one load finds, in any of its three stages (parse each file, merge the files, check the finished document), becomes a FomDiagnostic in the one FomLoadResult.Diagnostics list; its Category says which stage found it. Only programmer errors throw.

| Type | Kind | Purpose |
|---|---|---|
| [FomLoader](#fomloader-static-class) | static class | The single entry point. It reads, detects, parses and merges one or more FOM files (HLA 1.3 .fed, .omt or .omd, or IEEE 1516 XML modules) into one sealed FomDocument. It also lists the supported formats and detects a file's standard. A document that does not come from a file is made with FomDocumentBuilder. |
| [FomLoadResult](#fomloadresult-sealed-class) | sealed class | What a load reports about itself: the one document and the one diagnostics list. |
| [FomFileFormat](#fomfileformat-sealed-class) | sealed class | One supported file format (read-only). |

### FomLoader static class

The single entry point. It reads, detects, parses and merges one or more FOM files (HLA 1.3 .fed, .omt or .omd, or IEEE 1516 XML modules) into one sealed FomDocument. It also gives the supported formats and a file's standard before loading it. A document that does not come from a file is made with FomDocumentBuilder.

*How to get one:* static; call FomLoader.Load(...)

| Member | What it does |
|---|---|
| `public static FomLoadResult Load(params string[] filePaths)` | Loads the given files. Never throws on content: a missing or unreadable file, malformed content, an undetectable or mixed standard, a wrong 1.3 file mix, a failed module, a merge conflict or mismatch, a missing datatype or a class cycle each becomes a diagnostic in the one list. A null or empty array, or a null entry, throws ArgumentNullException or ArgumentException. |
| `public static FomLoadResult Load(IReadOnlyList<string> filePaths)` | Same, for a list (for example a module set). The same rules and exceptions apply. |
| `public static FomLoadResult Load(Stream stream, string sourceName)` | Loads one file whose bytes come from a stream (generated text, a file held in memory), read from the current position to the end; the stream is not closed. `sourceName` stands in for the path: it is the document's SourcePath and each diagnostic's SourceFile, and its extension is consulted when the content is ambiguous. One stream is one file: an HLA 1.3 pair or a module set needs the path overloads. Whatever exception the stream raises while being read becomes an error diagnostic, FOM1006 (FileUnreadable) unless a more exact FOM100x code fits. Null arguments throw ArgumentNullException; an unreadable stream or a blank name throws ArgumentException. |
| `public static IReadOnlyList<FomFileFormat> SupportedFormats { get; }` | Every file format Load can read: one FomFileFormat per HLA standard and file kind, giving its standard and extensions (5 entries, listed under FomFileFormat). For building file-dialog filters and checking an extension before loading. |
| `public static FomStandard DetectStandard(string filePath)` | Detects the standard of a file from at most its first 8 KB: the root element decides, comments never do, and the extension is consulted only when the content is ambiguous. When comments fill the 8 KB before the root element, Load, which reads the whole file, may find another IEEE 1516 revision. Never throws on content. |

- Three Load methods: loose paths or an array (params), a list, or one stream. Options (module-merge strictness) and several streams at once are deferred; each can come back as a new overload, which is non-breaking.
- Accepted inputs, HLA 1.3: one .fed; one .omt or .omd on its own (the topmost class is the root, with no ObjectRoot and no MOM); or one .fed plus one .omt, merged with the FED as the spine and the OMT supplying datatypes, and routing spaces where the FED names none (unmatched elements are Hla13Merge diagnostics).
- Accepted inputs, IEEE 1516: one FDD, or N modules in dependency order, merged inside the loader (conflicts are ModuleMerge diagnostics). A class declared in a later module than its parent still links. To include a MIM, pass it as the first module.
- Hla13Merge diagnostics: each unmatched element is one Warning FOM4001: Subject = the element's qualified name, SourceFile = the file that declares it, RelatedElements = the file it is missing from. Real items only. The merge also adds one Info FOM4002 that summarises what the OMT supplied. Classes are paired by path; only classes left over on both sides are then paired by their own name, when it is unique among them, and each such pair is one FOM4003, a Warning because its datatypes are then a guess (Info in the management object model, which the two files commonly place differently): Subject = the FED class, SourceFile = the FED, RelatedElements = the OMT class.
- ModuleMerge diagnostics: every conflict is Warning FOM5001: Subject = the element's qualified name (a note's label); RelatedElements = the file paths of the modules involved, in load order; Message = the detail, with no wording contract. Mixed IEEE 1516 revisions are Warning FOM5002, Subject null, RelatedElements = the module labels. A caller that wants conflicts to fail filters Diagnostics for FOM5001.
- Encoding: HLA 1.3 is read as UTF-8 when valid, otherwise Latin-1, with escape handling. XML follows its BOM and declared encoding; when the XML reader refuses a file without a BOM because of its encoding (an encoding the runtime lacks, a UTF-16/UTF-32 declaration over other bytes, or bytes that are not valid UTF-8), the file is read once more ignoring the declaration, as UTF-8 when valid and Latin-1 otherwise, with FOM1012 (Warning), FOM1011 or FOM1010 (Info). On .NET (not .NET Framework) the windows-125x and other code pages exist only after the app calls `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`, which ships with .NET; without it such files are read as Latin-1 with a FOM1012 warning. Each file is read once.
- XML document type definitions: entities a file declares itself are expanded, up to 100,000 characters in all (more is FOM1013). Nothing outside the file is ever opened, so an external DTD is skipped and an external entity is empty.
- Class trees are read 64 levels deep. Classes below that are left out with a Warning: FOM2005 for IEEE 1516, FOM3007 for HLA 1.3. An XML file whose elements nest more than 512 levels deep is not read at all (FOM1013).
- IEEE 1516-2025: a reference datatype is read as a SimpleDataType over its representation, with `(referenceClass=...; referencedAttribute=...)` after its semantics. A table the library does not read is reported as FOM2006.
- Finish calls the internal Seal(), so the returned document is frozen and safe for concurrent reads.

### FomLoadResult sealed class

What a load reports about itself: the one document and the one diagnostics list.

*How to get one:* returned by FomLoader.Load (internal ctor)

| Member | What it does |
|---|---|
| `FomDocument Document { get; }` | Never null. On failure it is an empty sealed document that holds the diagnostics. |
| `IReadOnlyList<FomDiagnostic> Diagnostics { get; }` | Equals Document.Diagnostics. Every issue from every stage of the load, in this order: each file's (Reading, Content) in input order, then the merge's (Hla13Merge or ModuleMerge), then the loader's (Loader), then Completeness (most-used datatype first, then by name, ordinal), then Structure (from Seal). |
| `bool HasErrors { get; }` | Equals Document.HasErrors. Completeness diagnostics are Warnings, so they never set it. |
| `bool IsEmpty { get; }` | Equals Document.IsEmpty; the 'nothing was read' signal. |

- No Summary, no public setter, and no merge statistics or completeness flags. FomLoadResult.Document is the one document.
- Callers filter Diagnostics by Category instead of reading separate reports. A completeness test is result.Diagnostics.Any(d => d.Category == FomDiagnosticCategory.Completeness).
- A caller that wants an exception on errors checks HasErrors and throws its own, for example InvalidDataException with one line per Error diagnostic.
- Completeness: the loader runs the check internally. Each datatype used but defined nowhere is one Warning FOM8001, Category Completeness, Subject = the datatype name, RelatedElements = the qualified names of every element that uses it (complete), Message like "Datatype 'Metres' is used by 2 elements but defined nowhere.", no SourceFile or Snippet. It is a Warning because loading one module alone is legitimate; HasErrors is unaffected. The check does not run for HLA 1.3, Unknown and failed loads.
- The check covers references from attributes, parameters, array elements, record fields, variant discriminants and alternatives, and simple and enumerated representations, against the document and then the MIM catalogue (for an IEEE 1516-2025 document with the types TryResolveDataType adds), using the case rule.

### FomFileFormat sealed class

One supported file format (read-only).

*How to get one:* FomLoader.SupportedFormats (internal ctor)

| Member | What it does |
|---|---|
| `FomStandard Standard { get; }` | The standard the format belongs to. |
| `IReadOnlyList<string> Extensions { get; }` | The file extensions. |
| `bool HasExtension(string? extension)` | True if the extension, with or without the leading dot and ignoring case, belongs to this format. |

- No DisplayName and no ToString label: the library has no display text.
- No Kind: FomFileKind is deferred. HasExtension tells a .fed from an .omt, and DetectStandard checks the content.

The supported formats, in this order (one entry per standard and file kind):

| # | Standard | File | Extensions |
|---|---|---|---|
| 0 | Hla13 | HLA 1.3 FED file | .fed |
| 1 | Hla13 | HLA 1.3 OMT object model | .omt, .omd |
| 2 | Ieee1516_2000 | IEEE 1516-2000 FOM/FDD (XML) | .xml, .fdd |
| 3 | Ieee1516_2010 | IEEE 1516-2010 (Evolved) FOM module or FDD (XML) | .xml, .fdd |
| 4 | Ieee1516_2025 | IEEE 1516-2025 FOM module or FDD (XML) | .xml, .fdd |

- The three IEEE 1516 revisions share the same extensions, so an extension alone cannot tell them apart; DetectStandard reads the file's content to decide.
- Extensions are lower-case with the leading dot, as Path.GetExtension returns them.
- The order is stable.

## Namespace `Lxn.Hla.Fom.Model`

The immutable object model, its typed companions, the diagnostics, the builders for documents made outside the parsers, and the standard datatype catalogue and well-known names. Every public property is get-only (setters are internal), every collection is a `FomReadOnlyList<T>`, and nodes keep no back-pointer to their document. Concurrent reads are safe. Class and member lookups are ordinal; datatype lookups ignore case (the default rule, applied everywhere, the module merge included; not yet confirmed by joining an RTI).

| Type | Kind | Purpose |
|---|---|---|
| [FomDocument](#fomdocument-sealed-class) | sealed class | The loaded or built FOM: its tables, class trees, lookups, walks, member counts, datatype resolution and copy-with identification. It never changes after Load, Build or WithIdentification. |
| [FomObjectClass](#fomobjectclass-sealed-class--fomnode) | sealed class : FomNode | An object class node with its declared attributes, tree links and inheritance helpers. |
| [FomAttribute](#fomattribute-sealed-class--fomnode) | sealed class : FomNode | An object class attribute: the raw FOM text plus typed companions. |
| [EffectiveAttribute](#effectiveattribute-sealed-class) | sealed class | An attribute as a class sees it after inheritance, together with the class that declared it. |
| [FomInteractionClass](#fominteractionclass-sealed-class--fomnode) | sealed class : FomNode | An interaction class node with its declared parameters, tree links and inheritance helpers. |
| [FomParameter](#fomparameter-sealed-class--fomnode) | sealed class : FomNode | An interaction parameter: the raw fields plus the parsed cardinality. |
| [EffectiveParameter](#effectiveparameter-sealed-class) | sealed class | A parameter as an interaction class sees it after inheritance. |
| [FomDataTypeTables](#fomdatatypetables-sealed-class) | sealed class | The six datatype tables of a document or of a standard catalogue, with a case-insensitive lookup. |
| [FomDataType](#fomdatatype-abstract-class--fomnode) | abstract class : FomNode | The common base of the six datatype kinds, so callers can switch once on Kind or on the type. |
| [BasicDataType](#basicdatatype-sealed-class--fomdatatype) | sealed class : FomDataType | A basic data representation. The HLA 1.3 primitives also use this type. |
| [SimpleDataType](#simpledatatype-sealed-class--fomdatatype) | sealed class : FomDataType | A simple datatype that aliases a representation. |
| [EnumeratedDataType](#enumerateddatatype-sealed-class--fomdatatype) | sealed class : FomDataType | An enumeration with its enumerators. |
| [EnumeratorValue](#enumeratorvalue-sealed-class--fomnode) | sealed class : FomNode | One enumerator of an EnumeratedDataType. |
| [ArrayDataType](#arraydatatype-sealed-class--fomdatatype) | sealed class : FomDataType | An array datatype. |
| [FixedRecordDataType](#fixedrecorddatatype-sealed-class--fomdatatype) | sealed class : FomDataType | A fixed record datatype with its fields. |
| [RecordField](#recordfield-sealed-class--fomnode) | sealed class : FomNode | One field of a FixedRecordDataType. |
| [VariantRecordDataType](#variantrecorddatatype-sealed-class--fomdatatype) | sealed class : FomDataType | A variant record (tagged union) with its alternatives. |
| [VariantAlternative](#variantalternative-sealed-class--fomnode) | sealed class : FomNode | One alternative of a VariantRecordDataType. |
| [FomDocumentBuilder](#fomdocumentbuilder-sealed-class) | sealed class | Builds a FomDocument outside the parsers, for documents stored elsewhere, tests and converters. It links nodes by the instances the caller holds, and Build() runs the same Seal as the loader. |
| [ModelIdentification](#modelidentification-sealed-class) | sealed class | The model identification block: immutable, with structured references. |
| [ModelIdentificationBuilder](#modelidentificationbuilder-sealed-class) | sealed class | Mutable builder for ModelIdentification. Used with ToBuilder() plus WithIdentification, or with FomDocumentBuilder. |
| [ModelReference](#modelreference-sealed-class) | sealed class | One structured identification reference. |
| [FomDiagnostic](#fomdiagnostic-sealed-class) | sealed class | One immutable issue found by a load or a build, whatever stage found it, with its category, stable code, place and the elements involved. |
| [FomDiagnosticCategory](#fomdiagnosticcategory-enum) | enum | Which stage of the load found a FomDiagnostic. Never renumbered. |
| [FomDiagnosticCodes](#fomdiagnosticcodes-static-class) | static class | The code of every library diagnostic, as constants. |
| [DiagnosticSnippet](#diagnosticsnippet-sealed-class) | sealed class | The source lines around one diagnostic, with the offending span marked. |
| [DiagnosticSeverity](#diagnosticseverity-enum) | enum | The severity of a FomDiagnostic. Never renumbered. |
| [FomStandard](#fomstandard-enum) | enum | Which HLA standard a document follows. Never renumbered, because callers may store it. |
| [FomNode](#fomnode-abstract-class) | abstract class | The base of every named model element. |
| [`FomReadOnlyList<T>`](#fomreadonlylist-sealed-class) | sealed class : `ReadOnlyCollection<T>` | The read-only list type used for every model collection. |
| [FomCardinality](#fomcardinality-readonly-struct) | readonly struct (`IEquatable<FomCardinality>`) | The parsed cardinality; its Text keeps the raw text. |
| [FomCardinalityKind](#fomcardinalitykind-enum) | enum | The shape of a FomCardinality. |
| [FomDataTypeKind](#fomdatatypekind-enum) | enum | Which of the six datatype kinds a FomDataType is. |
| [FomDataTypeOrigin](#fomdatatypeorigin-enum) | enum | Where a resolved datatype came from. |
| [FomEncodingKind](#fomencodingkind-enum) | enum | The typed reading of an array Encoding. |
| [FomOrderKind](#fomorderkind-enum) | enum | The typed reading of Order. |
| [FomTransportationKind](#fomtransportationkind-enum) | enum | The typed reading of Transportation. HLAreliable and reliable fold together, as do HLAbestEffort and best_effort. |
| [Endianness](#endianness-enum) | enum | The byte order of a basic type. |
| [PrimitiveKind](#primitivekind-enum) | enum | What the bits of a catalogue basic type mean. |
| [FomTime](#fomtime-sealed-class) | sealed class | The time representation block (timestamp and lookahead). |
| [FomDimension](#fomdimension-sealed-class--fomnode) | sealed class : FomNode | A dimension table row. |
| [FomRoutingSpace](#fomroutingspace-sealed-class--fomnode) | sealed class : FomNode | An HLA 1.3 routing space row. |
| [FomTransportation](#fomtransportation-sealed-class--fomnode) | sealed class : FomNode | A transportation table row. |
| [FomSynchronization](#fomsynchronization-sealed-class--fomnode) | sealed class : FomNode | A synchronization point row. |
| [FomUpdateRate](#fomupdaterate-sealed-class--fomnode) | sealed class : FomNode | An update rate row. |
| [FomSwitch](#fomswitch-sealed-class--fomnode) | sealed class : FomNode | A switch row. |
| [FomTag](#fomtag-sealed-class--fomnode) | sealed class : FomNode | A tag row. |
| [FomNote](#fomnote-sealed-class--fomnode) | sealed class : FomNode | A note row. |
| [StandardDataTypes](#standarddatatypes-static-class) | static class | The standard MIM datatypes and the HLA 1.3 primitives as sealed FomDataTypeTables. Used by TryResolveDataType, the completeness check, wire-layout code and code generators. |
| [HlaWellKnownNames](#hlawellknownnames-static-class) | static class | Names fixed by the HLA standards, plus a helper for the root spellings. |

### FomDocument sealed class

The loaded or built FOM: its tables, class trees, lookups, walks, member counts, datatype resolution and copy-with identification. It never changes after Load, Build or WithIdentification.

*How to get one:* FomLoadResult.Document, FomDocumentBuilder.Build() or FomDocument.WithIdentification(); no public ctor

| Member | What it does |
|---|---|
| `FomStandard Standard { get; }` | The detected HLA standard. |
| `string? SourcePath { get; }` | The source path. For a merge, the FED or the last module. A one-file load keeps it even when it fails; several files that fail to combine leave it null. |
| `string? SourceNamespace { get; }` | The XML namespace of the source, if any. |
| `ModelIdentification Identification { get; }` | The model identification block. |
| `FomTime Time { get; }` | Never null; an empty FomTime (IsEmpty true) when absent. |
| `FomReadOnlyList<FomObjectClass> ObjectClasses { get; }` | The root object classes. |
| `FomReadOnlyList<FomInteractionClass> InteractionClasses { get; }` | The root interaction classes. |
| `FomDataTypeTables DataTypes { get; }` | The six datatype tables declared in this document. |
| `FomReadOnlyList<FomDimension> Dimensions { get; }` | The dimensions table. |
| `FomReadOnlyList<FomRoutingSpace> RoutingSpaces { get; }` | The routing spaces (HLA 1.3). |
| `FomReadOnlyList<FomTransportation> Transportations { get; }` | The transportation table. |
| `FomReadOnlyList<FomSynchronization> Synchronizations { get; }` | The synchronization table. |
| `FomReadOnlyList<FomUpdateRate> UpdateRates { get; }` | The update rate table. |
| `FomReadOnlyList<FomSwitch> Switches { get; }` | The switches table. |
| `FomReadOnlyList<FomTag> Tags { get; }` | The tags table. |
| `FomReadOnlyList<FomNote> Notes { get; }` | The notes table. |
| `FomReadOnlyList<FomDiagnostic> Diagnostics { get; }` | Every issue from every stage of the load or build, in a deterministic order (see FomLoadResult.Diagnostics). |
| `bool HasErrors { get; }` | True if any diagnostic is an Error; computed at Seal. |
| `bool IsEmpty { get; }` | True when there are no classes, interactions, datatypes or dimensions; O(1). |
| `int AttributeCount { get; }` | All declared attributes; computed at Seal. |
| `int ParameterCount { get; }` | All declared parameters; computed at Seal. |
| `IReadOnlyList<FomObjectClass> AllObjectClasses()` | Every object class in pre-order (parents first); cached. |
| `IReadOnlyList<FomInteractionClass> AllInteractionClasses()` | Every interaction class in pre-order; cached. |
| `bool TryGetObjectClass(string qualifiedName, [NotNullWhen(true)] out FomObjectClass? objectClass)` | O(1) and ordinal. Accepts "HLAobjectRoot.A.B", "ObjectRoot.A.B" or "A.B"; the root itself answers to either spelling; works for .omt-only documents. A null name throws ArgumentNullException; an unknown name returns false. For duplicates, the first in pre-order wins. |
| `bool TryGetInteractionClass(string qualifiedName, [NotNullWhen(true)] out FomInteractionClass? interactionClass)` | The same rules, with the interaction root spellings. |
| `bool TryResolveDataType(string name, [NotNullWhen(true)] out FomDataType? dataType)` | Searches DataTypes.TryGetDataType, then StandardDataTypes.Mim.TryGetDataType, then (only for Ieee1516_2025 documents) the types FOMs use that the IEEE 1516-2025 MIM adds: the 7 HLAunsignedInteger types, 10 handle types, HLAfederateReference and HLAobjectInstanceReference (Origin = StandardMim; not listed in the Mim catalogue), then (only for Hla13 or Unknown documents) StandardDataTypes.Hla13Primitives after collapsing runs of whitespace. Ignores case. The result's Origin says which source matched. |
| `FomDocument WithIdentification(ModelIdentification identification)` | Returns a new sealed document with the given identification that shares every other subtree. |

- The thread-safety and determinism contract is documented here and in the README.
- After Seal, each class appears once and has at most one Parent, and there are no cycles. A cycle is broken at its closing edge and reported as Error FOM7002, Category Structure.
- Other counts are one line over cached members: AllObjectClasses().Count, AllInteractionClasses().Count, DataTypes.AllDataTypes().Count and Dimensions.Count.
- The completeness check is internal: the loader runs it and adds FOM8001 diagnostics. Diagnostics kept from an earlier load go into a built document through FomDocumentBuilder.AddDiagnostic.

### FomObjectClass sealed class : FomNode

An object class node with its declared attributes, tree links and inheritance helpers.

*How to get one:* from FomDocument (ObjectClasses, AllObjectClasses, TryGetObjectClass); public ctor for building

| Member | What it does |
|---|---|
| `public FomObjectClass(string name, string? sharing = null, string? semantics = null, string? notes = null, IEnumerable<FomAttribute>? attributes = null)` | Creates an unlinked class for FomDocumentBuilder. The attributes are copied at construction; an attribute already given to another owner throws ArgumentException. |
| `string? Sharing { get; }` | The raw sharing text. |
| `FomReadOnlyList<FomAttribute> Attributes { get; }` | Declared attributes only, as passed to the ctor. |
| `FomReadOnlyList<FomObjectClass> Children { get; }` | Direct subclasses, in declaration order. |
| `FomObjectClass? Parent { get; }` | The superclass, or null for a root. |
| `int Depth { get; }` | A root is 0; computed at Seal. |
| `bool IsManagementObjectModel { get; }` | True when this class or an ancestor is Manager or HLAmanager directly under a root. |
| `IReadOnlyList<EffectiveAttribute> EffectiveAttributes()` | Inherited attributes, then declared ones, per the inheritance rule. Cached, so Count is O(1). |
| `bool TryGetAttribute(string name, [NotNullWhen(true)] out EffectiveAttribute? attribute)` | Finds a declared or inherited attribute by name, ordinal; O(1) after the first use. |
| `string GetRtiName(FomStandard standard)` | Returns "ObjectRoot.A.B" for Hla13 and "HLAobjectRoot.A.B" for every 1516 revision. Works for .omt-only names; for the root itself it returns the bare root name. Unknown throws ArgumentException. |

- Inherits Name, QualifiedName, Semantics and Notes from FomNode.
- Inheritance rule: members are matched by name (ordinal) across the ancestors, root first. Inherited members come first. A name redeclared by a subclass counts once, against the ancestor that introduced it, and keeps that position.
- For the ancestors, walk Parent (Seal guarantees no cycles). For the name without its root, use HlaWellKnownNames.WithoutRoot(cls.QualifiedName).
- QualifiedName is always computed at Build or Seal: Parent.QualifiedName + "." + Name, or Name for a root.

### FomAttribute sealed class : FomNode

An object class attribute: the raw FOM text plus typed companions.

*How to get one:* FomObjectClass.Attributes or EffectiveAttribute.Attribute; public ctor for building

| Member | What it does |
|---|---|
| `public FomAttribute(string name, string? dataType = null, string? updateType = null, string? updateCondition = null, string? ownership = null, string? sharing = null, string? transportation = null, string? order = null, string? routingSpace = null, string? cardinality = null, string? units = null, string? resolution = null, string? accuracy = null, string? accuracyCondition = null, string? semantics = null, string? notes = null, IEnumerable<string>? dimensions = null)` | Creates an attribute, to pass to a FomObjectClass ctor. The cardinality text is parsed; the dimension names are copied. |
| `string? DataType { get; }` | The raw datatype name. |
| `string? UpdateType { get; }` | The raw update type. |
| `string? UpdateCondition { get; }` | The raw update condition. |
| `string? Ownership { get; }` | The raw ownership. |
| `string? Sharing { get; }` | The raw sharing. |
| `string? Transportation { get; }` | The raw transportation. |
| `string? Order { get; }` | The raw order. |
| `string? RoutingSpace { get; }` | The raw routing space (1.3). |
| `FomCardinality Cardinality { get; }` | The parsed cardinality; Cardinality.Text keeps the raw text. |
| `string? Units { get; }` | The raw units. |
| `string? Resolution { get; }` | The raw resolution. |
| `string? Accuracy { get; }` | The raw accuracy. |
| `string? AccuracyCondition { get; }` | The raw accuracy condition. |
| `FomReadOnlyList<string> Dimensions { get; }` | Dimension names, as passed to the ctor. |
| `FomTransportationKind TransportationKind { get; }` | The typed Transportation (HLAreliable and reliable fold together). |
| `FomOrderKind OrderKind { get; }` | The typed Order. |

- Typed companions never throw and never replace the raw text.
- UpdateType, Ownership and Sharing stay raw strings; their typed companions are deferred.

### EffectiveAttribute sealed class

An attribute as a class sees it after inheritance, together with the class that declared it.

*How to get one:* FomObjectClass.EffectiveAttributes() or TryGetAttribute

| Member | What it does |
|---|---|
| `FomObjectClass DeclaredBy { get; }` | The class that introduced the attribute. |
| `FomAttribute Attribute { get; }` | The attribute. |

- No IsInherited and no Deconstruct: callers test !ReferenceEquals(m.DeclaredBy, cls) and read DeclaredBy and Attribute.

### FomInteractionClass sealed class : FomNode

An interaction class node with its declared parameters, tree links and inheritance helpers.

*How to get one:* from FomDocument (InteractionClasses, AllInteractionClasses, TryGetInteractionClass); public ctor for building

| Member | What it does |
|---|---|
| `public FomInteractionClass(string name, string? sharing = null, string? transportation = null, string? order = null, string? routingSpace = null, string? semantics = null, string? notes = null, IEnumerable<FomParameter>? parameters = null, IEnumerable<string>? dimensions = null)` | Creates an unlinked interaction class for FomDocumentBuilder. Parameters and dimension names are copied at construction; a parameter already given to another owner throws ArgumentException. |
| `string? Sharing { get; }` | The raw sharing. |
| `string? Transportation { get; }` | The raw transportation. |
| `FomTransportationKind TransportationKind { get; }` | The typed Transportation. |
| `string? Order { get; }` | The raw order. |
| `FomOrderKind OrderKind { get; }` | The typed Order. |
| `string? RoutingSpace { get; }` | The raw routing space. |
| `FomReadOnlyList<string> Dimensions { get; }` | Dimension names, as passed to the ctor. |
| `FomReadOnlyList<FomParameter> Parameters { get; }` | Declared parameters only, as passed to the ctor. |
| `FomReadOnlyList<FomInteractionClass> Children { get; }` | Direct subclasses. |
| `FomInteractionClass? Parent { get; }` | The superclass, or null. The 1.3 SuperInteraction is already Parent. |
| `int Depth { get; }` | A root is 0; computed at Seal. |
| `bool IsManagementObjectModel { get; }` | True when this class or an ancestor is Manager or HLAmanager directly under a root. |
| `IReadOnlyList<EffectiveParameter> EffectiveParameters()` | Inherited parameters, then declared ones; cached. |
| `bool TryGetParameter(string name, [NotNullWhen(true)] out EffectiveParameter? parameter)` | Finds a declared or inherited parameter by name, ordinal. |
| `string GetRtiName(FomStandard standard)` | Returns "InteractionRoot.A.B" for Hla13 and "HLAinteractionRoot.A.B" for 1516. Unknown throws ArgumentException. |

- TryGetParameter throws ArgumentNullException for a null name, as TryGetAttribute does.
- No SharingKind, QualifiedNameWithoutRoot or Ancestors(), as for FomObjectClass.

### FomParameter sealed class : FomNode

An interaction parameter: the raw fields plus the parsed cardinality.

*How to get one:* FomInteractionClass.Parameters or EffectiveParameter.Parameter; public ctor

| Member | What it does |
|---|---|
| `public FomParameter(string name, string? dataType = null, string? cardinality = null, string? units = null, string? resolution = null, string? accuracy = null, string? accuracyCondition = null, string? semantics = null, string? notes = null)` | Creates a parameter, to pass to a FomInteractionClass ctor; everything after name is optional. The cardinality text is parsed. |
| `string? DataType { get; }` | The raw datatype name. |
| `FomCardinality Cardinality { get; }` | The parsed cardinality; Cardinality.Text keeps the raw text. |
| `string? Units { get; }` | The raw units. |
| `string? Resolution { get; }` | The raw resolution. |
| `string? Accuracy { get; }` | The raw accuracy. |
| `string? AccuracyCondition { get; }` | The raw accuracy condition. |

- Every ctor argument after name is an optional string? that defaults to null.

### EffectiveParameter sealed class

A parameter as an interaction class sees it after inheritance.

*How to get one:* FomInteractionClass.EffectiveParameters() or TryGetParameter

| Member | What it does |
|---|---|
| `FomInteractionClass DeclaredBy { get; }` | The interaction class that introduced the parameter. |
| `FomParameter Parameter { get; }` | The parameter. |

- No IsInherited and no Deconstruct: callers test !ReferenceEquals(m.DeclaredBy, cls) and read DeclaredBy and Parameter.

### FomDataTypeTables sealed class

The six datatype tables of a document or of a standard catalogue, with a case-insensitive lookup.

*How to get one:* FomDocument.DataTypes, StandardDataTypes.Mim or StandardDataTypes.Hla13Primitives

| Member | What it does |
|---|---|
| `FomReadOnlyList<BasicDataType> BasicDataRepresentations { get; }` | Basic data representations. |
| `FomReadOnlyList<SimpleDataType> SimpleDataTypes { get; }` | Simple datatypes. |
| `FomReadOnlyList<EnumeratedDataType> EnumeratedDataTypes { get; }` | Enumerated datatypes. |
| `FomReadOnlyList<ArrayDataType> ArrayDataTypes { get; }` | Array datatypes. |
| `FomReadOnlyList<FixedRecordDataType> FixedRecordDataTypes { get; }` | Fixed record datatypes. |
| `FomReadOnlyList<VariantRecordDataType> VariantRecordDataTypes { get; }` | Variant record datatypes. |
| `bool IsEmpty { get; }` | True when all six tables are empty. |
| `IReadOnlyList<FomDataType> AllDataTypes()` | In table order, then declaration order; cached. |
| `bool TryGetDataType(string name, [NotNullWhen(true)] out FomDataType? dataType)` | Ignores case; O(1). The first match by table order, then declaration order, wins. |

### FomDataType abstract class : FomNode

The common base of the six datatype kinds, so callers can switch once on Kind or on the type.

*How to get one:* from FomDataTypeTables, TryResolveDataType or AllDataTypes()

| Member | What it does |
|---|---|
| `abstract FomDataTypeKind Kind { get; }` | Which of the six kinds this is. |
| `FomDataTypeOrigin Origin { get; }` | Document for anything parsed or built; StandardMim or Hla13Primitive for catalogue entries. |

### BasicDataType sealed class : FomDataType

A basic data representation. The HLA 1.3 primitives also use this type.

*How to get one:* DataTypes.BasicDataRepresentations, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public BasicDataType(string name, string? size, string? interpretation, string? endian, string? encoding, string? semantics = null, string? notes = null)` | Creates a basic type. The raw fields may be null; semantics and notes are optional. |
| `string? Size { get; }` | The raw size. |
| `string? Interpretation { get; }` | The raw interpretation. |
| `string? Endian { get; }` | The raw endian. |
| `string? Encoding { get; }` | The raw encoding. |
| `int? SizeInBits { get; }` | The parsed Size. Null when Size is blank or not a whole number, and for the 1.3 long double, string and wstring primitives. |
| `Endianness Endianness { get; }` | The parsed Endian. |
| `PrimitiveKind? PrimitiveKind { get; }` | Set for catalogue entries only; the model does no name-based guessing. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.Basic. |

### SimpleDataType sealed class : FomDataType

A simple datatype that aliases a representation.

*How to get one:* DataTypes.SimpleDataTypes, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public SimpleDataType(string name, string? representation, string? units, string? resolution, string? accuracy, string? semantics = null, string? notes = null)` | Creates a simple datatype. |
| `string? Representation { get; }` | The raw representation type name. |
| `string? Units { get; }` | The raw units. |
| `string? Resolution { get; }` | The raw resolution. |
| `string? Accuracy { get; }` | The raw accuracy. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.Simple. |

- No typed companions.

### EnumeratedDataType sealed class : FomDataType

An enumeration with its enumerators.

*How to get one:* DataTypes.EnumeratedDataTypes, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public EnumeratedDataType(string name, string? representation, string? semantics = null, string? notes = null, IEnumerable<EnumeratorValue>? enumerators = null)` | Creates an enumeration. The enumerators are copied at construction; one already given to another owner throws ArgumentException. |
| `string? Representation { get; }` | The raw representation type name. |
| `FomReadOnlyList<EnumeratorValue> Enumerators { get; }` | The enumerators, in declaration order. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.Enumerated. |

### EnumeratorValue sealed class : FomNode

One enumerator of an EnumeratedDataType.

*How to get one:* EnumeratedDataType.Enumerators; public ctor

| Member | What it does |
|---|---|
| `public EnumeratorValue(string name, string? values, string? semantics = null, string? notes = null, bool hasComputedValues = false)` | Creates an enumerator. |
| `string? Values { get; }` | The raw values text, for example "1, 2". An HLA 1.3 OMT enumerator with no `Representation` in an `(AutoSequence Yes)` enumeration gets its sequence value: `StartValue` (0 when absent) plus its position. When any enumerator of that type states its own `Representation`, the others stay null: how the two interact is not documented, and the values could collide. |
| `bool HasComputedValues { get; }` | True when Values was computed by the library (an `(AutoSequence Yes)` position) rather than stated in the file; false for every stated value. |
| `IReadOnlyList<long> NumericValues { get; }` | The parsed values; empty if any token fails to parse. |

### ArrayDataType sealed class : FomDataType

An array datatype.

*How to get one:* DataTypes.ArrayDataTypes, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public ArrayDataType(string name, string? dataType, string? cardinality, string? encoding, string? semantics = null, string? notes = null)` | Creates an array; dataType is the element type. The cardinality text is parsed. |
| `string? DataType { get; }` | The raw element type name. |
| `FomCardinality Cardinality { get; }` | The parsed cardinality; Cardinality.Text keeps the raw text. |
| `string? Encoding { get; }` | The raw encoding (kept for Custom). |
| `FomEncodingKind EncodingKind { get; }` | The typed encoding. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.Array. |

### FixedRecordDataType sealed class : FomDataType

A fixed record datatype with its fields.

*How to get one:* DataTypes.FixedRecordDataTypes, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public FixedRecordDataType(string name, string? encoding, string? include, string? semantics = null, string? notes = null, IEnumerable<RecordField>? fields = null)` | Creates a record. The fields are copied at construction; one already given to another owner throws ArgumentException. |
| `string? Encoding { get; }` | The raw encoding. |
| `string? Include { get; }` | The raw include. |
| `FomReadOnlyList<RecordField> Fields { get; }` | The fields, in declaration order. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.FixedRecord. |

- No EncodingKind: the typed record encoding is deferred; Encoding stays raw.

### RecordField sealed class : FomNode

One field of a FixedRecordDataType.

*How to get one:* FixedRecordDataType.Fields; public ctor

| Member | What it does |
|---|---|
| `public RecordField(string name, string? dataType, string? cardinality, string? units, string? resolution, string? accuracy, string? accuracyCondition, string? semantics = null, string? notes = null)` | Creates a field. The cardinality text is parsed. |
| `string? DataType { get; }` | The raw field type name. |
| `FomCardinality Cardinality { get; }` | The parsed cardinality; Cardinality.Text keeps the raw text. |
| `string? Units { get; }` | The raw units. |
| `string? Resolution { get; }` | The raw resolution. |
| `string? Accuracy { get; }` | The raw accuracy. |
| `string? AccuracyCondition { get; }` | The raw accuracy condition. |

### VariantRecordDataType sealed class : FomDataType

A variant record (tagged union) with its alternatives.

*How to get one:* DataTypes.VariantRecordDataTypes, resolution or the catalogue; public ctor

| Member | What it does |
|---|---|
| `public VariantRecordDataType(string name, string? discriminant, string? dataType, string? encoding, string? semantics = null, string? notes = null, IEnumerable<VariantAlternative>? alternatives = null)` | Creates a variant record; dataType is the discriminant type. The alternatives are copied at construction; one already given to another owner throws ArgumentException. |
| `string? Discriminant { get; }` | The raw discriminant name. |
| `string? DataType { get; }` | The raw discriminant type name. |
| `string? Encoding { get; }` | The raw encoding. |
| `FomReadOnlyList<VariantAlternative> Alternatives { get; }` | The alternatives, in declaration order. |
| `override FomDataTypeKind Kind { get; }` | Always FomDataTypeKind.VariantRecord. |

- No EncodingKind: the typed record encoding is deferred; Encoding stays raw.

### VariantAlternative sealed class : FomNode

One alternative of a VariantRecordDataType.

*How to get one:* VariantRecordDataType.Alternatives; public ctor

| Member | What it does |
|---|---|
| `public VariantAlternative(string name, string? enumerator, string? dataType, string? semantics = null, string? notes = null)` | Creates an alternative. |
| `string? Enumerator { get; }` | The raw enumerator list text. |
| `string? DataType { get; }` | The raw alternative type name. |
| `IReadOnlyList<string> EnumeratorNames { get; }` | Enumerator, split on ',' and trimmed. |
| `bool IsOther { get; }` | True when HLAother is listed. |

### FomDocumentBuilder sealed class

Builds a FomDocument outside the parsers, for documents stored elsewhere, tests and converters. It links nodes by the instances the caller holds, and Build() runs the same Seal as the loader.

*How to get one:* public ctor

| Member | What it does |
|---|---|
| `public FomDocumentBuilder(FomStandard standard)` | Sets the standard of the document to build; it comes only from here. An undefined standard value throws ArgumentOutOfRangeException. |
| `public string? SourcePath { get; set; }` | The source path. |
| `public string? SourceNamespace { get; set; }` | The source namespace. |
| `public ModelIdentification Identification { get; set; }` | Defaults to new ModelIdentificationBuilder().Build(); null throws ArgumentNullException. |
| `public FomTime Time { get; set; }` | Defaults to new FomTime(), so a document's Time is never null; null throws ArgumentNullException. |
| `public void AddObjectClass(FomObjectClass objectClass, FomObjectClass? parent = null)` | Adds a class, under parent when given, otherwise as a root. The parent may be added before or after the child. |
| `public void AddInteractionClass(FomInteractionClass interactionClass, FomInteractionClass? parent = null)` | Adds an interaction class, under parent when given, otherwise as a root. The parent may be added before or after the child. |
| `public void AddDataType(FomDataType dataType)` | Adds a datatype to the table for its Kind. |
| `public void AddDimension(FomDimension dimension)` | Adds a dimension row. |
| `public void AddRoutingSpace(FomRoutingSpace routingSpace)` | Adds a routing space. |
| `public void AddTransportation(FomTransportation transportation)` | Adds a transportation row. |
| `public void AddSynchronization(FomSynchronization synchronization)` | Adds a synchronization row. |
| `public void AddUpdateRate(FomUpdateRate updateRate)` | Adds an update rate row. |
| `public void AddSwitch(FomSwitch value)` | Adds a switch row. |
| `public void AddTag(FomTag tag)` | Adds a tag row. |
| `public void AddNote(FomNote note)` | Adds a note row. |
| `public void AddDiagnostic(FomDiagnostic diagnostic)` | Adds a diagnostic of any Category, such as one kept from an earlier load, kept in call order before Build's own Structure diagnostics. |
| `public FomDocument Build()` | Seals and returns the document, computing every QualifiedName. Never throws for content: a parent loop becomes Error FOM7002 (Category Structure). A named parent that was never added throws InvalidOperationException (a programmer error), as does a second call. |

- Throws ArgumentNullException on null arguments. Throws ArgumentException for a node already added (to this builder, another builder or a document). Throws InvalidOperationException for any call after Build().
- Child items (attributes, parameters, dimension names, enumerators, fields, alternatives) go into the owner's constructor, not through the builder. Callers read the child rows first, then construct the owners.
- Ordering: siblings and roots keep the order of their Add calls; members keep the order they were passed to their owner's ctor.
- QualifiedName is always computed, never passed in: a class gets Parent.QualifiedName + "." + Name, or Name for a root; attributes and parameters get owner + "." + Name; enumerators, fields and alternatives get type name + "." + Name; everything else gets Name.
- Build() does not run the completeness check. Diagnostics kept from an earlier load go into a built document through AddDiagnostic.
- The builder is not thread-safe; the document it builds is.

### ModelIdentification sealed class

The model identification block: immutable, with structured references.

*How to get one:* FomDocument.Identification or ModelIdentificationBuilder.Build() (an empty one is new ModelIdentificationBuilder().Build())

| Member | What it does |
|---|---|
| `string? Name { get; }` | The model name. |
| `string? Type { get; }` | The model type. |
| `string? Version { get; }` | The version. |
| `string? ModificationDate { get; }` | The modification date, raw. |
| `string? SecurityClassification { get; }` | The security classification. |
| `string? ReleaseRestriction { get; }` | The release restriction. |
| `string? Purpose { get; }` | The purpose. |
| `string? ApplicationDomain { get; }` | The application domain. |
| `string? Description { get; }` | The description. |
| `string? UseLimitation { get; }` | The use limitation. |
| `string? Other { get; }` | Other. |
| `string? Glyph { get; }` | The glyph. |
| `IReadOnlyList<string> Keywords { get; }` | The keywords. |
| `IReadOnlyList<string> PointsOfContact { get; }` | The points of contact. |
| `IReadOnlyList<string> UseHistory { get; }` | The use history. |
| `IReadOnlyList<ModelReference> References { get; }` | The structured references. |
| `ModelIdentificationBuilder ToBuilder()` | Returns a builder pre-filled with a copy, for copy-with edits. |

- No flat text of the references: string.Join("; ", id.References) gives one.
- No static Empty: use new ModelIdentificationBuilder().Build().

### ModelIdentificationBuilder sealed class

Mutable builder for ModelIdentification. Used with ToBuilder() plus WithIdentification, or with FomDocumentBuilder.

*How to get one:* public ctor or ModelIdentification.ToBuilder()

| Member | What it does |
|---|---|
| `public ModelIdentificationBuilder()` | Creates an empty builder. |
| `public string? Name { get; set; }` | Name. |
| `public string? Type { get; set; }` | Type. |
| `public string? Version { get; set; }` | Version. |
| `public string? ModificationDate { get; set; }` | Modification date. |
| `public string? SecurityClassification { get; set; }` | Security classification. |
| `public string? ReleaseRestriction { get; set; }` | Release restriction. |
| `public string? Purpose { get; set; }` | Purpose. |
| `public string? ApplicationDomain { get; set; }` | Application domain. |
| `public string? Description { get; set; }` | Description. |
| `public string? UseLimitation { get; set; }` | Use limitation. |
| `public string? Other { get; set; }` | Other. |
| `public string? Glyph { get; set; }` | Glyph. |
| `public IList<string> Keywords { get; }` | The keywords, mutable. |
| `public IList<string> PointsOfContact { get; }` | The points of contact, mutable. |
| `public IList<string> UseHistory { get; }` | The use history, mutable. |
| `public IList<ModelReference> References { get; }` | The references, mutable. |
| `public ModelIdentification Build()` | Creates the immutable identification. |

- Not thread-safe.

### ModelReference sealed class

One structured identification reference.

*How to get one:* ModelIdentification.References; public ctor

| Member | What it does |
|---|---|
| `public ModelReference(string? type, string identification)` | Creates a reference. A reference known only as one text is new ModelReference(null, text), whose ToString() is that text. |
| `string? Type { get; }` | The reference type, for example "Dependency". |
| `string Identification { get; }` | The reference identification text. |
| `override string ToString()` | Type and Identification joined with ": ", skipping a null or blank part, so new ModelReference(null, text).ToString() == text. |

### FomDiagnostic sealed class

One immutable issue found by a load or a build, whatever stage found it: a file problem, a merge conflict or mismatch, a missing datatype or a class cycle. Every issue one Load call finds is in the same list; Category says which stage found it.

*How to get one:* FomDocument.Diagnostics or FomLoadResult.Diagnostics; public ctor for rebuilding them

| Member | What it does |
|---|---|
| `public FomDiagnostic(DiagnosticSeverity severity, FomDiagnosticCategory category, string message, string? code = null, int? line = null, int? column = null, string? path = null, string? sourceFile = null, DiagnosticSnippet? snippet = null, string? subject = null, IReadOnlyList<string>? relatedElements = null)` | Creates a diagnostic. relatedElements is copied; null means none, and a null item throws ArgumentException. A null message throws ArgumentNullException; an undefined severity or category, or a line or column below 1, throws ArgumentOutOfRangeException. |
| `DiagnosticSeverity Severity { get; }` | The severity. |
| `FomDiagnosticCategory Category { get; }` | Which stage found the issue. |
| `string Message { get; }` | The message, without a file name (see SourceFile). |
| `string? Code { get; }` | "FOMnnnn". Set on every library diagnostic; null only on diagnostics made outside the library. Codes are stable (see FomDiagnosticCategory). |
| `int? Line { get; }` | The line in the source, if known: the line of the offending clause or element itself, not of the class that contains it. |
| `int? Column { get; }` | The 1-based column where the problem starts on that line, if known. |
| `string? Path { get; }` | The location inside the document only. |
| `string? SourceFile { get; }` | The file path; null when the issue has no single file (module conflicts, mixed revisions, missing datatypes, loader-wide issues). |
| `DiagnosticSnippet? Snippet { get; }` | A copy of the source lines around the problem, with the offending span marked. Filled by the parsers for warnings and errors that have a place in a file; null for Info and for Hla13Merge, ModuleMerge, Completeness and Loader diagnostics. |
| `string? Subject { get; }` | The element or datatype name the issue is about: the datatype for Completeness, the element's qualified name for a module conflict or an unmatched FED/OMT element. Null when the issue is about no one element. |
| `IReadOnlyList<string> RelatedElements { get; }` | Other elements involved; empty when none, never null. The users' qualified names for Completeness (complete; Count is the use count), the module labels for ModuleMerge, the file the element is missing from for Hla13Merge. |
| `override string ToString()` | For example "rpr.xml(12): Error FOM1013: ...". For debugging only, with no wording contract. |

- Immutable: no parameterless ctor and no setters.
- Category is required and second; pass the rest by name.

### FomDiagnosticCategory enum

Which stage of the load found a FomDiagnostic. Each library code range belongs to one category. Values are never renumbered, because callers may store them.

*How to get one:* FomDiagnostic.Category

| Member | What it does |
|---|---|
| `Reading = 0` | Files, encoding, format detection (FOM1xxx). |
| `Content = 1` | A problem inside one file's content (FOM2xxx IEEE 1516 XML, FOM3xxx HLA 1.3). |
| `Hla13Merge = 2` | The FED+OMT pair merge (FOM4xxx). |
| `ModuleMerge = 3` | The IEEE 1516 module merge, including mixed revisions (FOM5xxx). |
| `Loader = 4` | Loader composition: a wrong file mix, mixed standards (FOM6xxx). |
| `Structure = 5` | A class link dropped at Seal or in the builder, such as a cycle (FOM7xxx). |
| `Completeness = 6` | A datatype used but defined nowhere (FOM8xxx). |

- Callers filter the one list by Category.
- Diagnostics describe problems in a FOM. FomDiagnostic's public constructor exists to rebuild diagnostics the library produced (for example after storing them; see FomDocumentBuilder.AddDiagnostic).
- Codes are strings in FomDiagnostic.Code, named by the [FomDiagnosticCodes](#fomdiagnosticcodes-static-class) constants. Codes are never reused or renumbered after 0.1.0. Named codes: FOM1001 file (or a folder on its path) not found, FOM1002 no permission to read it, FOM1003 file open in another program (retrying may work), FOM1004 file too large, FOM1005 no path given, FOM1006 any other read failure, FOM1007 standard not detected, FOM1010 encoding fallback, FOM1013 malformed XML, FOM1014 XML with no root element, FOM3001 malformed HLA 1.3 S-expression, FOM4001 FED/OMT element with no match (Warning), FOM5001 module merge conflict (Warning), FOM5002 mixed IEEE 1516 revisions (Warning), FOM6001 mixed standards, FOM6002 wrong HLA 1.3 file mix, FOM7002 class cycle (Error), FOM8001 datatype used but defined nowhere (Warning).

### FomDiagnosticCodes static class

The code of every diagnostic the library raises, as constants, so callers compare FomDiagnostic.Code against a name instead of a literal. Each code's range gives its FomDiagnosticCategory. A code is never renumbered or reused once released.

*How to get one:* static

| Member | What it does |
|---|---|
| `const string FileNotFound = "FOM1001"` | The file, or a folder on its path, does not exist (Error). |
| `const string FileAccessDenied = "FOM1002"` | The file exists but this process has no permission to read it (Error). |
| `const string FileInUse = "FOM1003"` | Another program holds the file open without sharing it, so it could not be read; trying again may work (Error). |
| `const string FileTooLarge = "FOM1004"` | The file is too large to load into memory (Error). |
| `const string NoFilePath = "FOM1005"` | No file path was given, or it was blank (Error). |
| `const string FileUnreadable = "FOM1006"` | The file or stream could not be read for another reason, such as an invalid path or a device error (Error). |
| `const string StandardNotDetected = "FOM1007"` | The loader could not tell which HLA standard a file follows (Error). |
| `const string StandardAssumed = "FOM1008"` | The standard could not be detected from the content, so the parser assumed one (Warning). |
| `const string NamespaceNotRecognised = "FOM1009"` | An XML root named no known IEEE 1516 revision by its namespace or DTDversion, so one was assumed (Info). |
| `const string EncodingFallback = "FOM1010"` | A file was neither UTF-8 nor marked, and was read as Latin-1 (Info): an HLA 1.3 file, or an XML file that declares no encoding. |
| `const string EncodingDeclarationIgnored = "FOM1011"` | An XML declaration named an encoding the bytes are not in, and was ignored (Info). |
| `const string EncodingNotSupported = "FOM1012"` | An XML declaration named an encoding this runtime cannot read: a Warning when the file was then read ignoring the declaration, an Error when it still could not be read. |
| `const string MalformedXml = "FOM1013"` | The file is not well-formed XML, or goes over a limit on entities or nesting, so nothing was read from it (Error). |
| `const string XmlRootMissing = "FOM1014"` | The XML document has no root element (an empty file, or only a declaration, comments and whitespace), so nothing was read from it (Error). |
| `const string OmtHeaderRecognised = "FOM1015"` | An HLA 1.3 object model was read with one of its two known header lines (Info). |
| `const string OmtHeaderMissing = "FOM1016"` | An HLA 1.3 object model opens with neither known header line (Warning). |
| `const string ParserFailed = "FOM1017"` | A parser failed unexpectedly on a file (Error). |
| `const string XmlRootUnexpected = "FOM2001"` | The XML root element is not `objectModel` (Error). |
| `const string XmlElementEmpty = "FOM2002"` | An XML element is present but carries nothing; it was ignored (Warning). |
| `const string XmlElementUnnamed = "FOM2003"` | A named XML element has no name; a placeholder was used (Warning). |
| `const string XmlDataTypeRepeated = "FOM2004"` | A datatype name is defined twice in one XML file, in one table or two (Warning). Lookups find the first definition. |
| `const string XmlNestingTooDeep = "FOM2005"` | An IEEE 1516 class tree is nested deeper than the parser follows; the classes below the limit were not read (Warning). |
| `const string XmlTableSkipped = "FOM2006"` | A table the library does not read; its content was skipped: a Warning for a datatype table, an Info for any other table of the object model. |
| `const string MalformedSExpression = "FOM3001"` | Unbalanced parentheses or an unterminated string in an S-expression (Warning). |
| `const string FedElementMissing = "FOM3002"` | A FED file does not begin with a `(FED …)` element (Error). |
| `const string FedBlockMissing = "FOM3003"` | A FED file declares no `(objects …)` or no `(interactions …)` block (Warning). |
| `const string Hla13ValueMissing = "FOM3004"` | A FED header clause carries no value (Warning). |
| `const string Hla13ElementUnnamed = "FOM3005"` | An HLA 1.3 element declares no name (Warning). |
| `const string Hla13TokenCount = "FOM3006"` | A FED attribute or interaction class has too few or too many tokens (Warning). |
| `const string Hla13NestingTooDeep = "FOM3007"` | An HLA 1.3 class tree is nested deeper than the parser follows (Warning). |
| `const string Hla13ElementUnrecognised = "FOM3008"` | An element the HLA 1.3 grammar does not define (Info). |
| `const string OmtRecoveryUsed = "FOM3009"` | An OMT file could not be read as a whole and was recovered block by block (Warning). |
| `const string OmtUnterminatedString = "FOM3010"` | An OMT value is missing its closing quote (Warning). |
| `const string OmtNothingRecovered = "FOM3011"` | No block could be recovered from an OMT file (Error). |
| `const string OmtBlocksRecovered = "FOM3012"` | How many blocks recovery read from an OMT file (Info). |
| `const string OmtDuplicateId = "FOM3013"` | Two OMT classes or interactions declare the same ID (Warning). |
| `const string OmtParentIsSelf = "FOM3014"` | An OMT parent pointer names the element itself (Warning). |
| `const string OmtParentNotFound = "FOM3015"` | An OMT parent pointer names no declared element (Warning). |
| `const string OmtIdMissing = "FOM3016"` | An OMT class or interaction declares no ID, so nothing can inherit from it (Warning). |
| `const string OmtParentCycle = "FOM3017"` | OMT parent pointers form a cycle (Warning). |
| `const string OmtParentByName = "FOM3018"` | An OMT parent pointer gives a name instead of an ID and was resolved by name (Warning). |
| `const string OmtFedNameNoted = "FOM3019"` | An OMT names the FED it was written for, which the model has no place for (Info). |
| `const string PairMismatch = "FOM4001"` | An element one file of an HLA 1.3 pair declares and the other does not (Warning). |
| `const string PairMerged = "FOM4002"` | What the merge of an HLA 1.3 pair took from the OMT (Info). |
| `const string PairMatchedByName = "FOM4003"` | A class the two files of an HLA 1.3 pair place under different parents, paired by its own name alone, so what it took from the OMT is a guess (Warning; Info in the management object model). |
| `const string ModuleMergeConflict = "FOM5001"` | A later module defines an element differently from an earlier one, or gives a note label different text (Warning). |
| `const string MixedRevisions = "FOM5002"` | The modules follow different IEEE 1516 revisions (Warning). |
| `const string StrictMergeViolation = "FOM5003"` | A class breaks the IEEE 1516 module-merge rule under the internal strict merge (Error). No load raises it: the loader always merges leniently until strict merging is settled. |
| `const string StandardsMixed = "FOM6001"` | HLA 1.3 and IEEE 1516 files were loaded together (Error). |
| `const string Hla13FileMix = "FOM6002"` | The HLA 1.3 files are not one FED, one OMT or one of each (Error). |
| `const string ClassListedTwice = "FOM7001"` | A class listed in a second place in its tree; the second listing was dropped (Error). |
| `const string ClassCycle = "FOM7002"` | A class listed below its own descendant; the link was dropped (Error). |
| `const string DataTypeNotDefined = "FOM8001"` | A datatype used but defined nowhere (Warning). |

- Each range runs without gaps: the six file problems come first (FOM1001-FOM1006) and the IEEE 1516 content codes start at FOM2001.
- FOM5003 belongs to the deferred strict merge, so a load never raises it.

### DiagnosticSnippet sealed class

The source text around one diagnostic: what the parser saw, so the diagnostic can be shown without opening the file. Data only; the caller formats it.

*How to get one:* FomDiagnostic.Snippet; public ctor for rebuilding diagnostics

| Member | What it does |
|---|---|
| `public DiagnosticSnippet(int firstLineNumber, IReadOnlyList<string> lines, int markLine, int markColumn, int markLength)` | Creates a snippet; validates that the mark lies inside the lines. |
| `int FirstLineNumber { get; }` | The 1-based line number of `Lines[0]`. |
| `IReadOnlyList<string> Lines { get; }` | Up to 2 lines before the problem, the problem line, and up to 2 after; each line cut to 160 characters, tabs kept. |
| `int MarkLine { get; }` | The 1-based line number the mark is on. |
| `int MarkColumn { get; }` | The 1-based column where the mark starts. |
| `int MarkLength { get; }` | How many characters the mark covers (at least 1). |

- Kept small on purpose: at most 5 lines of at most 160 characters per diagnostic, only for warnings and errors.
- Merge conflicts, FED/OMT mismatches, missing datatypes and loader-level issues have no single place in a file, so they carry no snippet; their Subject and RelatedElements name each side.

### DiagnosticSeverity enum

The severity of a FomDiagnostic. Never renumbered.

*How to get one:* FomDiagnostic.Severity

| Member | What it does |
|---|---|
| `Info = 0` | Informational. |
| `Warning = 1` | Warning. |
| `Error = 2` | Error; makes HasErrors true. |

### FomStandard enum

Which HLA standard a document follows. Never renumbered, because callers may store it.

*How to get one:* FomDocument.Standard, FomLoader.DetectStandard or FomFileFormat.Standard

| Member | What it does |
|---|---|
| `Unknown = 0` | Not detected. |
| `Hla13 = 1` | HLA 1.3. |
| `Ieee1516_2000 = 2` | IEEE 1516-2000. |
| `Ieee1516_2010 = 3` | IEEE 1516-2010 (Evolved). |
| `Ieee1516_2025 = 4` | IEEE 1516-2025. |

- CA1707 is suppressed for the underscore names.

### FomNode abstract class

The base of every named model element.

*How to get one:* base of all model nodes; private protected ctor, so it cannot be derived outside the library

| Member | What it does |
|---|---|
| `string Name { get; }` | The element name. |
| `string QualifiedName { get; }` | The dotted qualified name; always computed at Build or Seal (no ctor takes it). |
| `string? Semantics { get; }` | The semantics text. |
| `string? Notes { get; }` | The note references. |
| `override string ToString()` | QualifiedName, or Name when QualifiedName is empty. For debugging, with no wording contract. |

### FomReadOnlyList sealed class

`FomReadOnlyList<T>`, derived from `System.Collections.ObjectModel.ReadOnlyCollection<T>`: the read-only list type used for every model collection.

*How to get one:* model collection properties; no public ctor

| Member | What it does |
|---|---|
| `public new List<T>.Enumerator GetEnumerator()` | Makes foreach allocation-free. |
| `int Count { get; } (inherited)` | From `ReadOnlyCollection<T>`. |
| `T this[int index] { get; } (inherited)` | From `ReadOnlyCollection<T>`. |
| `int IndexOf(T value) (inherited)` | From `ReadOnlyCollection<T>`. |

- The internal Add, Insert and AddRange throw InvalidOperationException once the owning document is sealed.

### FomCardinality readonly struct

The parsed cardinality; its Text keeps the raw text. Implements `IEquatable<FomCardinality>`.

*How to get one:* Cardinality on FomAttribute, FomParameter, ArrayDataType and RecordField (the ctors parse the string); static Parse

| Member | What it does |
|---|---|
| `FomCardinalityKind Kind { get; }` | The shape of the text. |
| `string? Text { get; }` | The raw text, always kept. |
| `int? Minimum { get; }` | The lower bound of a Range. For Fixed, Minimum == Maximum == n. |
| `int? Maximum { get; }` | The upper bound; null means unbounded. For Fixed, the element count. |
| `static FomCardinality Parse(string? text)` | Never throws. null or blank gives Unspecified; "3" gives Fixed(3); "Dynamic" gives Dynamic; "[1..10]" gives Range(1, 10); "0+", "1+" or "n+" gives Range(n, null); anything else, including multi-dimensional text, gives Unrecognized with Text kept. |
| `static bool operator ==(FomCardinality left, FomCardinality right)` | Value equality. |
| `static bool operator !=(FomCardinality left, FomCardinality right)` | Value inequality. |
| `public FomCardinality()` | The default value: Unspecified with no Text, equal to Parse(null). |
| `bool Equals(FomCardinality other)` | True when Kind, Text (ordinal), Minimum and Maximum are all equal. |
| `override bool Equals(object? obj)` | The same, for a boxed FomCardinality; false for anything else. |
| `override int GetHashCode()` | Consistent with Equals. |
| `override string ToString()` | Returns Text, or "" when Text is null. |

- One Cardinality property holds the raw text and its reading.
- No FixedCount: for Fixed, read Maximum.Value.

### FomCardinalityKind enum

The shape of a FomCardinality.

*How to get one:* FomCardinality.Kind

| Member | What it does |
|---|---|
| `Unspecified = 0` | No text. |
| `Fixed = 1` | A fixed count. |
| `Dynamic = 2` | "Dynamic". |
| `Range = 3` | A bounded or open range. |
| `Unrecognized = 4` | Any other text, kept in Text. |

### FomDataTypeKind enum

Which of the six datatype kinds a FomDataType is.

*How to get one:* FomDataType.Kind

| Member | What it does |
|---|---|
| `Basic = 0` | BasicDataType. |
| `Simple = 1` | SimpleDataType. |
| `Enumerated = 2` | EnumeratedDataType. |
| `Array = 3` | ArrayDataType. |
| `FixedRecord = 4` | FixedRecordDataType. |
| `VariantRecord = 5` | VariantRecordDataType. |

### FomDataTypeOrigin enum

Where a resolved datatype came from.

*How to get one:* FomDataType.Origin

| Member | What it does |
|---|---|
| `Document = 0` | Parsed or built in this document. |
| `StandardMim = 1` | From StandardDataTypes.Mim. |
| `Hla13Primitive = 2` | From StandardDataTypes.Hla13Primitives. |

### FomEncodingKind enum

The typed reading of an array Encoding.

*How to get one:* ArrayDataType.EncodingKind

| Member | What it does |
|---|---|
| `Unspecified = 0` | No encoding given. |
| `HlaFixedArray = 1` | HLAfixedArray. |
| `HlaVariableArray = 2` | HLAvariableArray. |
| `Custom = 3` | Any other encoding, for example `RPRlengthlessArray`; the raw Encoding is kept. |

- Array-only. If the deferred record EncodingKind comes back, HlaFixedRecord and HlaVariantRecord take the next values after Custom (4 and 5).

### FomOrderKind enum

The typed reading of Order.

*How to get one:* OrderKind on FomAttribute and FomInteractionClass

| Member | What it does |
|---|---|
| `Unspecified = 0` | No text. |
| `Receive = 1` | Receive order. |
| `TimeStamp = 2` | Timestamp order. |
| `Unrecognized = 3` | Any other text. |

### FomTransportationKind enum

The typed reading of Transportation. HLAreliable and reliable fold together, as do HLAbestEffort and best_effort.

*How to get one:* TransportationKind on FomAttribute and FomInteractionClass

| Member | What it does |
|---|---|
| `Unspecified = 0` | No text. |
| `Reliable = 1` | Reliable. |
| `BestEffort = 2` | Best effort. |
| `Custom = 3` | A named transportation listed in doc.Transportations. |

- No Unrecognized member.

### Endianness enum

The byte order of a basic type.

*How to get one:* BasicDataType.Endianness

| Member | What it does |
|---|---|
| `Unspecified = 0` | Not stated. |
| `Big = 1` | Big-endian. |
| `Little = 2` | Little-endian. |

### PrimitiveKind enum

What the bits of a catalogue basic type mean.

*How to get one:* BasicDataType.PrimitiveKind (catalogue entries only)

| Member | What it does |
|---|---|
| `SignedInteger = 0` | A two's-complement signed integer. |
| `UnsignedInteger = 1` | An unsigned integer. |
| `FloatingPoint = 2` | An IEEE 754 float. |
| `Octet = 3` | Uninterpreted bytes. |
| `Character = 4` | A character. |
| `Boolean = 5` | True or false. |
| `CharacterString = 6` | Characters of unstated length. |


### FomTime sealed class

The time representation block (timestamp and lookahead).

*How to get one:* FomDocument.Time; public ctor (new FomTime() is the empty block)

| Member | What it does |
|---|---|
| `public FomTime(string? timeStampDataType = null, string? timeStampSemantics = null, string? lookaheadDataType = null, string? lookaheadSemantics = null)` | Creates a time block. |
| `string? TimeStampDataType { get; }` | The raw timestamp datatype. |
| `string? TimeStampSemantics { get; }` | The raw timestamp semantics. |
| `string? LookaheadDataType { get; }` | The raw lookahead datatype. |
| `string? LookaheadSemantics { get; }` | The raw lookahead semantics. |
| `bool IsEmpty { get; }` | True when all four are empty. |

- No static Empty: use new FomTime().

### FomDimension sealed class : FomNode

A dimension table row.

*How to get one:* FomDocument.Dimensions; public ctor

| Member | What it does |
|---|---|
| `public FomDimension(string name, string? dataType = null, string? upperBound = null, string? normalization = null, string? value = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? DataType { get; }` | The raw datatype. |
| `string? UpperBound { get; }` | The raw upper bound. |
| `string? Normalization { get; }` | The raw normalization. |
| `string? Value { get; }` | The raw value. |

### FomRoutingSpace sealed class : FomNode

An HLA 1.3 routing space row.

*How to get one:* FomDocument.RoutingSpaces; public ctor

| Member | What it does |
|---|---|
| `public FomRoutingSpace(string name, string? semantics = null, string? notes = null, IEnumerable<string>? dimensions = null)` | Creates a routing space. The dimension names are copied at construction. |
| `FomReadOnlyList<string> Dimensions { get; }` | The dimension names, as passed to the ctor. |

### FomTransportation sealed class : FomNode

A transportation table row.

*How to get one:* FomDocument.Transportations; public ctor

| Member | What it does |
|---|---|
| `public FomTransportation(string name, string? reliable = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? Reliable { get; }` | The raw reliable flag. |

### FomSynchronization sealed class : FomNode

A synchronization point row.

*How to get one:* FomDocument.Synchronizations; public ctor

| Member | What it does |
|---|---|
| `public FomSynchronization(string name, string? capability = null, string? dataType = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? Capability { get; }` | The raw capability. |
| `string? DataType { get; }` | The raw tag datatype. |

### FomUpdateRate sealed class : FomNode

An update rate row.

*How to get one:* FomDocument.UpdateRates; public ctor

| Member | What it does |
|---|---|
| `public FomUpdateRate(string name, string? rate = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? Rate { get; }` | The raw rate. |

### FomSwitch sealed class : FomNode

A switch row.

*How to get one:* FomDocument.Switches; public ctor

| Member | What it does |
|---|---|
| `public FomSwitch(string name, string? isEnabled = null, string? resignSwitch = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? IsEnabled { get; }` | The raw enabled flag, as a string. |
| `string? ResignSwitch { get; }` | The raw resign switch. |

### FomTag sealed class : FomNode

A tag row.

*How to get one:* FomDocument.Tags; public ctor

| Member | What it does |
|---|---|
| `public FomTag(string name, string? dataType = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? DataType { get; }` | The raw datatype. |

### FomNote sealed class : FomNode

A note row.

*How to get one:* FomDocument.Notes; public ctor

| Member | What it does |
|---|---|
| `public FomNote(string name, string? label = null, string? text = null, string? semantics = null, string? notes = null)` | Creates a row. |
| `string? Label { get; }` | The note label. |
| `string? Text { get; }` | The note text. |

### StandardDataTypes static class

The standard MIM datatypes and the HLA 1.3 primitives as sealed FomDataTypeTables. Used by TryResolveDataType, the completeness check, wire-layout code and code generators.

*How to get one:* static

| Member | What it does |
|---|---|
| `static FomDataTypeTables Mim { get; }` | The standard MIM types (Origin = StandardMim): basic types with PrimitiveKind, simple types, enumerations (HLAboolean and the rest), arrays with EncodingKind, and records. |
| `static FomDataTypeTables Hla13Primitives { get; }` | The HLA 1.3 spellings as BasicDataType entries (Origin = Hla13Primitive); string and wstring have SizeInBits null. |
| `static bool IsNotApplicable(string? dataType)` | True for "NA" or "N/A", ignoring case. "none" is not one of them. |


### HlaWellKnownNames static class

Names fixed by the HLA standards, plus a helper for the root spellings.

*How to get one:* static

| Member | What it does |
|---|---|
| `public const string ObjectRoot = "HLAobjectRoot"` | The 1516 object root |
| `public const string InteractionRoot = "HLAinteractionRoot"` | The 1516 interaction root |
| `public const string PrivilegeToDelete = "HLAprivilegeToDeleteObject"` | The 1516 delete-privilege attribute |
| `public const string Manager = "HLAmanager"` | The 1516 MOM sub-root |
| `public const string Hla13ObjectRoot = "ObjectRoot"` | The 1.3 object root |
| `public const string Hla13InteractionRoot = "InteractionRoot"` | The 1.3 interaction root |
| `public const string Hla13PrivilegeToDelete = "privilegeToDelete"` | The 1.3 delete-privilege attribute |
| `public const string Hla13Manager = "Manager"` | The 1.3 MOM sub-root |
| `static string WithoutRoot(string qualifiedName)` | Strips a leading object or interaction root in either spelling, matched ordinally as a whole first segment; "" for a root; a name without a root is returned unchanged. Null throws ArgumentNullException. |

- No IsObjectRoot or IsInteractionRoot: compare against the constants.

## Deferred until an app needs it

Each comes back later without breaking callers.

- FomLoadOptions and FomModuleMergeStrictness (strict merge, FOM5003): a new overload `Load(IReadOnlyList<string>, FomLoadOptions)`, options required, once an RTI join test settles the strict rule.
- Several files from streams (FomSource): a new Load overload. One file from a stream is Load(Stream, string), for documents made in memory.
- SharingKind, OwnershipKind, UpdateTypeKind and their enums: new get-only properties and new enums.
- EncodingKind on FixedRecordDataType and VariantRecordDataType: new properties, plus new FomEncodingKind values after Custom.
- FomFileKind, DetectFileKind and FomFileFormat.Kind: a new enum, method and property.
- The full table, with what to use meanwhile, is in api-design.md.

## Details

- Diagnostic codes: 53 codes in the documented ranges (FOM1001-FOM1017, FOM2001-FOM2006, FOM3001-FOM3019, FOM4001-FOM4003, FOM5001-FOM5003, FOM6001-FOM6002, FOM7001-FOM7002, FOM8001). FOM4002 is the Info summary of an HLA 1.3 pair merge, FOM7001 a class listed twice, and FOM5003 belongs to the deferred strict merge, so a load never raises it. The constants are public (FomDiagnosticCodes).
- FomNode.ToString(): QualifiedName, or Name when QualifiedName is empty; no wording contract.
- Datatype constructors: every raw field is a string? with no default (it must be passed, null allowed); semantics and notes default to null; the child list comes last and defaults to null. FomParameter, FomAttribute, the class and the table-row constructors default every argument after name to null.
- FomInteractionClass.TryGetParameter(string name, out EffectiveParameter? parameter).
- FomLoader.DetectStandard(string filePath): a missing, locked or unreadable file gives Unknown; only a null path throws (ArgumentNullException). SupportedFormats is an `IReadOnlyList<FomFileFormat>` in the fixed order shown under FomFileFormat.
- FomFileFormat.HasExtension(string? extension): ignores case and accepts the extension with or without its leading dot; null or blank is false.
- FomCardinality: Equals(FomCardinality), Equals(object) and GetHashCode are listed in its table; there are no factory methods for Fixed or Range; ToString() is "" when Text is null.
- ModelIdentification, FomDataTypeTables, FomLoadResult and FomFileFormat have no public constructor. ModelReference and FomDiagnostic have reference equality.
- FomDataType.Origin is Document for every node made with a public constructor. FomDocumentBuilder.AddDataType throws ArgumentException for a catalogue entry, which already belongs to a sealed table.
- FomTransportationKind: a name that is neither reliable nor best effort, in any spelling, is Custom, whether or not doc.Transportations lists it.
- Null names: TryGetAttribute, TryGetParameter, TryGetDataType and TryResolveDataType throw ArgumentNullException, like the class lookups. WithIdentification(null) throws ArgumentNullException.
- GetRtiName: Unknown throws ArgumentException; an undefined value throws ArgumentOutOfRangeException.
- Case in the module merge: classes and members are matched ordinally; datatype definitions ignoring case, like every datatype lookup. Two modules that spell one datatype name differently in case give one datatype (the first) and a Warning FOM5001 whose subject is the kept spelling and whose message names both. A datatype name repeated inside one file, exactly or differing only in case, is a Warning FOM2004 for each repeat. A load of several modules then keeps only the first definition; a load of one file keeps every definition in `AllDataTypes()`. Lookups find the first either way.
- `FomReadOnlyList<T>`: the other members inherited from `ReadOnlyCollection<T>` (Contains, CopyTo and the interface implementations) are available and not listed.
- Wire (Lxn.Hla.Fom.Wire) is a separate package in its own namespace, listed type by type in [wire-reference.md](wire-reference.md). It uses only the public surface on this page, with no InternalsVisibleTo, and reuses DiagnosticSeverity, Endianness, PrimitiveKind, FomCardinality, EnumeratorValue and FomDataType instead of redeclaring them. Its findings are WireFinding objects with WIRE codes, never FomDiagnostic or FOM codes.
