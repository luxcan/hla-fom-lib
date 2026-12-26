# Lxn.Hla.Fom — public API design

Status: implemented. [api-reference.md](api-reference.md) lists the surface as built.

## Basis

The API follows the .NET Framework Design Guidelines. It combines a single entry point for loading with a document that is an immutable value and answers queries.

## Decisions at a glance

- **One entry point.** `FomLoader.Load` takes loose paths (`params string[]`) or a list (`IReadOnlyList<string>`). It loads anything the library reads (a FED, an OMT, a FED+OMT pair, an FDD, a module set) and never throws for file content. `Load(Stream, string)` reads one file from a stream. A caller that wants an exception throws its own from `HasErrors`. Load options (merge strictness) are deferred; they can come back as a new overload, which is non-breaking.
- **Immutable model.** Every model property is get-only, every collection is read-only, and a loaded document is safe to read from many threads. Typed values (`OrderKind`, `SizeInBits`, …) sit beside the raw text, which is kept exactly as written. Cardinality is one `FomCardinality` property whose `Text` keeps the raw text.
- **Query API on the model.** `TryGetObjectClass` / `TryGetInteractionClass` (any root spelling), `EffectiveAttributes()` / `TryGetAttribute` (with inheritance), `TryResolveDataType` (document, then the standard MIM, then the IEEE 1516-2025 additions or the HLA 1.3 primitives where the standard has them), `AllObjectClasses()`, `Depth`, `GetRtiName`, `IsManagementObjectModel`.
- **Building documents** (stored elsewhere, made by tests or converters) goes through `FomDocumentBuilder`: public constructors for elements, with their child items (attributes, parameters, enumerators, fields, alternatives, dimensions) passed in; classes linked by instance with one `AddObjectClass(cls, parent)` call; a parent may be added after its child; cycles become an error diagnostic.
- **One load, one diagnostics list**. A load has three stages: parse each file, merge the files, check the finished document. Every issue any stage finds is a `FomDiagnostic` in the one list `FomLoadResult.Diagnostics`: file problems, merge conflicts, FED/OMT mismatches, missing datatypes and class links dropped at Seal alike. Its `Category` says which stage found it. Each carries a stable code (`FOM1001`…), the file it came from when there is one, and `Subject`/`RelatedElements` naming the elements involved.
- **Results are read-only data**, in the root namespace: no display text, no fake items. `FomLoadResult` is `Document`, `Diagnostics`, `HasErrors` and `IsEmpty`. There are no merge result types; merge and completeness issues are diagnostics.
- **Small surface**. Parsers, tokenizer, mergers, cloner and inheritance helpers are internal; their work is reached through the loader and the model. The library has no display text. There are exactly two public namespaces, `Lxn.Hla.Fom` and `Lxn.Hla.Fom.Model`. Members without a clear need are deferred (see "Deferred until an app needs it").

## Usage examples

The samples follow each other in one method, and use a harbour base module and a module that adds tugs to it.

**Load files and check the diagnostics**

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire;

FomLoadResult result = FomLoader.Load("harbour.xml", "tugs.xml");   // never throws for file content
foreach (FomDiagnostic diagnostic in result.Diagnostics) {
    Console.WriteLine(diagnostic);
}

if (result.HasErrors) {
    throw new InvalidDataException("The harbour FOM could not be read.");   // the caller decides what an error means
}

FomDocument fom = result.Document;
```

A datatype that is used but defined nowhere is a Warning, because one module alone may be loaded on purpose:

```csharp
IEnumerable<string> missing = result.Diagnostics
    .Where(d => d.Code == FomDiagnosticCodes.DataTypeNotDefined)
    .Select(d => d.Subject ?? "");
Console.WriteLine("Missing datatypes: " + string.Join(", ", missing));
```

**Look up a class and its effective members**

```csharp
if (fom.TryGetObjectClass("Vessel.Tug", out var tug)) {   // "HLAobjectRoot." or "ObjectRoot." in front works too
    Console.WriteLine(tug.GetRtiName(fom.Standard));    // HLAobjectRoot.Vessel.Tug
    foreach (EffectiveAttribute member in tug.EffectiveAttributes()) {   // inherited first
        Console.WriteLine(member.DeclaredBy.Name + "." + member.Attribute.Name + ": " + member.Attribute.DataType);
    }
}
```

**Resolve a datatype**

```csharp
if (fom.TryResolveDataType("Metres", out var dataType)) {   // ignores case
    Console.WriteLine(dataType.Kind + " from " + dataType.Origin);   // Simple from Document
    if (dataType is SimpleDataType simple) {
        Console.WriteLine(simple.Representation + ", in " + simple.Units);
    }
}
```

**Merge modules**

Modules are given in dependency order, bases first. A conflict between two modules is a Warning, and the first definition is kept.

```csharp
FomLoadResult merged = FomLoader.Load(new List<string> { "harbour.xml", "tugs.xml" });
foreach (FomDiagnostic conflict in merged.Diagnostics.Where(d => d.Code == FomDiagnosticCodes.ModuleMergeConflict)) {
    Console.WriteLine(conflict.Subject + ": " + string.Join(" and ", conflict.RelatedElements));   // the element, then the modules
}

ModelIdentificationBuilder identification = merged.Document.Identification.ToBuilder();
identification.Name = "Whole harbour";
FomDocument renamed = merged.Document.WithIdentification(identification.Build());   // shares everything else
```

**Rebuild a document with the builder**

```csharp
var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010) { Identification = renamed.Identification };
builder.AddDataType(new SimpleDataType("Metres", representation: "HLAfloat64BE", units: "m", resolution: "0.1", accuracy: "0.1"));

var root = new FomObjectClass(HlaWellKnownNames.ObjectRoot);
var vessel = new FomObjectClass("Vessel", attributes: new[] { new FomAttribute("Draught", dataType: "Metres") });
builder.AddObjectClass(vessel, root);   // a parent may be added after its child
builder.AddObjectClass(root);

FomDocument built = builder.Build();    // sealed like a loaded document
Console.WriteLine(vessel.Attributes[0].QualifiedName);   // HLAobjectRoot.Vessel.Draught
```

**Decode a value**

```csharp
WireModel wire = WireModel.Create(built);
if (wire.TryGetMemberType(vessel.Attributes[0], out var type)) {
    byte[] octets = { 0x40, 0x1A, 0, 0, 0, 0, 0, 0 };
    WireDecodeResult decoded = WireDecoder.Decode(type, octets, 0, octets.Length, "Draught");   // never throws on bad octets
    if (!decoded.HasErrors && decoded.Value.TryGetDouble(out double draught)) {
        Console.WriteLine(draught);   // 6.5
    }
}
```

[wire-design.md](wire-design.md) has more examples for `Lxn.Hla.Fom.Wire`.

## API layers and entry points

```text
LAYER 0: the obvious entry point (namespace Lxn.Hla.Fom). Most callers need only this and Lxn.Hla.Fom.Model.
  var result = FomLoader.Load(paths);   // never throws on content
  if (result.HasErrors) ...; var doc = result.Document; doc.TryGetObjectClass(name, out cls); cls.EffectiveAttributes();

