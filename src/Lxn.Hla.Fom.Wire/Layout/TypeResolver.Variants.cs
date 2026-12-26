using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>Variant records (docs/wire-design.md, "Resolution", Variants, and rule R9).</summary>
internal sealed partial class TypeResolver {
    private const string HlaVariantRecord = "HLAvariantRecord";

    /// <summary>A variant record with the payload's size after the discriminant (SISO-STD-001-2015, 6.8.5.5).</summary>
    private const string RprExtendedVariantRecord = "RPRextendedVariantRecord";

    /// <summary>
    /// A variant record: a blank or standard encoding, or the RPR one with a payload size, a discriminant that can select (WIRE1006),
    /// no range notation (WIRE1004), then each alternative's enumerators mapped to discriminant
    /// values (WIRE1007 for a name it does not have, or one whose name or value is already claimed)
    /// and the payload placed by R9.
    /// </summary>
    private (WireType Type, int Nesting) BuildVariant(VariantRecordDataType variant, int depth) {
        var hasPayloadSize = NameComparison.IsKeyword(variant.Encoding, RprExtendedVariantRecord);
        if (!hasPayloadSize && !string.IsNullOrWhiteSpace(variant.Encoding) && !NameComparison.IsKeyword(variant.Encoding, HlaVariantRecord)) {
            return (Unresolved(variant, WireFindingKind.UnsupportedEncoding,
                $"Variant record datatype '{variant.Name}' has encoding '{variant.Encoding}', which is neither {HlaVariantRecord} nor {RprExtendedVariantRecord}; it is not laid out."), 1);
        }

        var (discriminant, nesting) = ResolveComponent(variant, variant.DataType, depth);
        if (ReferenceEquals(discriminant, TooDeep)) {
            return (TooDeep, nesting);
        }

        if (discriminant is WireUnresolvedType unresolved) {
            // The discriminant's own finding explains it; the variant cannot choose an alternative without it.
            return (new WireUnresolvedType(variant.Name, variant, unresolved.Reason, unresolved.Message), nesting);
        }

        if (discriminant is null || !Discriminants.CanSelect(discriminant)) {
            return (Unresolved(variant, WireFindingKind.InvalidDiscriminant,
                $"Variant record datatype '{variant.Name}' has discriminant datatype '{variant.DataType}', which is {DescribeDiscriminant(discriminant)}; " +
                "it needs an enumeration with known values or an integer scalar."), nesting);
        }

        var ranged = variant.Alternatives.FirstOrDefault(alternative => alternative.EnumeratorNames.Any(IsRangeNotation));
        if (ranged is not null) {
            return (Unresolved(variant, WireFindingKind.UnsupportedConstruct,
                $"Alternative '{ranged.Name}' of variant record datatype '{variant.Name}' uses range notation ('{ranged.Enumerator}'), " +
                "which is not laid out."), nesting);
        }

        var (payloads, payloadNesting) = ResolvePayloads(variant, variant.Alternatives, depth);
        nesting = Math.Max(nesting, payloadNesting);
        return payloads is null
            ? (TooDeep, nesting)
            : (LayOutVariant(variant, variant.Discriminant ?? "", variant.Alternatives, discriminant, payloads, hasPayloadSize, listedPayloadOffset: null, WireAssumptions.None), nesting);
    }

    /// <summary>
    /// The payload type of each alternative, null for one with no datatype, or NA, which carries no data;
    /// no list at all when a payload nests too deep.
    /// </summary>
    private (List<WireType?>? Payloads, int Nesting) ResolvePayloads(FomDataType owner, IReadOnlyList<VariantAlternative> alternatives, int depth) {
        var payloads = new List<WireType?>(alternatives.Count);
        var nesting = 1;
        foreach (var alternative in alternatives) {
            var (payload, payloadNesting) = ResolveComponent(owner, alternative.DataType, depth);
            nesting = Math.Max(nesting, payloadNesting);
            if (ReferenceEquals(payload, TooDeep)) {
                return (null, nesting);
            }

            payloads.Add(payload);
        }

        return (payloads, nesting);
    }

