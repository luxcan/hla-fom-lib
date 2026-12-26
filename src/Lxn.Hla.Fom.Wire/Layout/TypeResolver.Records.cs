using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// Fixed records and HLA 1.3 complex types (docs/wire-design.md, "Resolution", rule R6, and "HLA 1.3
/// and RPR conventions", exact packing).
/// </summary>
internal sealed partial class TypeResolver {
    private const string HlaFixedRecord = "HLAfixedRecord";

    /// <summary>
    /// A fixed record: a blank or standard encoding, no <c>Include</c>, then its fields laid out by
    /// R6. An HLA 1.3 complex type that stands for a RPR array, string or variant record is laid out as
    /// that (<see cref="BuildHla13RprShape"/>). An HLA 1.3 component whose cardinality changes its shape becomes a synthesised array field
    /// (convention "1.3 component cardinality"), one nesting level deeper. A field that takes every
    /// remaining octet is allowed only last.
    /// </summary>
    private (WireType Type, int Nesting) BuildRecord(FixedRecordDataType record, int depth) {
        if (!string.IsNullOrWhiteSpace(record.Encoding) && !NameComparison.IsKeyword(record.Encoding, HlaFixedRecord)) {
            return (Unresolved(record, WireFindingKind.UnsupportedEncoding,
                $"Fixed record datatype '{record.Name}' has encoding '{record.Encoding}', which is not {HlaFixedRecord}; it is not laid out."), 1);
        }

        if (!string.IsNullOrWhiteSpace(record.Include)) {
            return (Unresolved(record, WireFindingKind.UnsupportedConstruct,
                $"Fixed record datatype '{record.Name}' includes '{record.Include}'; record Include is not laid out."), 1);
        }

        if (BuildHla13RprShape(record, depth) is { } shape) {
            return shape;
        }

        var types = new List<WireType>(record.Fields.Count);
        var nesting = 1;
        foreach (var field in record.Fields) {
            if (PaddingFieldOf(field, depth) is var (padding, paddingNesting)) {
                nesting = Math.Max(nesting, paddingNesting);
                if (ReferenceEquals(padding, TooDeep)) {
                    return (TooDeep, nesting);
                }

                types.Add(padding);
                continue;
            }

            var changesShape = ChangesShape(field.Cardinality);
            var (type, fieldNesting) = ResolveComponent(record, field.DataType, changesShape ? depth + 1 : depth);
            nesting = Math.Max(nesting, changesShape ? fieldNesting + 1 : fieldNesting);
            if (ReferenceEquals(type, TooDeep)) {
                return (TooDeep, nesting);
            }

            if (type is null) {
                return (Unresolved(record, WireFindingKind.UnsupportedConstruct,
                    $"Field '{field.Name}' of fixed record datatype '{record.Name}' names no datatype; the record is not laid out.", field.Name), nesting);
            }

            if (changesShape) {
                if (!TryApplyCardinality(type, CountsOf(field.Cardinality), out var array, out var problem)) {
                    return (Unresolved(record, WireFindingKind.UnsupportedConstruct,
                        $"Field '{field.Name}' of fixed record datatype '{record.Name}' has {problem}; the record is not laid out.", field.Name), nesting);
                }

                type = array;
            }

            types.Add(type);
        }

        return (LayOutRecord(record, types), nesting);
    }

    /// <summary>
    /// True when <paramref name="source"/> is laid out exactly as listed, with no padding of its own: an
    /// HLA 1.3 complex type, or an array (null) that an HLA 1.3 cardinality makes. A standard type an HLA 1.3
    /// document uses states its encoding and keeps the padding that has.
    /// </summary>
    private bool IsPacked(FomDataType? source) =>
        _document.Standard == FomStandard.Hla13 &&
        (source is null || (source is FixedRecordDataType record && string.IsNullOrWhiteSpace(record.Encoding)));