public static class FomLoader {
    public static FomLoadResult Load(params string[] filePaths);                 // loose files or an array
    public static FomLoadResult Load(IReadOnlyList<string> filePaths);           // a list, such as a module set
    public static FomLoadResult Load(Stream stream, string sourceName);          // one file from a stream; the name stands in for the path
    public static IReadOnlyList<FomFileFormat> SupportedFormats { get; }         // 5 formats: 1.3 .fed; 1.3 .omt/.omd; 1516-2000, -2010, -2025 .xml/.fdd
    public static FomStandard DetectStandard(string filePath);                   // never throws on content
}

Overload rule: two Load methods for paths, one for loose paths or an array and one for a list, so no
caller needs .ToArray(). An array binds to the params form. A stream is one file, so an HLA 1.3 pair or a module
set needs the path forms. Load options (merge strictness) are deferred. They would come back as one new overload,
Load(IReadOnlyList<string> filePaths, FomLoadOptions options) with options required, which is non-breaking and
does not clash with an existing form.

public sealed class FomFileFormat {   // Lxn.Hla.Fom; internal ctor
    FomStandard Standard { get; }  IReadOnlyList<string> Extensions { get; }  bool HasExtension(string? extension);
}

Accepted inputs:
- HLA 1.3:
  - one .fed;
  - one .omt or .omd on its own: the topmost class is the root, with no ObjectRoot and no MOM;
  - one .fed plus one .omt: merged, with the FED as the spine and the OMT supplying datatypes, and routing spaces where the FED names none; unmatched elements are Hla13Merge diagnostics.
- IEEE 1516:
  - one FDD;
  - N modules in dependency order, merged inside the loader; a class declared in a later module than its parent still links; conflicts are ModuleMerge diagnostics, always Warnings (FOM5001).
  - To include a MIM, pass it as the first module.
  - IEEE 1516-2025 reference datatypes are read as simple types over their representation. A table the library does not read is FOM2006.
- Class trees are read 64 levels deep; deeper classes are left out with a Warning (FOM2005 or FOM3007). An XML file whose elements nest more than 512 levels deep is refused (FOM1013).
- Encoding: HLA 1.3 files are read as UTF-8 when valid, otherwise Latin-1, with escape handling. XML follows its declared encoding and any BOM; a file the XML reader refuses because of its encoding is read once more ignoring the declaration (UTF-8 when valid, else Latin-1), with a diagnostic.
- Each file is read once.

What throws: only programmer errors. A null or empty array, or a null entry, throws ArgumentNullException or ArgumentException. Everything else is a diagnostic in the one Diagnostics list: a missing or unreadable file, malformed content, an undetectable or mixed standard, a wrong 1.3 file mix, a failed module, a merge conflict or mismatch, a datatype used but defined nowhere, or a class cycle. A stream that cannot be read or a blank source name throws ArgumentException too. A caller that wants an exception throws its own when HasErrors is true.

LAYER 1: what the load says about itself. FomLoadResult holds Document, Diagnostics (every issue from every stage, each with a Category), HasErrors and IsEmpty (see "Results, diagnostics and errors").

LAYER 2: querying the model (see "Model"). This covers:
- document lookups: TryGetObjectClass, TryGetInteractionClass, TryResolveDataType, DataTypes.TryGetDataType;
- pre-order walks: AllObjectClasses(), AllInteractionClasses();
- per-class inheritance: EffectiveAttributes(), TryGetAttribute, Depth, and Parent for walking up;
- RTI names and MOM detection: GetRtiName(standard), IsManagementObjectModel;
- typed values beside the raw strings;
- the standard catalogue: StandardDataTypes.Mim and StandardDataTypes.Hla13Primitives.

LAYER 3: advanced
- Copy-with edits: FomDocument.WithIdentification(ModelIdentification), together with ModelIdentification.ToBuilder().
- FomDocumentBuilder: documents made without a file, for example by tests or converters (see "Building documents").
- FomLoader.SupportedFormats and FomLoader.DetectStandard(path): to check a file before loading it; they never throw on content.

LAYER 4 (separate package Lxn.Hla.Fom.Wire; every type and member is in wire-reference.md)
- WireModel.Create(FomDocument) resolves every datatype and member once. The result is read-only and safe for concurrent reads; what cannot be laid out is in Findings, never thrown.
- bool TryGetType(string dataTypeName, out WireType type), and bool TryGetMemberType(FomAttribute or FomParameter, out WireType type) for a member's value (HLA 1.3 cardinality applied).
- bool WireType.TryResolvePath(string rootName, string path, WireChoices choices, out WireFieldLocation location, out WireFinding error); WireChoices holds the chosen variant alternatives and array counts, keyed by path.
- WireDecoder.Decode(WireType, byte[], int offset, int count, string rootName) returns a WireDecodeResult { Value, Findings } and never throws on bad bytes; WireDecoder.Validate gives the findings only.
- WireValueBuilder sets values by path and writes the octets with the decoder's rules.
```

## Model

```text
Namespace Lxn.Hla.Fom.Model. Everything in it is read-only to consumers.

CONTRACT
- Immutability:
  - Every public property is get-only; setters are internal.
  - Every collection is a FomReadOnlyList<T>.
  - FomDocument has no public constructor.
  - A document from Load, Build or WithIdentification, and everything reachable from it, is never changed again.
  - Nodes keep no back-pointer to their document, so WithIdentification can share every subtree.
- Thread safety:
  - Concurrent reads from any number of threads are safe.
  - Lookup indexes, counts, Depth, HasErrors and IsEmpty are built eagerly in Seal.
  - Per-class caches (effective members and their name index) are built lazily and published with LazyInitializer/Interlocked.CompareExchange. They are pure functions of immutable data, so a race only repeats work.
  - Builders are not thread-safe.
  - This contract is documented on FomDocument and in the README.
- Structure:
  - After Seal, each class appears once and has at most one Parent, and Parent agrees with Children.
  - There are no cycles. A cycle found in a parsed or built document is broken at the edge that closes it, the closing class becomes a root, and Seal adds Error FOM7002 (Category Structure).
  - A class walk needs no visited set or depth limit, and Parent leads up to null.
  - Each member, enumerator, field, alternative and dimension list belongs to one owner; it is copied when the owner is constructed.
  - Datatype graphs may still be recursive, so callers that walk them keep a visited set.
