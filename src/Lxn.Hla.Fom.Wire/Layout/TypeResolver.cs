using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Turns the datatypes of one document into wire types, once each, and collects the model
/// findings. Used only inside <see cref="WireModel.Create"/>; not thread-safe.
/// </summary>
/// <remarks>
/// <para>
/// Each datatype is resolved once and cached by reference. A reference by name follows
/// <see cref="FomDocument.TryResolveDataType"/>. A cycle is reported once, on the datatype the
/// cycle comes back to (WIRE1003). Nesting is the length of the longest reference chain below a
/// type, the type itself included; deeper than <see cref="MaxNesting"/> is WIRE1004, so the walk
/// never recurses deeper than that whatever the FOM says.
/// </para>
/// <para>
/// A type whose representation cannot be laid out is unresolved for the same reason, with the
/// same message, and raises no finding of its own: the finding belongs to the type that caused it.
/// An array, record or variant instead keeps an unresolved element, field or payload as a part, so
/// it stays laid out with <see cref="WireType.IsResolved"/> false; only a problem with the aggregate
/// itself (its encoding, cardinality, discriminant, tail rule or size) makes it unresolved.
/// </para>
/// </remarks>
internal sealed partial class TypeResolver {
    /// <summary>The deepest nesting laid out (docs/wire-design.md, "Resolution", Guards).</summary>
    public const int MaxNesting = 32;

    /// <summary>
    /// Stands for "this reference chain is too deep from where it was entered". Never cached below
    /// the type the walk started from, because a type deeper in the chain may fit on its own.
    /// </summary>
    private static readonly WireUnresolvedType TooDeep =
        new("", null, WireFindingKind.UnsupportedConstruct, "The reference chain is too deep.");

    private readonly FomDocument _document;
    private readonly Dictionary<FomDataType, WireType> _resolved = new();
    private readonly Dictionary<WireType, int> _nesting = new();
    private readonly Dictionary<string, WireUnresolvedType> _undefined = new(NameComparison.Comparer);
    private readonly Dictionary<FomDataType, List<FomDataType>> _references = new();
    private readonly HashSet<FomDataType> _usedByDocument = new();
    private readonly List<FomDataType> _stack = new();
    private readonly HashSet<string> _reportedCycles = new();

    /// <summary>Each finding with the datatype it is about; null for a member finding.</summary>
    private readonly List<(FomDataType? Owner, WireFinding Finding)> _findings = new();

    public TypeResolver(FomDocument document) {
        _document = document;
    }

    /// <summary>
    /// The wire type of <paramref name="dataType"/>. Never throws on content: anything that cannot be
    /// laid out is a <see cref="WireUnresolvedType"/>.
    /// </summary>
    public WireType Resolve(FomDataType dataType) => ResolveAt(dataType, depth: 1);

    /// <summary>
    /// Marks <paramref name="dataType"/> and every datatype reachable from it as used by the
    /// document, so the findings about them are kept. Called for each document datatype and for the
    /// datatype of each member, once they are resolved.
    /// </summary>
    public void MarkUsed(FomDataType dataType) {
        var pending = new Stack<FomDataType>();
        pending.Push(dataType);
        while (pending.Count > 0) {
            var next = pending.Pop();
            if (_usedByDocument.Add(next) && _references.TryGetValue(next, out var referenced)) {
                foreach (var reference in referenced) {
                    pending.Push(reference);
                }
            }
        }
    }

    /// <summary>
    /// The findings raised so far: those about datatypes ordered by <paramref name="orderOf"/> of the
    /// datatype each is about (types it does not know last), then the member findings; within each,
    /// in the order they were raised. A finding about a catalogue type (MIM or HLA 1.3 primitive) is
    /// kept only when it was marked used (<see cref="MarkUsed"/>), so an unused catalogue entry such
    /// as the 1.3 <c>string</c> raises nothing.
    /// </summary>
    public List<WireFinding> Findings(Func<FomDataType, int> orderOf) =>
        _findings
            .Where(entry => entry.Owner is null || entry.Owner.Origin == FomDataTypeOrigin.Document || _usedByDocument.Contains(entry.Owner))
            .OrderBy(entry => entry.Owner is null ? 1 : 0)
            .ThenBy(entry => entry.Owner is null ? 0 : orderOf(entry.Owner))
            .Select(entry => entry.Finding)
            .ToList();