    /// <summary>
    /// Where the payload of a variant starts (R9), and V, the largest boundary over every alternative
    /// that has a datatype.
    /// </summary>
    private static int PayloadOffsetOf(WireType discriminant, List<WireType?> payloads, out int payloadBoundary) {
        // UNVERIFIED: IEEE 1516.2-2010 R9. V = max(1, the largest boundary over every alternative that has a
        // datatype, HLAother included); the payload starts at Pad(discriminant size, V) whichever alternative is
        // chosen; the record's boundary is max(discriminant boundary, V). Three implementations agree, so the
        // type carries UnverifiedLayoutRule.
        payloadBoundary = payloads.Aggregate(1, (largest, payload) => payload is null ? largest : Math.Max(largest, payload.Boundary));
        return (int)Alignment.Pad(discriminant.FixedSize!.Value, payloadBoundary);
    }

    /// <summary>
    /// The variant with its alternatives' claims settled and the payload placed by R9, or where the FOM lists it; unresolved
    /// (WIRE1004) when a payload is padding, a payload size leaves the payload's place in doubt, or its
    /// signature would be too long.
    /// </summary>
    /// <param name="variant">The source definition: a variant record, or the HLA 1.3 complex type that spells one out.</param>
    /// <param name="discriminantName">The discriminant's name.</param>
    /// <param name="sources">The alternatives as the FOM declares them.</param>
    /// <param name="discriminant">The discriminant's type, which can select.</param>
    /// <param name="payloads">The payload type of each alternative, in the same order.</param>
    /// <param name="hasPayloadSize">True when the payload's size follows the discriminant.</param>
    /// <param name="listedPayloadOffset">Where the payload starts when the FOM lists the padding before it; null to place it by R9.</param>
    /// <param name="conventions">Flags for the conventions the shape itself rests on.</param>
    private WireType LayOutVariant(
        FomDataType variant,
        string discriminantName,
        IReadOnlyList<VariantAlternative> sources,
        WireType discriminant,
        List<WireType?> payloads,
        bool hasPayloadSize,
        int? listedPayloadOffset,
        WireAssumptions conventions) {
        var padding = payloads.FindIndex(IsPadding);
        if (padding >= 0) {
            return Unresolved(variant, WireFindingKind.UnsupportedConstruct,
                $"Alternative '{sources[padding].Name}' of variant record datatype '{variant.Name}' is padding, " +
                "which is only laid out as a record field; the variant is not laid out.");
        }

        var ruleOffset = PayloadOffsetOf(discriminant, payloads, out var payloadBoundary);
        var payloadOffset = listedPayloadOffset ?? ruleOffset;
        if (hasPayloadSize) {
            // The size follows the discriminant "immediately" and the payload the size; with other sizes and
            // boundaries that and alignment could disagree, and no source says which wins.
            payloadOffset = discriminant.FixedSize!.Value + WireVariantType.PayloadSizeSize;
            if (discriminant.FixedSize != WireVariantType.PayloadSizeSize || payloadBoundary > payloadOffset || payloads.Exists(payload => payload?.TakesRemainder == true)) {
                return Unresolved(variant, WireFindingKind.UnsupportedConstruct,
                    $"Variant record datatype '{variant.Name}' has a payload size, which is only laid out after a 4-octet discriminant, " +
                    "before payloads of a boundary of at most 8 octets that do not take every remaining octet; it is not laid out.");
            }

            conventions |= WireAssumptions.RprEncoding;
        }

        var claimed = new HashSet<string>(NameComparison.Comparer);
        var byValue = new Dictionary<long, WireAlternative>();
        var alternatives = new List<WireAlternative>(payloads.Count);
        var hasOther = false;
        for (var index = 0; index < payloads.Count; index++) {
            var source = sources[index];
            var names = new List<string>();
            var values = new List<long>();
            if (source.IsOther) {
                SettleOther(variant, source, hasOther);
                hasOther = true;
            } else {
                Claim(variant, source, discriminant, claimed, byValue, names, values);
            }

            var alternative = new WireAlternative(source.Name, names.AsReadOnly(), values.AsReadOnly(), source.IsOther, payloads[index], payloadOffset);
            foreach (var value in values) {
                // Claim leaves out every value an earlier alternative holds, so each value has one alternative;
                // two numbers of one alternative may still be the same octets.
                byValue.TryAdd(ScalarReader.AsRead(value, Discriminants.ScalarOf(discriminant)), alternative);
            }

            alternatives.Add(alternative);
        }

        var other = alternatives.FirstOrDefault(alternative => alternative.IsOther);
        var unusualOffset = !hasPayloadSize && payloadOffset != ruleOffset ? payloadOffset : (int?)null;
        return TypeSignature.OfVariant(discriminant, alternatives, other, hasPayloadSize, unusualOffset) is { } signature
            ? new WireVariantType(variant, discriminantName, discriminant, alternatives, byValue, payloadBoundary, payloadOffset, hasPayloadSize, signature, conventions | WireAssumptions.UnverifiedLayoutRule)
            : SignatureTooLong(variant);
    }