- Order and determinism:
  - Every list keeps declaration order.
  - The same inputs always give the same document and the same diagnostics in the same order.
- Raw text: kept exactly as written. Typed companions sit beside it and never replace it; parsing a typed companion never throws. The one exception is cardinality: a single FomCardinality Cardinality property, whose Text is the raw text.
- Naming:
  - An enum companion is named <Raw>Kind (Order/OrderKind).
  - A numeric companion is named for its meaning and unit: SizeInBits, NumericValues, EnumeratorNames.
- Case rule (not confirmed by joining an RTI):
  - Class and member lookups are ordinal.
  - Datatype lookups ignore case; the first match by table order, then declaration order, wins.
  - Each lookup method documents its rule.
- Inheritance rule (the one library rule):
  - Members are matched by name, ordinal, across the ancestors root-first.
  - Inherited members come first.
  - A name redeclared by a subclass counts once, against the ancestor that introduced it, and keeps that position.
- Duplicate qualified names: lookups return the first in pre-order.

COLLECTION
public sealed class FomReadOnlyList<T> : System.Collections.ObjectModel.ReadOnlyCollection<T>
- No public constructor.
- Internal Add/Insert/AddRange, which throw InvalidOperationException once the owning document is sealed.
- `public new List<T>.Enumerator GetEnumerator()` makes foreach allocation-free.
- IndexOf and Count come from ReadOnlyCollection<T>.

DOCUMENT
public sealed class FomDocument {
  FomStandard Standard { get; }
  string? SourcePath { get; }          // for a merge: the FED, or the last module
  string? SourceNamespace { get; }
  ModelIdentification Identification { get; }
  FomTime Time { get; }                // never null; an empty new FomTime() when absent
  FomReadOnlyList<FomObjectClass> ObjectClasses { get; }              // roots
  FomReadOnlyList<FomInteractionClass> InteractionClasses { get; }    // roots
  FomDataTypeTables DataTypes { get; }
  FomReadOnlyList<FomDimension> Dimensions { get; }
  FomReadOnlyList<FomRoutingSpace> RoutingSpaces { get; }
  FomReadOnlyList<FomTransportation> Transportations { get; }
  FomReadOnlyList<FomSynchronization> Synchronizations { get; }
  FomReadOnlyList<FomUpdateRate> UpdateRates { get; }
  FomReadOnlyList<FomSwitch> Switches { get; }
  FomReadOnlyList<FomTag> Tags { get; }
  FomReadOnlyList<FomNote> Notes { get; }
  FomReadOnlyList<FomDiagnostic> Diagnostics { get; }   // every issue from every stage of the load or build
  bool HasErrors { get; }
  bool IsEmpty { get; }                // no classes, interactions, datatypes or dimensions; O(1)
  int AttributeCount { get; }  int ParameterCount { get; }   // declared members in the whole document; computed at Seal
  IReadOnlyList<FomObjectClass> AllObjectClasses();                 // pre-order, parents first; cached, so Count is the class count
  IReadOnlyList<FomInteractionClass> AllInteractionClasses();
  bool TryGetObjectClass(string qualifiedName, [NotNullWhen(true)] out FomObjectClass? objectClass);
  bool TryGetInteractionClass(string qualifiedName, [NotNullWhen(true)] out FomInteractionClass? interactionClass);
  bool TryResolveDataType(string name, [NotNullWhen(true)] out FomDataType? dataType);
  FomDocument WithIdentification(ModelIdentification identification);   // new sealed document sharing everything else
}

Class lookup rules:
- Each lookup is one O(1) dictionary read on the path below the root.
- A query may be written as "HLAobjectRoot.A.B", "ObjectRoot.A.B" or "A.B" (the same for the interaction roots). The root itself answers to either spelling.
- .omt-only documents, whose names carry no root, are found the same way.
- A null name throws ArgumentNullException. An unknown name returns false.

TryResolveDataType search order:
1. DataTypes.TryGetDataType.
2. StandardDataTypes.Mim.TryGetDataType.
3. Only when Standard is Ieee1516_2025: the types the IEEE 1516-2025 MIM adds for FOMs to use (the unsigned integers, the handle types and the two standard reference types), which are not listed in StandardDataTypes.Mim.
4. Only when Standard is Hla13 or Unknown: StandardDataTypes.Hla13Primitives.TryGetDataType, after runs of whitespace are collapsed.
The result's Origin says which one matched.

NODES
public abstract class FomNode {
  string Name { get; }  string QualifiedName { get; }  string? Semantics { get; }  string? Notes { get; }
  override ToString();
  private protected ctor;
}

public sealed class FomObjectClass : FomNode {
  public FomObjectClass(string name, string? sharing = null, string? semantics = null, string? notes = null, IEnumerable<FomAttribute>? attributes = null);
  string? Sharing;
  FomReadOnlyList<FomAttribute> Attributes;            // declared only; copied from the constructor argument
  FomReadOnlyList<FomObjectClass> Children;
  FomObjectClass? Parent;
  int Depth;                                           // root = 0
  bool IsManagementObjectModel;                        // this class or an ancestor is Manager/HLAmanager directly under a root
  IReadOnlyList<EffectiveAttribute> EffectiveAttributes();   // cached; Count is O(1)
  bool TryGetAttribute(string name, [NotNullWhen(true)] out EffectiveAttribute? attribute);   // declared or inherited; O(1) after first use
  string GetRtiName(FomStandard standard);
}
GetRtiName returns "ObjectRoot.A.B" for Hla13 and "HLAobjectRoot.A.B" for every 1516 revision. It works for .omt-only names, and for the root itself it returns the bare root name. Unknown throws ArgumentException.

public sealed class EffectiveAttribute {
  FomObjectClass DeclaredBy; FomAttribute Attribute;   // inherited when !ReferenceEquals(DeclaredBy, the class asked)
}

public sealed class FomInteractionClass : FomNode
- ctor(string name, string? sharing = null, string? transportation = null, string? order = null, string? routingSpace = null, string? semantics = null, string? notes = null, IEnumerable<FomParameter>? parameters = null, IEnumerable<string>? dimensions = null)
- Raw: Sharing. Raw and typed pairs: Transportation/TransportationKind, Order/OrderKind.
- RoutingSpace; FomReadOnlyList<string> Dimensions; FomReadOnlyList<FomParameter> Parameters (both copied from the constructor arguments).
- The same tree members as FomObjectClass: Children, Parent, Depth, IsManagementObjectModel, GetRtiName(standard) (InteractionRoot./HLAinteractionRoot.).
- EffectiveParameters() -> IReadOnlyList<EffectiveParameter>.
- TryGetParameter(string, [NotNullWhen(true)] out EffectiveParameter?).

public sealed class EffectiveParameter { FomInteractionClass DeclaredBy; FomParameter Parameter; }