    private WireType ResolveAt(FomDataType dataType, int depth) {
        if (_stack.Count > 0) {
            AddReference(_stack[_stack.Count - 1], dataType);
        }

        if (_resolved.TryGetValue(dataType, out var done)) {
            return depth - 1 + _nesting[done] > MaxNesting ? TooDeep : done;
        }

        var cycleStart = _stack.IndexOf(dataType);
        if (cycleStart >= 0) {
            return Cycle(dataType, cycleStart);
        }

        if (depth > MaxNesting) {
            return TooDeep;
        }

        _stack.Add(dataType);
        var (result, nesting) = Build(dataType, depth);
        _stack.RemoveAt(_stack.Count - 1);

        if (ReferenceEquals(result, TooDeep)) {
            if (depth > 1) {
                return TooDeep;
            }

            // Recorded as too deep, so a type that refers to this one is too deep as well and says so itself.
            (result, nesting) = (Unresolved(dataType, WireFindingKind.UnsupportedConstruct,
                $"Datatype '{dataType.Name}' nests more than {MaxNesting} levels deep; it is not laid out."), MaxNesting + 1);
        } else if (result.ItemsBelow > WalkItems.Limit) {
            result = TooManyItems(dataType);
        }

        _resolved.Add(dataType, result);
        _nesting.Add(result, nesting);
        return result;
    }

    private (WireType Type, int Nesting) Build(FomDataType dataType, int depth) => dataType switch {
        BasicDataType basic => (BuildBasic(basic), 1),
        SimpleDataType simple => BuildSimple(simple, depth),
        EnumeratedDataType enumerated => BuildEnumerated(enumerated, depth),
        ArrayDataType array => BuildArray(array, depth),
        FixedRecordDataType record => BuildRecord(record, depth),
        VariantRecordDataType variant => BuildVariant(variant, depth),
        _ => throw new InvalidOperationException($"Datatype '{dataType.Name}' of kind {dataType.Kind} is not laid out by this resolver."),
    };

    /// <summary>
    /// A basic type (R2, R2a): whole octets, boundary = size rounded up to a power of two, byte order
    /// its own or assumed big-endian.
    /// </summary>
    private WireType BuildBasic(BasicDataType basic) {
        if (basic.SizeInBits is not { } bits || bits <= 0 || bits % 8 != 0) {
            var why = basic.Origin == FomDataTypeOrigin.Hla13Primitive
                ? $"HLA 1.3 '{basic.Name}' has no known encoding rule"
                : $"Basic datatype '{basic.Name}' has size '{basic.Size}', which is missing, zero or not whole octets";
            return Unresolved(basic, WireFindingKind.UnsupportedConstruct, why + "; it is not laid out.");
        }

        var octets = bits / 8;
        var assumptions = WireAssumptions.None;

        // UNVERIFIED: IEEE 1516.2-2010 R2a. A size that is not a power of two has its boundary rounded up to
        // the next power of two (Alignment.BoundaryOf); no implementation covers it, so it is flagged.
        if ((octets & (octets - 1)) != 0) {
            assumptions |= WireAssumptions.UnverifiedLayoutRule;
        }

        // UNVERIFIED: IEEE 1516.2-2010 R2. Boundary = size in octets, the type's own byte order,
        // two's-complement integers and IEEE 754 floats (implementations agree).
        var endianness = basic.Endianness;
        if (octets > 1 && endianness == Endianness.Unspecified) {
            // Convention "Byte order": big-endian, as RPR and the network order use.
            endianness = Endianness.Big;
            assumptions |= WireAssumptions.ByteOrderAssumed;
            if (IsIeee1516(_document.Standard)) {
                Report(basic, WireFindingKind.ByteOrderNotStated,
                    $"Basic datatype '{basic.Name}' is {octets} octets wide but states no byte order; big-endian is used.");
            }
        }

        var kind = ScalarInterpretation.OfBasic(basic, out var fromName);
        if (fromName) {
            assumptions |= WireAssumptions.InterpretationFromName;
        }

        return new WireScalarType(basic.Name, basic, octets, endianness, kind, assumptions);
    }

    /// <summary>
    /// A simple type: its representation's scalar under its own name (R4); chains of simple types
    /// are followed, and anything that does not end in a basic type is WIRE1005.
    /// </summary>
    private (WireType Type, int Nesting) BuildSimple(SimpleDataType simple, int depth) {
        var (representation, nesting) = ResolveRepresentation(simple, simple.Representation, depth);
        if (representation is not WireScalarType scalar) {
            return (NotLaidOut(simple, simple.Representation, representation, "a basic or simple datatype"), nesting);
        }

        // UNVERIFIED: IEEE 1516.2-2010 R4. A simple type encodes as its representation (implementations agree).
        var kind = scalar.PrimitiveKind;
        var assumptions = scalar.Assumptions;
        if (ScalarInterpretation.IsCharacterByName(simple.Name)) {
            kind = PrimitiveKind.Character;
            assumptions |= WireAssumptions.InterpretationFromName;
        }

        return (new WireScalarType(simple.Name, simple, scalar.FixedSize!.Value, scalar.Endianness, kind, assumptions), nesting);
    }