    /// <summary>
    /// The record with each field padded to its own boundary, or, when it is packed, right after the one
    /// before it; unresolved (WIRE1004) when a field that
    /// takes every remaining octet is not last, when padding reaches further than the record's own
    /// boundary, so its size would depend on where the record starts, when an offset or size would be
    /// above <see cref="int.MaxValue"/> octets, when a cardinality names a count field Wire cannot use, or when
    /// its signature is too long.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="types">The type of each of its fields.</param>
    /// <param name="knownCount">
    /// For a record whose lengths are known by its name, the field that gives the length of its one list, by
    /// which rule, both by position; count notes and cardinalities are then not read, and its padding is known to fit.
    /// </param>
    private WireType LayOutRecord(FixedRecordDataType record, List<WireType> types, (int List, int Counter, CountRule Rule)? knownCount = null) {
        // UNVERIFIED: IEEE 1516.2-2010 R6. Padding before each field to that field's boundary, the record's
        // boundary is the largest field boundary, and nothing follows the last field (verified for trailing
        // padding and 8-octet alignment only; the rest is where the implementations agree).
        // Convention "1.3 exact packing": GRIM 6.8.3, the HLA 1.3 form lists all its padding and a sender adds none.
        var isPacked = IsPacked(record);
        var fields = new List<WireField>(types.Count);
        long? offset = 0;
        long minimumSize = 0;
        var boundary = 1;
        var placement = Placement.Start;
        var countFields = new CountFields(this);
        for (var index = 0; index < types.Count; index++) {
            var type = types[index];
            var countField = knownCount is null ? countFields.Find(record.Fields[index], type, fields)
                : knownCount.Value.List == index ? knownCount.Value.Counter
                : null;
            if (knownCount is null && countField is null && CountFieldNamedBy(record.Fields[index].Cardinality) is { } named) {
                return RejectField(record, index, $"counts its elements by '{named}', which is not an earlier unsigned field of at most 4 octets, at a fixed offset and counting no other list; Wire does not support that");
            }

            if (type.TakesRemainder && countField is null && index < types.Count - 1) {
                return RejectField(record, index, "takes every remaining octet but is not the last field, which Wire does not support");
            }

            boundary = Math.Max(boundary, type.Boundary);
            long? fieldOffset = offset is { } known ? Alignment.StartOf(0, known, type.Boundary, isPacked) : null;
            offset = fieldOffset + type.FixedSize;
            if (index > 0 && types[index - 1] is WireArrayType { PaddingBoundary: > 0 } listedPadding) {
                // Padding fields may be absent only where nothing follows them (R13).
                minimumSize = Alignment.Pad(minimumSize, listedPadding.PaddingBoundary);
            }

            minimumSize = Alignment.StartOf(0, minimumSize, type.Boundary, isPacked) + type.MinimumSize;
            if (Alignment.IsOversize(offset) || Alignment.IsOversize(fieldOffset) || Alignment.IsOversize(minimumSize)) {
                return Oversize(record);
            }

            if (!isPacked) {
                placement.PadTo(type.Boundary);
            }

            var countRule = countField is null || knownCount is null ? CountRule.Elements : knownCount.Value.Rule;
            fields.Add(new WireField(record.Fields[index].Name, type, (int?)fieldOffset, countField, countRule, !placement.IsOn(type.Boundary)));
            if (type is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary } padding) {
                placement.PadTo(padding.PaddingBoundary);
            } else {
                placement.Skip(type);
            }
        }

        // With a field that cannot be laid out, the record's boundary is unknown and nothing after that field is decoded.
        var tooFar = knownCount is not null || types.Exists(type => !type.IsResolved) ? -1 : types.FindIndex(type => type is WireArrayType array && array.PaddingBoundary > boundary);
        if (tooFar >= 0) {
            return RejectField(record, tooFar, $"is padding to a larger boundary than the record's own {boundary}");
        }

        var assumptions = isPacked ? WireAssumptions.Hla13ExactPacking : WireAssumptions.None;
        if (fields.Exists(field => field.CountFieldIndex is not null)) {
            assumptions |= WireAssumptions.RprEncoding;
        }

        return TypeSignature.OfRecord(fields) is { } signature
            ? new WireRecordType(record, fields, (int?)offset, (int)minimumSize, boundary, placement.Multiple, isPacked, signature, assumptions)
            : SignatureTooLong(record);
    }

    private WireUnresolvedType RejectField(FixedRecordDataType record, int index, string why) =>
        Unresolved(record, WireFindingKind.UnsupportedConstruct,
            $"Field '{record.Fields[index].Name}' of fixed record datatype '{record.Name}' {why}; the record is not laid out.",
            record.Fields[index].Name);
}
