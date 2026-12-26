using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Paths;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// One node of a decoded value tree: a scalar, an enumeration value, a string, a record, an array, a
/// variant or an opaque region. Immutable, so any number of threads may read a tree at once.
/// </summary>
/// <remarks>
/// The octets belong to the decode that made the node (<see cref="WireDecoder.Decode(WireType, byte[], int, int, string?)"/>
/// copies the range once); no node refers to the caller's buffer.
/// </remarks>
public sealed class WireValue {
    private static readonly IReadOnlyList<WireValue> NoChildren = Array.Empty<WireValue>();

    private readonly byte[] _data;
    private readonly string? _segment;
    private readonly string? _text;

    /// <summary>A node over <paramref name="length"/> octets of <paramref name="data"/> at <paramref name="offset"/>.</summary>
    /// <param name="type">The node's type: for an opaque node, the type of the item where decoding stopped.</param>
    /// <param name="fieldPath">The node's path.</param>
    /// <param name="segment">The name of the path's last segment, by which <see cref="TryFind"/> finds the node; null for an element or an unnamed root.</param>
    /// <param name="data">The decoded range, which offsets are measured in.</param>
    /// <param name="offset">Where the node starts in <paramref name="data"/>.</param>
    /// <param name="length">The octets the node covers.</param>
    /// <param name="children">The child nodes; null for none.</param>
    /// <param name="isOpaque">True when the octets were kept but not interpreted.</param>
    /// <param name="countAsWritten">For a counted array or string, the count read; for any other list or a null-terminated string, how many elements it has.</param>
    /// <param name="enumerator">For an enumeration value, the matching enumerator.</param>
    /// <param name="alternative">For a variant, the alternative the discriminant selected.</param>
    /// <param name="text">For a string, its text.</param>
    internal WireValue(
        WireType type,
        string fieldPath,
        string? segment,
        byte[] data,
        int offset,
        int length,
        IReadOnlyList<WireValue>? children = null,
        bool isOpaque = false,
        int? countAsWritten = null,
        EnumeratorValue? enumerator = null,
        WireAlternative? alternative = null,
        string? text = null) {
        Type = type;
        FieldPath = fieldPath;
        _segment = segment;
        _data = data;
        Offset = offset;
        Length = length;
        Children = children ?? NoChildren;
        IsOpaque = isOpaque;
        CountAsWritten = countAsWritten;
        Enumerator = enumerator;
        Alternative = alternative;
        _text = text;
    }

    /// <summary>
    /// The type of this node; for an opaque node, the type of the item where decoding stopped, or the variant
    /// whose payload no alternative describes.
    /// </summary>
    public WireType Type { get; }

    /// <summary>The node's path in the field path grammar: <c>""</c> for the root when no root name was given.</summary>
    public string FieldPath { get; }

    /// <summary>Where the node starts, from the start of the decoded range.</summary>
    public int Offset { get; }

    /// <summary>The octets the node covers, padding before it excluded.</summary>
    public int Length { get; }

    /// <summary>
    /// A record's fields; an array's elements; a variant's discriminant, then its payload's fields (a
    /// record payload) or its one payload node (any other payload). Empty for scalars, enumerations,
    /// strings and opaque values. Never null.
    /// </summary>
    public IReadOnlyList<WireValue> Children { get; }

    /// <summary>
    /// True when the octets were kept but not interpreted: after a stop, for a type that cannot be laid out, or
    /// for a payload of stated size that no alternative describes, after which decoding goes on.
    /// </summary>
    public bool IsOpaque { get; }

    /// <summary>
    /// The count read for a counted array or string, the element count of a length-from-buffer array or
    /// of a list another field counts, or the characters of a null-terminated string; null otherwise.
    /// </summary>
    public int? CountAsWritten { get; }

    /// <summary>For an enumeration value, the matching enumerator; null when the value is not in the FOM, and for other nodes.</summary>
    public EnumeratorValue? Enumerator { get; }

    /// <summary>For a variant, the alternative the discriminant selected; null otherwise, and when it selected none.</summary>
    public WireAlternative? Alternative { get; }

    /// <summary>
    /// Integer, octet, boolean and enumeration values that fit a <see cref="long"/>. A value that has an
    /// enumerator is the FOM's own number for it, which may lie above the maximum of a signed representation.
    /// </summary>
    /// <param name="value">The value, or 0.</param>
    /// <returns>False for other nodes, for unsigned values above <see cref="long.MaxValue"/> and for opaque nodes.</returns>
    public bool TryGetInt64(out long value) {
        value = 0;
        if (!TryGetInteger(out var bits, out var isSigned) || (!isSigned && bits > long.MaxValue)) {
            return false;
        }

        value = unchecked((long)bits);
        return true;
    }