    /// <summary>
    /// An enumeration over an integer-like scalar (R4). With no representation, an HLA 1.3 (or
    /// unknown-standard) document uses the EnumNN width convention; an IEEE 1516 one gets WIRE1005.
    /// Enumerator values that are not all known raise WIRE1008 but still lay the type out.
    /// </summary>
    private (WireType Type, int Nesting) BuildEnumerated(EnumeratedDataType enumerated, int depth) {
        WireType? representation;
        int nesting;
        var assumptions = WireAssumptions.None;
        if (string.IsNullOrWhiteSpace(enumerated.Representation) && !IsIeee1516(_document.Standard)) {
            (representation, nesting) = ResolveHla13EnumRepresentation(enumerated, depth);
            assumptions |= WireAssumptions.EnumWidthFromName;
        } else {
            (representation, nesting) = ResolveRepresentation(enumerated, enumerated.Representation, depth);
        }

        if (representation is not WireScalarType scalar || !ScalarInterpretation.IsIntegerLike(scalar)) {
            return (NotLaidOut(enumerated, enumerated.Representation, representation, "an integer-like basic or simple datatype of at most 8 octets"), nesting);
        }

        // UNVERIFIED: IEEE 1516.2-2010 R4. An enumeration encodes as its representation (implementations agree).
        var type = new WireEnumType(enumerated, scalar, assumptions);
        if (!type.HasKnownValues) {
            var unknown = enumerated.Enumerators.Where(e => e.NumericValues.Count == 0).Select(e => e.Name);
            Report(enumerated, WireFindingKind.EnumeratorValuesUnknown,
                $"Enumeration '{enumerated.Name}' has enumerators without a decimal value ({string.Join(", ", unknown)}); " +
                "values are decoded without the membership check.");
        }

        return (type, nesting);
    }

    /// <summary>The unsigned HLA 1.3 primitive an enumeration's EnumNN name selects, resolved from the 1.3 catalogue itself.</summary>
    private (WireType Type, int Nesting) ResolveHla13EnumRepresentation(EnumeratedDataType enumerated, int depth) =>
        ResolvePrimitive(ScalarInterpretation.Hla13EnumPrimitive(enumerated.Name), depth);

    /// <summary>The HLA 1.3 primitive <paramref name="name"/>, which exists, resolved from the 1.3 catalogue itself, one level deeper.</summary>
    private (WireType Type, int Nesting) ResolvePrimitive(string name, int depth) {
        if (!StandardDataTypes.Hla13Primitives.TryGetDataType(name, out var primitive)) {
            throw new InvalidOperationException($"The HLA 1.3 primitive catalogue has no '{name}'.");
        }

        return Nested(ResolveAt(primitive, depth + 1));
    }

    /// <summary>
    /// Resolves the representation named by <paramref name="owner"/>: an undefined name is WIRE1001
    /// (once per name), a blank or NA name resolves to nothing (null), and an array, record or
    /// variant is returned as null too, since only scalars can represent.
    /// </summary>
    private (WireType? Type, int Nesting) ResolveRepresentation(FomDataType owner, string? name, int depth) =>
        ResolveReference(owner, name, depth, dataType => dataType.Kind is FomDataTypeKind.Basic or FomDataTypeKind.Simple or FomDataTypeKind.Enumerated);

    /// <summary>
    /// Resolves a component an aggregate names (an element, a field, a discriminant or an alternative):
    /// an undefined name is WIRE1001 (once per name), and a blank or NA name resolves to nothing (null).
    /// </summary>
    private (WireType? Type, int Nesting) ResolveComponent(FomDataType owner, string? name, int depth) =>
        ResolveReference(owner, name, depth, _ => true);

    /// <summary>
    /// Resolves the datatype <paramref name="owner"/> names, one level deeper, when <paramref name="accept"/>
    /// takes it; null for a blank or NA name and for a datatype it does not take.
    /// </summary>
    private (WireType? Type, int Nesting) ResolveReference(FomDataType owner, string? name, int depth, Func<FomDataType, bool> accept) {
        if (string.IsNullOrWhiteSpace(name) || StandardDataTypes.IsNotApplicable(name)) {
            return (null, 1);
        }

        if (!_document.TryResolveDataType(name!, out var dataType)) {
            return (Undefined(owner, $"'{owner.Name}'", name!), 1);
        }

        return accept(dataType) ? Nested(ResolveAt(dataType, depth + 1)) : (null, 1);
    }

    /// <summary>The nesting of a type that holds <paramref name="inner"/>: one more level than it.</summary>
    private (WireType Type, int Nesting) Nested(WireType inner) =>
        (inner, ReferenceEquals(inner, TooDeep) || !_nesting.TryGetValue(inner, out var below) ? 1 : below + 1);