public sealed class FomAttribute : FomNode
- ctor(string name, string? dataType = null, string? updateType = null, string? updateCondition = null, string? ownership = null, string? sharing = null, string? transportation = null, string? order = null, string? routingSpace = null, string? cardinality = null, string? units = null, string? resolution = null, string? accuracy = null, string? accuracyCondition = null, string? semantics = null, string? notes = null, IEnumerable<string>? dimensions = null)
- Raw: DataType, UpdateType, UpdateCondition, Ownership, Sharing, Transportation, Order, RoutingSpace, Units, Resolution, Accuracy, AccuracyCondition; FomReadOnlyList<string> Dimensions.
- Typed: FomTransportationKind TransportationKind; FomOrderKind OrderKind; FomCardinality Cardinality (parsed from the cardinality argument; Cardinality.Text is the raw text).

public sealed class FomParameter : FomNode
- ctor(name, dataType, cardinality, units, resolution, accuracy, accuracyCondition, semantics, notes); everything after name optional.
- Raw fields, plus FomCardinality Cardinality.

A member, enumerator, field or alternative passed to two owners' constructors throws ArgumentException.

Table rows: get-only raw strings. Each constructor is (name, <own fields>, semantics = null, notes = null).
- FomDimension(DataType, UpperBound, Normalization, Value)
- FomRoutingSpace (Dimensions list, from a trailing IEnumerable<string>? dimensions = null argument)
- FomTransportation(Reliable)
- FomSynchronization(Capability, DataType)
- FomUpdateRate(Rate)
- FomSwitch(IsEnabled, ResignSwitch)
- FomTag(DataType)
- FomNote(Label, Text)

public sealed class FomTime {
  public FomTime(string? timeStampDataType = null, string? timeStampSemantics = null, string? lookaheadDataType = null, string? lookaheadSemantics = null);
  4 raw properties; bool IsEmpty;   // new FomTime() is the empty time
}

IDENTIFICATION
public sealed class ModelIdentification {
  string? Name, Type, Version, ModificationDate, SecurityClassification, ReleaseRestriction, Purpose, ApplicationDomain, Description, UseLimitation, Other, Glyph;
  IReadOnlyList<string> Keywords, PointsOfContact, UseHistory;
  IReadOnlyList<ModelReference> References;
  ModelIdentificationBuilder ToBuilder();
}
- The empty identification is new ModelIdentificationBuilder().Build().
- One flat text of the references is string.Join("; ", id.References).

public sealed class ModelReference {
  public ModelReference(string? type, string identification);
  string? Type; string Identification; override ToString();
}
- ToString() is pinned: Type and Identification joined with ": ", skipping a null or blank part. So new ModelReference(null, text).ToString() == text.

DATATYPES
public enum FomDataTypeKind { Basic = 0, Simple = 1, Enumerated = 2, Array = 3, FixedRecord = 4, VariantRecord = 5 }
public enum FomDataTypeOrigin { Document = 0, StandardMim = 1, Hla13Primitive = 2 }
public abstract class FomDataType : FomNode {
  abstract FomDataTypeKind Kind { get; }
  FomDataTypeOrigin Origin { get; }   // Document for anything parsed or built
}

Each datatype constructor takes name, its own fields, then semantics = null, notes = null, then its child list (if any) as a trailing optional IEnumerable<T>? argument, copied at construction.
- BasicDataType(name, size, interpretation, endian, encoding, ...)
  - Raw: Size, Interpretation, Endian, Encoding.
  - Typed: int? SizeInBits; Endianness Endianness; PrimitiveKind? PrimitiveKind. PrimitiveKind is set for catalogue entries only; the model does no name-based guessing.
- SimpleDataType(name, representation, units, resolution, accuracy, ...)
- EnumeratedDataType(name, representation, ..., enumerators = null): FomReadOnlyList<EnumeratorValue> Enumerators.
- EnumeratorValue(name, values, ...): raw Values (e.g. "1, 2"); IReadOnlyList<long> NumericValues, which is empty if any token fails to parse.
- ArrayDataType(name, dataType /*element*/, cardinality, encoding, ...): FomCardinality Cardinality; raw Encoding; FomEncodingKind EncodingKind.
- FixedRecordDataType(name, encoding, include, ..., fields = null): FomReadOnlyList<RecordField> Fields; raw Encoding only.
- RecordField(name, dataType, cardinality, units, resolution, accuracy, accuracyCondition, ...): FomCardinality Cardinality.
- VariantRecordDataType(name, discriminant, dataType /*discriminant type*/, encoding, ..., alternatives = null): FomReadOnlyList<VariantAlternative> Alternatives; raw Encoding only.
- VariantAlternative(name, enumerator, dataType, ...): raw Enumerator; IReadOnlyList<string> EnumeratorNames (split on ',', trimmed); bool IsOther (true when HLAother is listed).

public sealed class FomDataTypeTables {
  FomReadOnlyList<BasicDataType> BasicDataRepresentations; <SimpleDataType> SimpleDataTypes; <EnumeratedDataType> EnumeratedDataTypes;
  <ArrayDataType> ArrayDataTypes; <FixedRecordDataType> FixedRecordDataTypes; <VariantRecordDataType> VariantRecordDataTypes;
  bool IsEmpty;
  IReadOnlyList<FomDataType> AllDataTypes();   // table order, then declaration order; cached, so Count is the total
  bool TryGetDataType(string name, [NotNullWhen(true)] out FomDataType? dataType);   // ignores case; O(1)
}

TYPED VALUES (every enum has explicit values and a meaningful zero)
public readonly struct FomCardinality : IEquatable<FomCardinality>
- Members: FomCardinalityKind Kind; string? Text (the raw text); int? Minimum; int? Maximum (null = unbounded); static FomCardinality Parse(string? text); ==, !=; ToString() returns Text.
- Parse rules: null or blank -> Unspecified; "3" -> Fixed with Minimum == Maximum == 3; "Dynamic" -> Dynamic; "[1..10]" -> Range(1, 10); "0+", "1+" or "n+" -> Range(n, null); anything else, including multi-dimensional text -> Unrecognized, with Text kept.

public enum FomCardinalityKind { Unspecified = 0, Fixed = 1, Dynamic = 2, Range = 3, Unrecognized = 4 }
public enum FomEncodingKind { Unspecified = 0, HlaFixedArray = 1, HlaVariableArray = 2, Custom = 3 }   // arrays only; record encodings, if added, take the next values; the raw Encoding is kept for Custom
public enum FomOrderKind { Unspecified = 0, Receive = 1, TimeStamp = 2, Unrecognized = 3 }
public enum FomTransportationKind { Unspecified = 0, Reliable = 1, BestEffort = 2, Custom = 3 }   // HLAreliable/reliable, HLAbestEffort/best_effort; Custom = a named transportation listed in doc.Transportations
public enum Endianness { Unspecified = 0, Big = 1, Little = 2 }
public enum PrimitiveKind
FomStandard (Unknown = 0, Hla13 = 1, Ieee1516_2000 = 2, Ieee1516_2010 = 3, Ieee1516_2025 = 4) and DiagnosticSeverity (Info = 0, Warning = 1, Error = 2) are never renumbered, and neither is FomDiagnosticCategory.

