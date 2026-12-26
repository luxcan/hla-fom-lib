# hla-fom-lib

Small, dependency-free .NET libraries for HLA Federation Object Models (FOMs).

I created this shared library after realising that several of the HLA applications I develop needed the same FOM code. Instead of copying it into each one, I moved it here so they can all share it. These apps use it:

- [HLA FOM Reader](https://github.com/luxcan/hla-fom-reader), to explore and compare FOMs;
- [HLA Message Validator](https://github.com/luxcan/hla-message-validator), to validate HLA messages against a FOM and highlight the errors;
- [HLA Broker Translation Test Kit](https://github.com/luxcan/hla-broker-translation-test-kit), to test broker translation between federations.

| Package | What it does |
|---|---|
| `Lxn.Hla.Fom` | Reads FOM files into one model: HLA 1.3 `.fed` + `.omt`, IEEE 1516 XML (2000, 2010 and 2025, see [Support](#support)), FOM module merging, standard datatypes |
| `Lxn.Hla.Fom.Wire` | Lays out, decodes and builds attribute and parameter values as bytes, for a loaded FOM: type layouts, a decoder that reports malformed data, a value builder, field paths |

Status: 0.1.0 is the first release. Until 1.0, a new minor version may change the API; a patch version only fixes bugs.

Documentation:

- `Lxn.Hla.Fom`: [API reference](https://github.com/luxcan/hla-fom-lib/blob/main/docs/api-reference.md) (every type and member) and [design](https://github.com/luxcan/hla-fom-lib/blob/main/docs/api-design.md) (why it looks this way, with examples);
- `Lxn.Hla.Fom.Wire`: [API reference](https://github.com/luxcan/hla-fom-lib/blob/main/docs/wire-reference.md) and [design](https://github.com/luxcan/hla-fom-lib/blob/main/docs/wire-design.md) (the encoding rules, with examples).

## Support

| Area | What is supported |
|---|---|
| Target framework | `netstandard2.0`: .NET Framework 4.7.2+ and .NET 6+ |
| HLA 1.3 | `.fed`, `.omt` and `.omd` files, and a FED with its OMT |
| IEEE 1516-2010 (HLA Evolved) | FDD files and FOM modules, with the standard MIM datatypes built in |
| IEEE 1516-2000 | The same tables, `<switches>` and the identification on the root element included. The built-in standard datatypes are those of 2010 |
| IEEE 1516-2025 | The tables it shares with 2010. Reference datatypes are read as simple types. The datatypes its MIM adds for FOMs are built in: the unsigned integers, the handle types and two reference types. A table that is not read is reported as `FOM2006`. `Lxn.Hla.Fom.Wire` lays out the unsigned integers and handle types where a member or datatype refers to them, but does not list them or find them by name. It does not lay out reference datatypes over a handle type, such as the two standard ones, or a record with `Include` |
| Runtime dependencies | None (`Lxn.Hla.Fom.Wire` depends only on `Lxn.Hla.Fom`) |

## Usage

```csharp
using System;
using System.Collections.Generic;
using Lxn.Hla.Fom;
using Lxn.Hla.Fom.Model;

FomLoadResult result = FomLoader.Load("harbour.xml", "tugs.xml");   // IEEE 1516 modules in order; or a .fed, an .omt, or both
if (result.HasErrors) {
    // Content problems are diagnostics, never exceptions; throw your own if you want one.
}

FomDocument fom = result.Document;
if (fom.TryGetObjectClass("HLAobjectRoot.Vessel.Tug", out var tug)) {   // "ObjectRoot." or no root works too
    foreach (EffectiveAttribute member in tug.EffectiveAttributes()) {   // inherited first
        // Looks in the document, then in the standard datatypes.
        string kind = fom.TryResolveDataType(member.Attribute.DataType ?? "", out var dataType) ? dataType.Kind.ToString() : "unknown datatype";
        Console.WriteLine(member.Attribute.Name + ": " + kind);
    }
}
```

- **Two namespaces.** `Lxn.Hla.Fom` holds the loader and its result; `Lxn.Hla.Fom.Model` holds the model, the diagnostics, the builders and the standard datatypes.
- **One diagnostics list.** Every issue a load finds is a `FomDiagnostic` in `result.Diagnostics`, with a `Category` for the stage that found it and a stable `Code` (such as `FOM1001`). Issues include unreadable or malformed files, merge conflicts, FED/OMT mismatches, datatypes used but defined nowhere, and class links dropped because they form a cycle or list a class twice. Only programmer errors throw: a null or empty file list, a null argument, builder misuse.
- **Immutable and thread-safe.** A document from `Load`, `FomDocumentBuilder.Build()` or `WithIdentification` never changes again, so any number of threads may read it at once. Lookup indexes and counts are built once, as the last step of a load or `Build()`. Effective members are cached on first use; two threads asking at once at worst repeat the work. Builders are not thread-safe.
- **Deterministic.** Every list keeps declaration order, class walks are pre-order, and the same files always give the same document and the same diagnostics in the same order. That order is: each file's own, the merge's, the loader's, missing datatypes, then dropped class links.
- **Case rule.** Class and member lookups are ordinal; datatype lookups ignore case.
- **Streams.** `FomLoader.Load(stream, "name.xml")` reads one file from a stream (generated text, a file in memory) exactly as from disk; the name stands in for the path.
- **Diagnostic codes.** Compare `FomDiagnostic.Code` against the `FomDiagnosticCodes` constants (for example `FomDiagnosticCodes.ModuleMergeConflict`) rather than literals.
- **Code pages on .NET.** XML declared as `windows-1252` (or another code page) is read exactly only when the app has registered the code pages once at startup: `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` (the provider ships with .NET; .NET Framework has the code pages built in). Without it such a file is read as Latin-1 with a FOM1012 warning. XML that is not valid UTF-8 and declares no encoding is read as Latin-1 with a FOM1010 note.
- **Building documents.** For documents stored elsewhere, create each element with its public constructor (child lists go to the owner's constructor) and add them to a `FomDocumentBuilder`; `Build()` seals the document exactly as a load does.
- **C# 7.3.** Everything a consumer constructs or sets works from C# 7.3 on .NET Framework: constructors with named optional arguments and plain setters, no `init` or `required` members, no records. `tests/CSharp73Consumer` loads, queries and builds documents and values at that language version.

## Wire

`Lxn.Hla.Fom.Wire` lays out, decodes and builds attribute and parameter values for a loaded document, following the IEEE 1516.2 encoding rules plus the HLA 1.3 and RPR conventions.

```csharp
using Lxn.Hla.Fom.Wire;   // goes with the using lines above; the rest can follow the first sample

FomDocument rpr = FomLoader.Load("rpr.xml").Document;   // RPR FOM 2.0
WireModel wire = WireModel.Create(rpr);   // every datatype and member resolved once; problems are wire.Findings, never exceptions
if (rpr.TryGetObjectClass("BaseEntity", out var entity)
    && entity.TryGetAttribute("Spatial", out var spatial)
    && wire.TryGetMemberType(spatial.Attribute, out var type)) {
    WireChoices choices = WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW");
    if (type.TryResolvePath("Spatial", "Spatial.WorldLocation.X", choices, out var location, out var error)) {
        Console.WriteLine(location.Offset + " " + location.Type.FixedSize + " " + location.Type.Boundary);   // 8 8 8
    }

    var builder = new WireValueBuilder(type, "Spatial", choices);
    if (!builder.TrySet("Spatial.WorldLocation.X", -2500000.0, out error)) {   // also TrySetText, TrySetEnumerator, TrySetBytes
        Console.WriteLine(error);
    }

    var findings = new List<WireFinding>();
    byte[] octets = builder.ToBytes(findings);   // fields never set are zero, with an Info finding each

    WireDecodeResult decoded = WireDecoder.Decode(type, octets, 0, octets.Length, "Spatial");   // never throws on bad octets
    foreach (WireFinding finding in decoded.Findings) {
        Console.WriteLine(finding);   // e.g. WIRE2001 Error @56+4 Spatial.VelocityVector.ZVelocity: ...
    }
}
```

- **Layout is public.** Every `WireType` has `FixedSize`, `MinimumSize`, `Boundary`, a name-blind `Signature` and the `Assumptions` its layout rests on; records give field offsets, arrays the first element's offset and stride, variants each alternative's payload offset.
- **Findings, not exceptions.** Model problems, decode problems, bad paths and builder errors are all a `WireFinding` with a stable `WIRE` code, a severity, and where known an offset, a length and a field path. Only programmer errors throw.
- **Never guessed.** A layout Wire has no rule or named convention for is a `WireUnresolvedType`, decoded as opaque octets. Rules that rest on the agreement of open implementations rather than on the standard's text are marked unverified in the code and in [docs/wire-design.md](https://github.com/luxcan/hla-fom-lib/blob/main/docs/wire-design.md).
- **Thread-safe and deterministic.** A `WireModel` and everything it hands out is immutable, so any number of threads may read it and decode at once; `WireDecoder` is stateless; `WireValueBuilder` is one per value. The same document gives the same types, signatures and findings in the same order, and the same octets the same decode.

### RPR FOM support

Wire lays out the datatypes of RPR FOM 1.0 (HLA 1.3) and RPR FOM 2.0 (HLA 1.3 and IEEE 1516 forms) except those in this table. An attribute or parameter that uses one of the listed datatypes still decodes up to that datatype, and the rest is returned as opaque octets.

| RPR FOM | Not laid out | Why |
|---|---|---|
| 1.0 | `GridValueType0Struct`, `GridValueType1Struct` | Nothing in the FOM links the list of values to its count |
| 1.0 | `IrregularGridAxisStruct` | Its count is a field of the record that holds it |
| 1.0 | `GridAxisStruct`, `GridDataStruct` | Fields stand before the conditional ones |
| 1.0 | `EnvironmentRecVariant`, and so each record in `EnvironmentRecordList` | The field that selects the alternative is in the parent record |
| 1.0 and 2.0 | HLA 1.3 `string`, except in the RPR object ID and user-defined tag types | No known encoding |
| 2.0 | `SphericalHarmonicAntennaStruct`, and antenna patterns that use it | Its count is a formula in a note |

Three things to know about RPR FOM 1.0:

- The number of coefficients in its `SphericalHarmonicAntennaStruct` comes from DIS and RPR FOM 2.0, because RPR FOM 1.0 does not state it.
- `ModulationParameters` is an empty list when the radio has no modulation record.
- A list that reads to the end of the value ignores a count beside it unless the FOM links the two, as in `GridValueType2Struct`.

The conventions behind this are in [docs/wire-design.md](https://github.com/luxcan/hla-fom-lib/blob/main/docs/wire-design.md).

## Install

The packages are on [GitHub Packages](https://github.com/luxcan?tab=packages&repo_name=hla-fom-lib), where restoring needs a GitHub personal access token (classic) with the `read:packages` scope, even for a public package. You can create one on GitHub under Settings > Developer settings > Personal access tokens.

Set the environment variable `GITHUB_PACKAGES_TOKEN` to your token, so that it is never written into a file. Then add this `nuget.config` next to your solution, with your GitHub user name in place of `YOUR_GITHUB_USER`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="luxcan" value="https://nuget.pkg.github.com/luxcan/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="luxcan">
      <package pattern="Lxn.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
  <packageSourceCredentials>
    <luxcan>
      <add key="Username" value="YOUR_GITHUB_USER" />
      <add key="ClearTextPassword" value="%GITHUB_PACKAGES_TOKEN%" />
    </luxcan>
  </packageSourceCredentials>
</configuration>
```

Then, in your project's folder, add the package you need. `Lxn.Hla.Fom.Wire` brings in `Lxn.Hla.Fom`, so one of the two is enough:

```
dotnet add package Lxn.Hla.Fom
dotnet add package Lxn.Hla.Fom.Wire
```

## Build

The build needs the .NET 10 SDK.

```
dotnet build
dotnet test
```

`Lxn.Hla.Fom.Tests` and `Lxn.Hla.Fom.Wire.Tests` run on both .NET Framework 4.7.2 and .NET 10, and `CSharp73Consumer` (C# 7.3, both packages) on .NET Framework 4.7.2, so the tests need Windows.

## Third-party material

Reprinted with permission from SISO Inc.

This line covers the names and type definitions of the RPR FOM (SISO-STD-001.1) and its guidance document (SISO-STD-001) used in the tests, the documentation and the conventions of `Lxn.Hla.Fom.Wire`.

Reprinted with permission from IEEE 1516.1(TM)-2010

This line covers the datatypes of the IEEE 1516-2010 standard MIM in the built-in catalogue of `Lxn.Hla.Fom` (`StandardDataTypes`).

Reprinted with permission from IEEE 1516.2(TM)-2025

This line covers the datatypes the IEEE 1516-2025 standard MIM adds, which `Lxn.Hla.Fom` knows for documents of that edition.

This project is not affiliated with, or endorsed by, SISO or IEEE.

## Licence

[MIT](https://github.com/luxcan/hla-fom-lib/blob/main/LICENSE)