    /// <summary>
    /// The outcome for a simple or enumerated type whose representation is not usable: the
    /// too-deep marker passed on, an unresolved representation's reason and message taken over, or
    /// WIRE1005 naming what was <paramref name="expected"/>.
    /// </summary>
    private WireUnresolvedType NotLaidOut(FomDataType owner, string? representationName, WireType? representation, string expected) {
        if (ReferenceEquals(representation, TooDeep)) {
            return TooDeep;
        }

        if (representation is WireUnresolvedType unresolved) {
            return new WireUnresolvedType(owner.Name, owner, unresolved.Reason, unresolved.Message);
        }

        var found = string.IsNullOrWhiteSpace(representationName)
            ? "no representation"
            : $"representation '{representationName}', which is {Describe(representation)}";
        return Unresolved(owner, WireFindingKind.InvalidRepresentation,
            $"Datatype '{owner.Name}' has {found}; it needs {expected}.");
    }

    /// <summary>What an unusable representation is, for a WIRE1005 message.</summary>
    private static string Describe(WireType? representation) => representation switch {
        null => "an array, a record or a variant, or 'NA'",
        WireEnumType => "an enumeration",
        WireScalarType scalar => $"a {scalar.FixedSize}-octet {scalar.PrimitiveKind?.ToString() ?? "raw"} scalar",
        _ => $"a {representation.Kind} type",
    };

    /// <summary>
    /// The unresolved stand-in for an undefined name, reporting WIRE1001 the first time the name is
    /// met (WIRE1004 for the HLA 1.3 <c>any</c>, which has no encoding), about <paramref name="owner"/> (null for a member, whose findings follow the types').
    /// </summary>
    /// <param name="owner">The datatype that refers to the name, or null for a member.</param>
    /// <param name="referrer">What refers to the name, as the message shows it.</param>
    /// <param name="name">The name as referenced.</param>
    private WireUnresolvedType Undefined(FomDataType? owner, string referrer, string name) {
        if (_undefined.TryGetValue(name, out var known)) {
            return known;
        }

        var where = IsIeee1516(_document.Standard)
            ? "the document or the standard MIM"
            : "the document, the standard MIM or the HLA 1.3 primitives";
        var (reason, message) = IsHla13Any(name)
            ? (WireFindingKind.UnsupportedConstruct, $"HLA 1.3 '{name}', referenced by {referrer}, has no known encoding; Wire does not support it.")
            : (WireFindingKind.UndefinedDataType, $"Datatype '{name}', referenced by {referrer}, is defined nowhere in {where}.");
        var undefined = new WireUnresolvedType(name, null, reason, message);
        _undefined.Add(name, undefined);
        _nesting.Add(undefined, 1);
        _findings.Add((owner, WireFinding.ForModel(reason, name, message)));
        return undefined;
    }

    /// <summary>
    /// Reports the cycle that comes back to <paramref name="dataType"/> (WIRE1003), once, and returns an
    /// unresolved stand-in; every type on the cycle then takes over its reason.
    /// </summary>
    private WireUnresolvedType Cycle(FomDataType dataType, int cycleStart) {
        var chain = _stack.Skip(cycleStart).Select(t => t.Name).Concat(new[] { dataType.Name });
        var message = $"Datatype '{dataType.Name}' refers back to itself ({string.Join(" -> ", chain)}); it is not laid out.";
        if (_reportedCycles.Add(message)) {
            _findings.Add((dataType, WireFinding.ForModel(WireFindingKind.RecursiveType, dataType.Name, message)));
        }

        return new WireUnresolvedType(dataType.Name, dataType, WireFindingKind.RecursiveType, message);
    }

    /// <summary>
    /// An unresolved type for <paramref name="dataType"/> with its finding, about its field
    /// <paramref name="fieldPath"/> when one is given.
    /// </summary>
    private WireUnresolvedType Unresolved(FomDataType dataType, WireFindingKind reason, string message, string fieldPath = "") {
        Report(dataType, reason, message, fieldPath);
        return new WireUnresolvedType(dataType.Name, dataType, reason, message);
    }

    private void Report(FomDataType dataType, WireFindingKind kind, string message, string fieldPath = "") =>
        _findings.Add((dataType, WireFinding.ForModel(kind, dataType.Name, message, fieldPath)));

    /// <summary>Records that <paramref name="from"/> refers to <paramref name="to"/>, for <see cref="MarkUsed"/>.</summary>
    private void AddReference(FomDataType from, FomDataType to) {
        if (!_references.TryGetValue(from, out var referenced)) {
            referenced = new List<FomDataType>();
            _references.Add(from, referenced);
        }

        referenced.Add(to);
    }

    private static bool IsIeee1516(FomStandard standard) =>
        standard is FomStandard.Ieee1516_2000 or FomStandard.Ieee1516_2010 or FomStandard.Ieee1516_2025;
}