    /// <summary>
    /// Adds to <paramref name="names"/> and <paramref name="values"/> each enumerator the alternative
    /// claims. A name the discriminant does not have, one an earlier alternative claimed, or one with
    /// a value an earlier alternative holds (two enumerators of one value) is left out whole with
    /// WIRE1007, so the earlier alternative keeps every value it was given.
    /// </summary>
    private void Claim(
        FomDataType variant,
        VariantAlternative source,
        WireType discriminant,
        HashSet<string> claimed,
        IReadOnlyDictionary<long, WireAlternative> earlier,
        List<string> names,
        List<long> values) {
        foreach (var name in source.EnumeratorNames) {
            if (!Discriminants.TryGetValues(discriminant, name, out var key, out var enumeratorValues)) {
                Report(variant, WireFindingKind.InconsistentDefinition,
                    $"Alternative '{source.Name}' of variant record datatype '{variant.Name}' names '{name}', " +
                    $"which is not an enumerator of its discriminant '{discriminant.Name}'; ignored.");
            } else if (claimed.Contains(key)) {
                Report(variant, WireFindingKind.InconsistentDefinition,
                    $"Alternative '{source.Name}' of variant record datatype '{variant.Name}' claims '{name}', " +
                    "which an earlier alternative already claims; the earlier one keeps it.");
            } else if (TryFindHolder(enumeratorValues, Discriminants.ScalarOf(discriminant), earlier, out var taken, out var holder)) {
                Report(variant, WireFindingKind.InconsistentDefinition,
                    $"Alternative '{source.Name}' of variant record datatype '{variant.Name}' claims '{name}', " +
                    $"whose value {taken} alternative '{holder.Name}' already holds; the earlier one keeps it.");
            } else {
                claimed.Add(key);
                names.Add(name);
                foreach (var value in enumeratorValues) {
                    if (!values.Contains(value)) {
                        values.Add(value);
                    }
                }
            }
        }
    }

    /// <summary>The first of <paramref name="values"/> an earlier alternative holds, as <paramref name="scalar"/> reads it, and that alternative.</summary>
    private static bool TryFindHolder(
        IReadOnlyList<long> values,
        WireScalarType scalar,
        IReadOnlyDictionary<long, WireAlternative> earlier,
        out long taken,
        [NotNullWhen(true)] out WireAlternative? holder) {
        foreach (var value in values) {
            if (earlier.TryGetValue(ScalarReader.AsRead(value, scalar), out holder)) {
                taken = value;
                return true;
            }
        }

        taken = 0;
        holder = null;
        return false;
    }

    /// <summary>
    /// An HLAother alternative claims no enumerator: other names it lists are left out, and only the
    /// first HLAother alternative is the default; each with WIRE1007.
    /// </summary>
    private void SettleOther(FomDataType variant, VariantAlternative source, bool hasOther) {
        if (hasOther) {
            Report(variant, WireFindingKind.InconsistentDefinition,
                $"Alternative '{source.Name}' of variant record datatype '{variant.Name}' is a second HLAother alternative; the first one is the default.");
        }

        var ignored = source.EnumeratorNames.Where(name => !NameComparison.IsKeyword(name, "HLAother")).ToList();
        if (ignored.Count > 0) {
            Report(variant, WireFindingKind.InconsistentDefinition,
                $"Alternative '{source.Name}' of variant record datatype '{variant.Name}' lists HLAother with {string.Join(", ", ignored)}; " +
                "HLAother claims no enumerator, so they are ignored.");
        }
    }

    /// <summary>Variant range notation such as <c>[A..C]</c>, which is not laid out (R14).</summary>
    private static bool IsRangeNotation(string enumeratorName) =>
        enumeratorName.StartsWith("[", StringComparison.Ordinal) || enumeratorName.IndexOf("..", StringComparison.Ordinal) >= 0;

    /// <summary>What an unusable discriminant is, for a WIRE1006 message.</summary>
    private static string DescribeDiscriminant(WireType? discriminant) => discriminant switch {
        null => "missing or NA",
        WireEnumType => "an enumeration with unknown values",
        WireScalarType scalar => $"a {scalar.FixedSize}-octet {scalar.PrimitiveKind?.ToString() ?? "raw"} scalar",
        _ => $"a {discriminant.Kind} type",
    };
}