    /// <summary>Integer, octet, boolean and enumeration values that are not negative.</summary>
    /// <param name="value">The value, or 0.</param>
    /// <returns>False for other nodes, for negative values and for opaque nodes.</returns>
    public bool TryGetUInt64(out ulong value) {
        value = 0;
        if (!TryGetInteger(out var bits, out var isSigned) || (isSigned && unchecked((long)bits) < 0)) {
            return false;
        }

        value = bits;
        return true;
    }

    /// <summary>
    /// Floating-point values of 4 or 8 octets, and the values <see cref="TryGetInt64"/> and
    /// <see cref="TryGetUInt64"/> read, converted (exact up to 2^53).
    /// </summary>
    /// <param name="value">The value, or 0.</param>
    /// <returns>False for other nodes and for opaque nodes.</returns>
    public bool TryGetDouble(out double value) {
        if (FloatScalar() is { } scalar) {
            value = scalar.FixedSize == sizeof(float)
                ? ScalarReader.ReadSingle(_data, Offset, scalar.Endianness)
                : ScalarReader.ReadDouble(_data, Offset, scalar.Endianness);
            return true;
        }

        if (TryGetInteger(out var bits, out var isSigned)) {
            value = isSigned ? unchecked((long)bits) : bits;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// The text of a string, or of an array of one- or two-octet character scalars (Latin-1, or UTF-16
    /// in the element's byte order), exactly as written, trailing NULs included; a leading byte order
    /// mark is left out. In an HLAunicodeString a lone surrogate reads as U+FFFD (WIRE3003).
    /// </summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>False for other nodes, for opaque nodes and for an array that holds an opaque element.</returns>
    public bool TryGetText([NotNullWhen(true)] out string? text) {
        text = null;
        if (IsOpaque) {
            return false;
        }

        if (Type is WireStringType) {
            text = _text ?? "";
            return true;
        }

        return TryGetCharacterText(out text);
    }

    /// <summary>A copy of the node's octets.</summary>
    public byte[] GetBytes() {
        var octets = new byte[Length];
        Buffer.BlockCopy(_data, Offset, octets, 0, Length);
        return octets;
    }

    /// <summary>
    /// Invariant text: floats with "R", integers, octets
    /// and enumeration values as decimals, boolean scalars as true or false, strings, character
    /// arrays and one-octet characters as text without trailing NULs, anything else (records, other
    /// arrays, variants, opaque values, scalars of unknown meaning) as lowercase hex without separators.
    /// </summary>
    public string GetDisplayText() {
        if (IsOpaque) {
            return OctetText.Hex(_data, Offset, Length);
        }

        if (TryGetText(out var text)) {
            return text.TrimEnd('\0');
        }

        switch (Type) {
            case WireScalarType { PrimitiveKind: PrimitiveKind.FloatingPoint, FixedSize: sizeof(float) } single:
                return ScalarReader.ReadSingle(_data, Offset, single.Endianness).ToString("R", CultureInfo.InvariantCulture);

            case WireScalarType { PrimitiveKind: PrimitiveKind.FloatingPoint, FixedSize: sizeof(double) } binary64:
                return ScalarReader.ReadDouble(_data, Offset, binary64.Endianness).ToString("R", CultureInfo.InvariantCulture);

            case WireScalarType { PrimitiveKind: PrimitiveKind.Boolean } when TryGetInteger(out var flag, out _):
                // R5 policy: any non-zero value reads as true.
                return flag != 0 ? "true" : "false";

            case WireScalarType { PrimitiveKind: PrimitiveKind.Character, FixedSize: 1 }:
                return ((char)_data[Offset]).ToString().TrimEnd('\0');
        }

        if (TryGetInteger(out var bits, out var isSigned)) {
            return isSigned
                ? unchecked((long)bits).ToString(CultureInfo.InvariantCulture)
                : bits.ToString(CultureInfo.InvariantCulture);
        }

        return OctetText.Hex(_data, Offset, Length);
    }

    /// <summary>
    /// The descendant at <paramref name="path"/> (the <see cref="WireType.TryResolvePath"/> grammar),
    /// relative to this node or starting with this node's own path (the root name included),
    /// following indexes and the alternative actually decoded.
    /// </summary>
    /// <param name="path">The path; <c>""</c> is this node.</param>
    /// <param name="value">The node found, or null.</param>
    /// <returns>False when the path is malformed or names no node of this tree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TryFind(string path, [NotNullWhen(true)] out WireValue? value) {
        Guard.NotNull(path);

        value = null;
        if (!FieldPathSyntax.TryParse(path, out var segments, out _)) {
            return false;
        }

        var steps = StepsOf(segments);
        if (FieldPath.Length > 0 && FieldPathSyntax.TryParse(FieldPath, out var own, out _)) {
            var ownSteps = StepsOf(own);
            if (StartsWith(steps, ownSteps) && TryDescend(steps, ownSteps.Count, out value)) {
                return true;
            }
        }

        return TryDescend(steps, 0, out value);
    }

    /// <summary>The integer view of an integer, octet or boolean scalar of at most 8 octets, or of an enumeration, whose enumerators keep the FOM's own numbers.</summary>
    private bool TryGetInteger(out ulong bits, out bool isSigned) {
        var scalar = IsOpaque ? null : Type switch {
            WireEnumType enumeration => enumeration.Representation,
            WireScalarType {
                FixedSize: <= sizeof(long),
                PrimitiveKind: PrimitiveKind.SignedInteger or PrimitiveKind.UnsignedInteger or PrimitiveKind.Octet or PrimitiveKind.Boolean,
            } integer => integer,
            _ => null,
        };

        var value = scalar is null ? 0 : ScalarReader.ReadInteger(_data, Offset, scalar);
        bits = unchecked((ulong)((Type as WireEnumType)?.NumberOf(value) ?? value));
        isSigned = scalar is not null && ScalarReader.IsSigned(scalar);
        return scalar is not null;
    }

    private WireScalarType? FloatScalar() =>
        !IsOpaque && Type is WireScalarType { PrimitiveKind: PrimitiveKind.FloatingPoint, FixedSize: sizeof(float) or sizeof(double) } scalar
            ? scalar
            : null;

    /// <summary>The text of an array of one- or two-octet character scalars, read from its elements.</summary>
    private bool TryGetCharacterText([NotNullWhen(true)] out string? text) {
        text = null;
        if (Type is not WireArrayType { ElementType: WireScalarType { PrimitiveKind: PrimitiveKind.Character, FixedSize: 1 or 2 } element }) {
            return false;
        }

        var units = new StringBuilder(Children.Count);
        foreach (var child in Children) {
            if (child.IsOpaque) {
                return false;
            }

            units.Append(element.FixedSize == 1
                ? (char)child._data[child.Offset]
                : (char)ScalarReader.ReadBits(child._data, child.Offset, sizeof(char), element.Endianness));
        }

        if (element.FixedSize == sizeof(char) && units.Length > 0 && units[0] == ScalarReader.ByteOrderMark) {
            units.Remove(0, 1);
        }

        text = units.ToString();
        return true;
    }

    private bool TryDescend(List<(string? Name, int Index)> steps, int first, [NotNullWhen(true)] out WireValue? value) {
        value = this;
        for (var index = first; index < steps.Count && value is not null; index++) {
            value = steps[index].Name is { } name ? value.FindChild(name) : value.FindElement(steps[index].Index);
        }

        return value is not null;
    }

    /// <summary>
    /// The child named <paramref name="name"/>, ignoring case: a field or the discriminant, or for a
    /// variant with a non-record payload, that payload by any enumerator name of the decoded alternative.
    /// </summary>
    private WireValue? FindChild(string name) {
        if (Type is WireArrayType) {
            return null;
        }

        foreach (var child in Children) {
            if (NameComparison.AreEqual(child._segment, name)) {
                return child;
            }
        }

        if (Alternative is { Type: not null and not WireRecordType } alternative && Children.Count == 2) {
            foreach (var enumeratorName in alternative.EnumeratorNames) {
                if (NameComparison.AreEqual(enumeratorName, name)) {
                    return Children[1];
                }
            }
        }

        return null;
    }

    private WireValue? FindElement(int index) =>
        Type is WireArrayType and not WireStringType && index < Children.Count ? Children[index] : null;

    /// <summary>A path's segments as steps: each name (when it has one), then each of its subscripts.</summary>
    private static List<(string? Name, int Index)> StepsOf(List<PathSegment> segments) {
        var steps = new List<(string? Name, int Index)>();
        foreach (var segment in segments) {
            if (segment.Name.Length > 0) {
                steps.Add((segment.Name, 0));
            }

            foreach (var index in segment.Indexes) {
                steps.Add((null, index));
            }
        }

        return steps;
    }

    private static bool StartsWith(List<(string? Name, int Index)> steps, List<(string? Name, int Index)> prefix) {
        if (prefix.Count > steps.Count) {
            return false;
        }

        for (var index = 0; index < prefix.Count; index++) {
            if (!NameComparison.AreEqual(steps[index].Name, prefix[index].Name) || steps[index].Index != prefix[index].Index) {
                return false;
            }
        }

        return true;
    }
}