STANDARD CATALOGUE (Lxn.Hla.Fom.Model)
public static class StandardDataTypes {
  static FomDataTypeTables Mim { get; }               // Origin = StandardMim; sealed model objects
  static FomDataTypeTables Hla13Primitives { get; }   // Origin = Hla13Primitive
  static bool IsNotApplicable(string? dataType);      // "NA", "N/A", ignoring case; "none" is not one of them
}
- Mim covers the basic types (with PrimitiveKind), the simple types, the enumerations (HLAboolean and the rest), the arrays with EncodingKind, and the records.
- Hla13Primitives holds the 1.3 spellings as BasicDataType entries. string and wstring have SizeInBits null.

public static class HlaWellKnownNames
- 8 constants.
- static string WithoutRoot(string qualifiedName). It accepts both root spellings and gives "" for a root.
```

## Building documents

```text
Principle: consumers create elements with public constructors, using named optional arguments (valid in C# 7.3). Each owner's constructor takes its child items (attributes, parameters, dimensions, enumerators, fields, alternatives) as trailing optional lists, so callers build children first. Class trees and the document tables are added only through FomDocumentBuilder, which links classes by the instances the caller already holds. No key type is needed.

Build() runs the same internal Seal as the loader. A built document is exactly the FomDocument type the parsers produce, with the same guarantees.

There are no `required` members, no `init` accessors and no public records. tests/CSharp73Consumer (net472, LangVersion 7.3) builds documents this way.

public sealed class FomDocumentBuilder {   // Lxn.Hla.Fom.Model
    public FomDocumentBuilder(FomStandard standard);                       // undefined value -> ArgumentOutOfRangeException; the only way to set the standard
    public string? SourcePath { get; set; }
    public string? SourceNamespace { get; set; }
    public ModelIdentification Identification { get; set; }               // default new ModelIdentificationBuilder().Build(); null -> ArgumentNullException
    public FomTime Time { get; set; }                                     // default new FomTime(); null -> ArgumentNullException

    // classes (members already passed to their constructors): add in any order
    public void AddObjectClass(FomObjectClass objectClass, FomObjectClass? parent = null);             // null = root; the parent may be added before or after
    public void AddInteractionClass(FomInteractionClass interactionClass, FomInteractionClass? parent = null);

    // datatypes (enumerators, fields and alternatives already passed to their constructors)
    public void AddDataType(FomDataType dataType);                        // goes to the table for its Kind

    // other tables
    public void AddDimension(FomDimension dimension);
    public void AddRoutingSpace(FomRoutingSpace routingSpace);
    public void AddTransportation(FomTransportation transportation);
    public void AddSynchronization(FomSynchronization synchronization);
    public void AddUpdateRate(FomUpdateRate updateRate);
    public void AddSwitch(FomSwitch value);
    public void AddTag(FomTag tag);
    public void AddNote(FomNote note);
    public void AddDiagnostic(FomDiagnostic diagnostic);                  // any category; kept in call order, before Build's own Structure diagnostics

    public FomDocument Build();
}

Documented rules:
- Programmer errors throw at the call:
  - ArgumentNullException for a null argument.
  - ArgumentException for:
    - a node already added to this builder, another builder or a document;
    - a member, enumerator, field or alternative passed to two owners' constructors (thrown by the second constructor).
  - InvalidOperationException for:
    - any call after Build(), including a second Build();
    - Build() when a parent named in AddObjectClass or AddInteractionClass was never added itself.
- Ordering:
  - Siblings and roots keep the order of their Add calls.
  - Members, enumerators, fields, alternatives and dimensions keep the order of the list passed to the constructor.
- Build() never throws for content:
  - A parent loop is broken at the closing edge and reported as Error FOM7002, Category Structure, the same rule Seal applies to parsed files.
  - Build() does not run the completeness check. Diagnostics kept from an earlier load, Completeness ones included, go back in through AddDiagnostic.
  - QualifiedName is not a constructor argument. It is always computed at Build, the way the parsers do it:
    - classes: Parent.QualifiedName + "." + Name, or Name for a root;
    - attributes and parameters: owner + "." + Name;
    - enumerators, fields and alternatives: type name + "." + Name;
    - everything else: Name.
  - Seal then computes counts and indexes and freezes the document.
- The builder is not thread-safe. The document it builds is.

public sealed class ModelIdentificationBuilder {
    public ModelIdentificationBuilder();
    public string? Name, Type, Version, ModificationDate, SecurityClassification, ReleaseRestriction, Purpose, ApplicationDomain, Description, UseLimitation, Other, Glyph { get; set; }
    public IList<string> Keywords { get; }  public IList<string> PointsOfContact { get; }  public IList<string> UseHistory { get; }
    public IList<ModelReference> References { get; }
    public ModelIdentification Build();
}
- ModelIdentification.ToBuilder() returns a builder pre-filled with a copy.
- new ModelReference(null, text).ToString() is the same text, so a reference known only as one text is kept as it is.

Copy-with: FomDocument.WithIdentification(ModelIdentification). There is no other edit of a sealed document.

Diagnostics: public FomDiagnostic(DiagnosticSeverity severity, FomDiagnosticCategory category, string message, ...) with the rest optional (see "Results, diagnostics and errors"). Category is required.

Inside the library:
- Parsers, mergers and FomCloner use `new FomX { ... }` object initialisers through internal setters and internal parameterless constructors.
- They add through FomReadOnlyList's internal methods.
- FomLoader.Finish calls the internal Seal().
- FomDocumentBuilder is a thin wrapper over the same internal mutation, plus a reference-equality set of added nodes, plus Seal().
```

## Results, diagnostics and errors

```text
ERROR POLICY
1. Content and I/O problems are never thrown; each becomes a FomDiagnostic on the document, and every library-raised diagnostic has a non-null Code. This covers:
   - unreadable or missing files, malformed XML or S-expressions;
   - an undetectable or mixed standard, or a wrong HLA 1.3 file mix;
   - a module that failed to parse;
   - merge conflicts, FED/OMT mismatches and mixed revisions;
   - datatypes used but defined nowhere;
   - class links dropped at Seal (cycles and classes listed twice), in parsed files or in the builder.
2. Programmer errors throw: ArgumentNullException, ArgumentException (empty array, null item, builder misuse, a child item given to two owners), ArgumentOutOfRangeException (undefined enum value) and InvalidOperationException (builder reused, or a parent that was never added).
3. The library has no throwing load. A caller that wants one throws its own exception when HasErrors is true.
4. Try lookups never throw for unknown names. There are no throwing Get* twins.

ONE LOAD, ONE DIAGNOSTICS LIST
- A load has three stages: parse each file, merge the files, check the finished document.
- Every issue found anywhere in one Load call goes into one list, FomLoadResult.Diagnostics (= Document.Diagnostics). Category records which stage found it.
- There are no separate issue reports and no merge result types. Completeness is a set of diagnostics.
- Order (deterministic): each file in input order (Reading, Content), then the merge (Hla13Merge or ModuleMerge), then the loader (Loader), then Completeness (most-used datatype first, then by name, ordinal), then Structure (from Seal).
- Callers filter by Category, Severity or Code.

public sealed class FomLoadResult {   // Lxn.Hla.Fom; internal ctor
  FomDocument Document { get; }                         // never null; on failure an empty sealed document holding the diagnostics
  IReadOnlyList<FomDiagnostic> Diagnostics { get; }     // = Document.Diagnostics: every issue from every stage, in the order above
  bool HasErrors { get; }                               // = Document.HasErrors
  bool IsEmpty { get; }                                 // = Document.IsEmpty (the "nothing was read" signal)
}
- A FOM is incomplete when Diagnostics.Any(d => d.Category == FomDiagnosticCategory.Completeness).

COMPLETENESS
- The loader runs the check internally on the finished document of an IEEE 1516 load. It does not run for HLA 1.3, Unknown or failed loads. There is no public method for it; FomDocumentBuilder.AddDiagnostic takes FOM8001 diagnostics kept from an earlier load.
- What the check covers:
  - References from attributes, parameters, array elements, record fields, variant discriminants and alternatives, and simple and enumerated representations.
  - Each reference is checked against the document, then the MIM catalogue (for IEEE 1516-2025 with the types TryResolveDataType adds), using the case rule.
- Each datatype used but defined nowhere is one diagnostic:
  - Severity Warning, Category Completeness, Code FOM8001 (DataTypeNotDefined).
  - Subject: the datatype name, as referenced.
  - RelatedElements: the qualified names of every element that uses it, complete; Count is the use count.
  - Message: e.g. "Datatype 'Metres' is used by 2 elements but defined nowhere."
  - No SourceFile, Line or Snippet: the issue has no single place in a file.
- Warning, not Error: loading one module alone is legitimate. HasErrors is unaffected.

MERGES
- There are no merge result types. Which merge ran follows from the inputs.

Merge issues are diagnostics:
- Module conflict: always Warning FOM5001 (strict mode is deferred). Category ModuleMerge. Subject: the element's qualified name. RelatedElements: the labels of the modules involved, in load order. Message: the detail, with no wording contract.
- Mixed IEEE 1516 revisions: Warning FOM5002, Category ModuleMerge. Subject null; RelatedElements: the module labels.
- FED/OMT mismatch: one Warning FOM4001 per unmatched element, Category Hla13Merge. Subject: the unmatched element's qualified name. SourceFile: the file that declares it. RelatedElements: the file it is missing from. Real items only. Two classes paired by their name alone are one Warning FOM4003 (Info in the management object model).
- A module label is the module's file path.
- The element kind of a conflict (class, attribute, datatype, ...) is not a separate field; Subject and the message identify the element.

FomLoadResult has no Summary and no public setter. FomLoadResult.Document is the one document.

DIAGNOSTICS (Lxn.Hla.Fom.Model)
public enum FomDiagnosticCategory {   // which stage found the issue; values never renumbered
  Reading = 0,        // files, encoding, format detection (FOM1xxx)
  Content = 1,        // problems inside one file's content (FOM2xxx, FOM3xxx)
  Hla13Merge = 2,     // FED+OMT pair (FOM4xxx)
  ModuleMerge = 3,    // IEEE 1516 modules (FOM5xxx)
  Loader = 4,         // wrong file mix, mixed standards (FOM6xxx)
  Structure = 5,      // class links dropped at Seal (cycles, classes listed twice) or in the builder (FOM7xxx)
  Completeness = 6    // datatypes used but not defined (FOM8xxx); values follow the code ranges
}
- Each library code range belongs to one category. Category is still a field, so callers filter without parsing codes. Diagnostics describe problems in a FOM; the public constructor exists to rebuild library diagnostics.

public sealed class FomDiagnostic {   // immutable
  public FomDiagnostic(DiagnosticSeverity severity, FomDiagnosticCategory category, string message, string? code = null, int? line = null, int? column = null, string? path = null, string? sourceFile = null, DiagnosticSnippet? snippet = null, string? subject = null, IReadOnlyList<string>? relatedElements = null);
  DiagnosticSeverity Severity { get; }
  FomDiagnosticCategory Category { get; }
  string Message { get; }      // without a file name (see SourceFile)
  string? Code { get; }        // "FOM1234"; set on every library diagnostic, null only on ones made outside the library
  int? Line { get; }           // the line of the offending clause or element itself
  int? Column { get; }         // 1-based, where the problem starts on that line
  string? Path { get; }        // location inside the document only
  string? SourceFile { get; }  // file path; null when the issue has no single file
  DiagnosticSnippet? Snippet { get; }   // source lines around the problem, offending span marked; warnings and errors with a place in a file only
  string? Subject { get; }     // the element or datatype name the issue is about
  IReadOnlyList<string> RelatedElements { get; }   // other elements involved; empty when none, never null
  override string ToString();  // e.g. "rpr.xml(12): Error FOM1013: ..."; for debugging, no wording contract
}
- The constructor copies relatedElements. A null message throws ArgumentNullException; an undefined severity or category throws ArgumentOutOfRangeException.

public sealed class DiagnosticSnippet {   // Lxn.Hla.Fom.Model: a snapshot per issue
  public DiagnosticSnippet(int firstLineNumber, IReadOnlyList<string> lines, int markLine, int markColumn, int markLength);
  int FirstLineNumber { get; }          // line number of Lines[0]
  IReadOnlyList<string> Lines { get; }  // up to 2 lines before, the problem line, up to 2 after; each cut to 160 characters
  int MarkLine { get; }  int MarkColumn { get; }  int MarkLength { get; }   // the offending span
}
- Filled by the parsers (they are the only ones that still know positions) for warnings and errors that have a place in a file.
- None for Info, or for Hla13Merge, ModuleMerge, Completeness or Loader diagnostics; their Subject and RelatedElements name each side.
- Data only: the caller formats it.
- Parsers report the line and column of the offending clause or element itself.

public static class FomDiagnosticCodes   // compare FomDiagnostic.Code against these names
- FomDiagnostic.Code is a string. The codes and ranges below are documented and stable: never reused or renumbered after 0.1.0.
- Ranges, each with its category:
  - FOM1xxx: reading, format, encoding (Reading).
  - FOM2xxx: IEEE 1516 XML content (Content).
  - FOM3xxx: HLA 1.3 content, FED and OMT (Content).
  - FOM4xxx: FED+OMT merge (Hla13Merge).
  - FOM5xxx: module merge (ModuleMerge).
  - FOM6xxx: loader composition (Loader).
  - FOM7xxx: seal and builder invariants (Structure).
  - FOM8xxx: completeness (Completeness).
- Examples: FileNotFound = "FOM1001" (with FileAccessDenied FOM1002, FileInUse FOM1003, FileTooLarge FOM1004, NoFilePath FOM1005 and FileUnreadable FOM1006: one code per file problem, so a caller can tell a missing file from a locked one), StandardNotDetected = "FOM1007", EncodingFallback = "FOM1010", MalformedXml = "FOM1013" (with XmlRootMissing FOM1014: files nothing is read from are Reading diagnostics), MalformedSExpression = "FOM3001", PairMismatch = "FOM4001" (one per unmatched element), ModuleMergeConflict = "FOM5001", MixedRevisions = "FOM5002", StandardsMixed = "FOM6001", Hla13FileMix = "FOM6002", ClassCycle = "FOM7002", DataTypeNotDefined = "FOM8001". FOM5003 is not used while strict merging is deferred.
```

## Public surface

Two public namespaces: Lxn.Hla.Fom and Lxn.Hla.Fom.Model.

- Lxn.Hla.Fom.FomLoader: static entry point; Load(params string[]), Load(IReadOnlyList&lt;string&gt;) and Load(Stream, string), plus SupportedFormats and DetectStandard(path)
- Lxn.Hla.Fom.FomLoadResult: Document, Diagnostics (one list for every stage), HasErrors, IsEmpty
- Lxn.Hla.Fom.FomFileFormat: read-only Standard, Extensions (IReadOnlyList&lt;string&gt;), HasExtension; internal ctor
- Lxn.Hla.Fom.Model.FomDocument: immutable document; lookups, walks, AttributeCount and ParameterCount, resolution, WithIdentification
- Lxn.Hla.Fom.Model.FomDocumentBuilder: builds documents outside the parsers; one AddObjectClass/AddInteractionClass with an optional parent, linked by instance; C# 7.3
- Lxn.Hla.Fom.Model.FomReadOnlyList&lt;T&gt;: ReadOnlyCollection&lt;T&gt; subclass used for every model list
- Lxn.Hla.Fom.Model.FomNode: abstract base with Name, QualifiedName, Semantics, Notes
- Lxn.Hla.Fom.Model.FomObjectClass / FomInteractionClass: class trees with Depth, effective members, Try lookups, GetRtiName, IsManagementObjectModel; members passed to the constructor
- Lxn.Hla.Fom.Model.FomAttribute / FomParameter: members, raw fields plus OrderKind, TransportationKind (attributes) and Cardinality
- Lxn.Hla.Fom.Model.EffectiveAttribute / EffectiveParameter: sealed classes holding DeclaredBy and the member
- Lxn.Hla.Fom.Model.FomDimension, FomRoutingSpace, FomTransportation, FomSynchronization, FomUpdateRate, FomSwitch, FomTag, FomNote, FomTime: table rows with public constructors
- Lxn.Hla.Fom.Model.ModelIdentification / ModelIdentificationBuilder / ModelReference: identification, its builder and structured references (ModelReference.ToString() pinned)
- Lxn.Hla.Fom.Model.FomDataType, FomDataTypeKind, FomDataTypeOrigin: common datatype base
- Lxn.Hla.Fom.Model.BasicDataType, SimpleDataType, EnumeratedDataType, EnumeratorValue, ArrayDataType, FixedRecordDataType, RecordField, VariantRecordDataType, VariantAlternative: datatypes and their members; child lists passed to the constructor
- Lxn.Hla.Fom.Model.FomDataTypeTables: the six tables, IsEmpty, AllDataTypes(), TryGetDataType
- Lxn.Hla.Fom.Model.FomCardinality (readonly struct, with Text, Minimum, Maximum) and FomCardinalityKind: the one Cardinality property
- Lxn.Hla.Fom.Model.FomEncodingKind (arrays only), FomOrderKind, FomTransportationKind: typed readings of raw tokens
- Lxn.Hla.Fom.Model.Endianness, PrimitiveKind: byte order and meaning of a basic type
- Lxn.Hla.Fom.Model.FomStandard, DiagnosticSeverity: the HLA standard of a document and the severity of a diagnostic; stable integer values
- Lxn.Hla.Fom.Model.FomDiagnostic: immutable, with Category, Code, SourceFile, Column, Snippet, Subject and RelatedElements; public constructor
- Lxn.Hla.Fom.Model.FomDiagnosticCategory: Reading, Content, Hla13Merge, ModuleMerge, Completeness, Loader, Structure; stable integer values
- Lxn.Hla.Fom.Model.FomDiagnosticCodes: every diagnostic code as a constant
- Lxn.Hla.Fom.Model.DiagnosticSnippet: the source lines around one diagnostic
- Lxn.Hla.Fom.Model.StandardDataTypes: Mim and Hla13Primitives as FomDataTypeTables, plus IsNotApplicable
- Lxn.Hla.Fom.Model.HlaWellKnownNames: 8 constants plus WithoutRoot

## Deferred until an app needs it

Rule: leave out what has no clear need, merge duplicates, and drop members derivable in one line. Each item below can come back later without breaking callers.

| Item | Use instead | How it comes back |
|---|---|---|
| FomLoadOptions, FomModuleMergeStrictness, FOM5003 StrictMergeViolation | Merges are always lenient; conflicts are Warning FOM5001 | New overload Load(IReadOnlyList&lt;string&gt;, FomLoadOptions) with options required, after an RTI join test |
| FomSource (several files from streams) | Load(Stream, string) for one file, or files on disk | New Load overload |
| LoadOrThrow and FomLoadException | if (result.HasErrors) throw ... in the caller | New method and exception type |
| Hla13MergeResult, FomModuleMergeResult, FomLoadResult.Hla13Merge / ModuleMerge | Hla13Merge and ModuleMerge diagnostics | New nullable properties and types |
| FomLoadResult.CompletenessChecked, IsComplete | Diagnostics.Any(d => d.Category == FomDiagnosticCategory.Completeness) | New properties |
| FomDocument.CheckCompleteness() | The loader's FOM8001 diagnostics | New method |
| FomCardinality.FixedCount | Maximum (Minimum == Maximum for Fixed) | New property |
| SharingKind, OwnershipKind, UpdateTypeKind and their enums | Raw Sharing, Ownership, UpdateType | New properties and enums |
| EncodingKind on FixedRecordDataType and VariantRecordDataType; record values of FomEncodingKind | Raw Encoding | New properties; new FomEncodingKind values after Custom |
| FomDocument.ObjectClassCount, InteractionClassCount, DataTypeCount, DimensionCount; FomDataTypeTables.TotalCount | AllObjectClasses().Count, AllInteractionClasses().Count, DataTypes.AllDataTypes().Count, Dimensions.Count | New properties |
| QualifiedNameWithoutRoot | HlaWellKnownNames.WithoutRoot(cls.QualifiedName) | New property |
| Ancestors() | Walk Parent until null | New method |
| EffectiveAttribute/EffectiveParameter.IsInherited and Deconstruct | !ReferenceEquals(m.DeclaredBy, cls); read DeclaredBy and the member | New property and method |
| ModelIdentification.Reference | string.Join("; ", References) | New property |
| FomTime.Empty, ModelIdentification.Empty | new FomTime(), new ModelIdentificationBuilder().Build() | New static properties |
| HlaWellKnownNames.IsObjectRoot, IsInteractionRoot | Compare with the constants, or WithoutRoot(name) == "" | New methods |
| Builder member adds (AddAttribute, AddAttributeDimension, AddParameter, AddInteractionDimension, AddEnumerator, AddField, AddAlternative, AddRoutingSpaceDimension) | Child lists passed to the owner's constructor | New builder methods |
| Builder SetParent and the two-overload AddObjectClass/AddInteractionClass | One Add with an optional parent, added in any order | New methods |
| qualifiedName constructor parameter | Computed at Build/Seal | New constructor overloads |
| FomDocumentBuilder.Standard setter | The constructor argument | New property |
| FomFileKind, DetectFileKind, FomFileFormat.Kind | FomFileFormat.HasExtension, then DetectStandard | New enum, method and property |
| More public namespaces | Lxn.Hla.Fom and Lxn.Hla.Fom.Model | New public types can go in either namespace |

Cardinality is one FomCardinality property, not a raw string beside a parsed one, because changing a property type later would be breaking.

## Guideline notes

- Progressive disclosure. Reading files starts at FomLoader.Load; making a document without files starts at FomDocumentBuilder. The builder and file detection are lower layers, reached only when needed. The library has exactly two public namespaces, Lxn.Hla.Fom and Lxn.Hla.Fom.Model.
- A small surface. A member is public only when callers need it and it is not derivable in one line from another member. Everything left out is listed under "Deferred until an app needs it" with its non-breaking way back.
- One way to do each thing. Effective members, completeness, lookups and RTI names each have exactly one home, on the document or the class instance. Issues have one home too: the load's Diagnostics list, filtered by Category, rather than a diagnostic list plus separate conflict, mismatch and missing-datatype reports or merge statistics. Children have one way in: the owner's constructor. Parsers, mergers, FomInheritance, FomCompleteness and the S-expression reader are internal.
- Immutability is enforced at the public boundary and by one internal Seal() at each publication point. Before that, parsers, mergers and the cloner fill the model through internal setters, internal parameterless constructors and FomReadOnlyList's internal Add.
- Read-only collection properties are ReadOnlyCollection&lt;T&gt;-based (FomReadOnlyList&lt;T&gt;), never List&lt;T&gt; or arrays, as FDG and CA1002 recommend. Builders expose IList&lt;T&gt; because they are mutable by design.
- Immutable outputs with copy-with (WithIdentification, ToBuilder and Build) for the one edit a sealed document allows, following the immutable-collections builder pattern. Thread safety is documented on FomDocument: lookup indexes are built at Seal, lazy caches are published with Interlocked/LazyInitializer, and builders are not thread-safe.
- Exceptions only for usage errors; content problems are diagnostics. Lookups use the Try pattern with [NotNullWhen(true)], supplied at build time by PolySharp. The library has no throwing load; a caller that wants one throws its own exception from HasErrors in one line.
- Work that walks or allocates on first use is a method: AllObjectClasses(), EffectiveAttributes(), AllDataTypes(). Values computed at Seal are properties: AttributeCount, ParameterCount, HasErrors, IsEmpty, Depth.
- Naming: raw FOM text keeps its existing property name and the string type. Its typed companion sits next to it in IntelliSense: &lt;Raw&gt;Kind for enums (OrderKind), or a name carrying the meaning or unit for values (SizeInBits, NumericValues, EnumeratorNames). Cardinality is the one exception: a single FomCardinality Cardinality property whose Text keeps the raw text. Counts end in Count, Booleans read as Is or Has, and abbreviations are avoided (IsManagementObjectModel, not IsMom). The fallback enum member is Unrecognized, not Other, so it cannot be confused with HLAother.
- Enums have explicit values and a meaningful zero (CA1008). Persisted enums (FomStandard, DiagnosticSeverity, FomDiagnosticCategory) and diagnostic codes are never renumbered or reused. FomStandard.Ieee1516_* keeps its names (CA1707 is suppressed), because callers may store them.
- C# 7.3 usability everywhere a consumer constructs or sets something: public constructors with named optional arguments (child lists last), plain setters on builders, no required or init members, and no records. Out-parameter Try methods work in C# 7.3. tests/CSharp73Consumer must compile every construction path.
- Optional parameters on public constructors are a deliberate trade-off. They keep one type per element, with no mirror Data classes. Adding a parameter later breaks binary compatibility, which is acceptable under 0.x; freeze the parameter lists at 1.0.
- Determinism is part of the contract: declaration order in every list, pre-order walks, diagnostics in input-file order, then merge, then loader, then Completeness (by use count, then name), then Structure. The same inputs always give the same output, so two loads can be compared.
- Lightness: no UI text and no XML writer. netstandard2.0 with BCL types only; PolySharp is build-only.

## Case rule, strict merging and catalogue

- Case: class and member lookups are ordinal; datatype lookups ignore case, as documented on each method. The module merge also joins datatype definitions ignoring case. This has not been confirmed by joining an RTI.
- Strict merging: deferred until the rule RTIs apply is confirmed by a join test. Until then every module conflict is a Warning (FOM5001), and a caller that wants conflicts to fail filters the diagnostics by that code. Strict mode would come back as a new overload `Load(IReadOnlyList<string>, FomLoadOptions)` with options required, which is non-breaking.
- Diagnostic codes: from 0.1.0 on, codes are frozen and never reused.
- Catalogue: all 53 MIM types were checked against a public IEEE 1516-2010 HLAstandardMIM.xml (size, endianness, representation, enumerators and values, element type, cardinality, encoding, record fields). That revision is the reference.
