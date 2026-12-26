using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Layout;
using Lxn.Hla.Fom.Wire.Paths;

namespace Lxn.Hla.Fom.Wire.Building;

/// <summary>
/// Lays out one value from the nodes a <see cref="WireValueBuilder"/> holds, by the rules the decoder
/// reads (docs/wire-design.md, "Encoding"): each item on its boundary with zero padding, counts and
/// discriminants written, and unset parts written as zeros.
/// </summary>
/// <remarks>
/// Positions are octets from the start of the value (R1). Every padding run the decoder expects is
/// written, including the padding after an empty array's count and after the discriminant of a
/// no-data alternative, so the value never relies on R13. Choices and counts are looked up by the
/// path of each item as the builder spells it: field names as the FOM spells them, subscripts in
/// decimal, a record payload's fields directly under the variant and any other payload under the
/// chosen enumerator name. The value holds at most the items a decoder walks in one call
/// (<see cref="WalkItems"/>), so it can be decoded whole: a value of more is refused (WIRE5001), as is
/// one too long for a byte array.
/// </remarks>
internal sealed class LayoutWriter {
    /// <summary>The longest byte array .NET allocates; a value that would be longer is refused (WIRE5001).</summary>
    private const int MaximumLength = 0x7FFFFFC7;

    /// <summary>What a list must have for its harmonic order to exist, for a message.</summary>
    private const string SquareCount = "a square number of elements";

    private readonly WireChoices _choices;
    private readonly ICollection<WireFinding>? _findings;
    private readonly List<byte> _octets = new();
    private long _items;
    private bool _tooLong;
    private bool _overLimit;

    private LayoutWriter(WireChoices choices, ICollection<WireFinding>? findings) {
        _choices = choices;
        _findings = findings;

        // The root is not an item: counting starts below it, as the decoder's does.
        _items = -1;
    }

    private int Position => _octets.Count;

    /// <summary>True once the value is refused, too long or of too many elements: nothing more is written.</summary>
    private bool Refused => _tooLong || _overLimit;

    /// <summary>
    /// The octets of a value of <paramref name="type"/> at <paramref name="rootPath"/> built from
    /// <paramref name="root"/>; findings are added to <paramref name="findings"/> when it is given.
    /// </summary>
    public static byte[] Write(WireType type, string rootPath, BuildNode root, WireChoices choices, ICollection<WireFinding>? findings) {
        var writer = new LayoutWriter(choices, findings);

        // UNVERIFIED: IEEE 1516.2-2010 R1. Offsets and padding are measured from the start of the value,
        // where this layout starts (implementations agree).
        writer.Item(type, rootPath, root);
        if (!writer.Refused) {
            return writer._octets.ToArray();
        }

        if (!writer._tooLong) {
            return Array.Empty<byte>();
        }

        writer.Report(WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            rootPath,
            type.Name,
            $"The {type.Name} value would be longer than {MaximumLength} octets, so it cannot be built; set fewer elements.",
            expected: "at most " + OctetText.Octets(MaximumLength)));
        return Array.Empty<byte>();
    }

    /// <summary>
    /// Writes one item, whose padding the caller has written, counting it towards the item limit. A leaf never set is
    /// WIRE5006, except one of no octets (HLAtoken), for which nothing is written.
    /// <paramref name="paddingLength"/> is the octets of a padding field.
    /// </summary>
    private void Item(WireType type, string path, BuildNode? node, long paddingLength = 0) {
        if (Refused || !TryCountItems(path, type, 1)) {
            return;
        }

        if (node?.Octets is { } octets) {
            if (TryCountItems(path, type, ItemsIn(type, octets.Length))) {
                Append(octets);
            }

            return;
        }

        switch (type) {
            case WireScalarType or WireEnumType:
                var start = Position;
                AppendZeros(type.FixedSize!.Value);
                if (type.FixedSize != 0) {
                    ReportUnset(type, path, start, "was never set and is written as zeros");
                }

                break;

            case WireArrayType array:
                WriteArray(array, path, node, paddingLength);
                break;

            case WireRecordType record:
                Fields(record, path, node);
                break;

            case WireVariantType variant:
                Variant(variant, path, node);
                break;

            case WireUnresolvedType unresolved:
                Report(WireFinding.ForBuilder(
                    WireFindingKind.TypeNotEncodable,
                    path,
                    unresolved.Name,
                    $"{FieldPathSyntax.Describe(path)} is of a type that cannot be laid out ({unresolved.Reason}) and has no octets set, " +
                    $"so the value leaves it out; set its octets with TrySetBytes. {unresolved.Message}",
                    offset: Position,
                    length: 0));
                break;

            default:
                throw new InvalidOperationException($"The builder has no rule for a {type.Kind} type.");
        }
    }

    /// <summary>
    /// The items the decoder walks below an item of <paramref name="type"/> set as <paramref name="length"/>
    /// raw octets: those of a fixed-size item, or of the whole elements of a list; 0 where the length does not tell.
    /// </summary>
    private static long ItemsIn(WireType type, int length) {
        if (type.FixedSize is not null) {
            return type.ItemsBelow;
        }

        return type is WireArrayType { HasAddressableElements: true } array and not WireStringType
            ? (ElementsIn(array, length) ?? 0) * (1L + array.ElementType.ItemsBelow)
            : 0;
    }

    /// <summary>
    /// An array of its fixed count, or of the count given for its path, or of the highest element
    /// index set plus one: the count for a counted array or string, then the elements on their boundary,
    /// each leaf never set reported on its own path, except the characters of a string (<see cref="Characters"/>). The elements of an array other than a string are
    /// items; when they cannot all fit the item limit, the value is refused before any is written.
    /// </summary>
    private void WriteArray(WireArrayType array, string path, BuildNode? node, long paddingLength) {
        var start = Position;
        if (!array.HasAddressableElements) {
            WriteWhole(array, path, paddingLength);
            return;
        }

        var count = CountOf(array, path, node, out var hasCount);

        if (array is not WireStringType && !HasRoomFor(path, array, count * (1L + array.ElementType.ItemsBelow))) {
            return;
        }

        var element = array.ElementType;
        if (start + array.FirstElementOffset + ((long)count * element.MinimumSize) > MaximumLength) {
            _tooLong = true;
            return;
        }

        if (array.Layout == WireArrayLayout.VariableCounted) {
            // UNVERIFIED: IEEE 1516.2-2010 R8. An HLAinteger32BE count, then padding to the element boundary
            // (implementations agree).
            var countOctets = new byte[ArrayGeometry.CountSize];
            ScalarEncoder.WriteBits(countOctets, 0, countOctets.Length, Endianness.Big, unchecked((uint)count));
            Append(countOctets);
        }

        if (count == 0) {
            PadTo(start + array.FirstElementOffset);
            AppendZeros(array.TerminatorSize);
            if (!hasCount && array.FixedCount is null) {
                ReportUnset(array, path, start, "was never set and is written as an empty array");
            }

            return;
        }

        if (array is WireStringType text) {
            Characters(text, path, node, count, start);
            return;
        }

        for (var index = 0; index < count && !Refused; index++) {
            // UNVERIFIED: IEEE 1516.2-2010 R7. Each element starts on the element boundary, with nothing after
            // the last element (implementations agree); in a packed array, right after the one before it.
            PadTo(index == 0 ? start + array.FirstElementOffset : Alignment.StartOf(start, Position, element.Boundary, array.IsPacked));
            var elementPath = FieldPathSyntax.Element(path, index);
            var elementStart = Position;
            Item(element, elementPath, node?.Child(index));
            if (array.Layout == WireArrayLayout.NullTerminatedList) {
                CheckNotEmpty(element, elementPath, elementStart);
            }
        }

        AppendZeros(array.TerminatorSize);
    }

    /// <summary>
    /// The <paramref name="count"/> characters of a counted string that starts at <paramref name="start"/>, set one by one:
    /// those never set are zeros, with one WIRE5006 for the string. They count towards the item limit, which bounds the work a count alone
    /// can ask for; characters that were set do not, as for the decoder.
    /// </summary>
    private void Characters(WireStringType text, string path, BuildNode? node, int count, int start) {
        var unset = count - (node?.Children.Count(character => character.Octets is not null) ?? 0);
        if (!TryCountItems(path, text, unset)) {
            return;
        }

        PadTo((long)start + text.FirstElementOffset);
        var size = text.ElementType.FixedSize!.Value;
        for (var index = 0; index < count && !Refused; index++) {
            if (node?.Child(index)?.Octets is { } octets) {
                Append(octets);
            } else {
                AppendZeros(size);
            }
        }

        if (unset > 0 && !Refused) {
            ReportUnset(text, path, start, FormattableString.Invariant($"has {unset} of its {count} characters never set, written as zeros"));
        }
    }

    /// <summary>
    /// WIRE5004 for a string of a null-terminated list, written from <paramref name="start"/>, that has no
    /// character: its zero octet would end the list there.
    /// </summary>
    private void CheckNotEmpty(WireType type, string path, int start) {
        if (Refused || (Position > start && _octets[start] != 0)) {
            return;
        }

        Report(WireFinding.ForBuilder(
            WireFindingKind.TextNotEncodable,
            path,
            type.Name,
            $"{Capitalised(FieldPathSyntax.Describe(path))} ({type.Name}) has no text: an empty string would end the list there.",
            expected: "at least one character",
            offset: start,
            length: Position - start));
    }

    /// <summary>The count <see cref="WriteArray"/> writes for an array with no octets set; <paramref name="isGiven"/> is true for a count chosen for its path.</summary>
    private int CountOf(WireArrayType array, string path, BuildNode? node, out bool isGiven) {
        isGiven = _choices.TryGetCount(path, out var count);
        return array.FixedCount ?? (isGiven ? count : (node?.HighestIndex ?? -1) + 1);
    }

    /// <summary>
    /// An array set only as a whole, with nothing set: padding as <paramref name="paddingLength"/> zeros, those that reach its boundary, or a
    /// null-terminated string as its terminator alone (WIRE5006), which is the empty string; WIRE5002 when
    /// a count of characters was chosen for it, which only its text can give.
    /// </summary>
    private void WriteWhole(WireArrayType array, string path, long paddingLength) {
        if (array.Layout == WireArrayLayout.PaddingToBoundary) {
            AppendZeros(paddingLength);
            return;
        }

        var start = Position;
        AppendZeros(array.TerminatorSize);
        if (_choices.TryGetCount(path, out var count) && count > 0) {
            Report(WireFinding.ForBuilder(
                WireFindingKind.WrongValueKind,
                path,
                array.Name,
                $"{Capitalised(FieldPathSyntax.Describe(path))} ({array.Name}) has a count of {count} chosen but no text, so it is written as an empty string; set its text.",
                offset: start,
                length: array.TerminatorSize));
            return;
        }

        ReportUnset(array, path, start, "was never set and is written as an empty string");
    }

    /// <summary>
    /// Counts <paramref name="items"/> more items, those of the item of <paramref name="type"/> at
    /// <paramref name="path"/>, towards <see cref="WalkItems.Limit"/>; past it, WIRE5001 and the value is refused.
    /// </summary>
    private bool TryCountItems(string path, WireType type, long items) {
        if (!HasRoomFor(path, type, items)) {
            return false;
        }

        _items += items;
        return true;
    }

    /// <summary>
    /// True when <paramref name="items"/> more items, those of the item of <paramref name="type"/> at
    /// <paramref name="path"/>, fit within <see cref="WalkItems.Limit"/>; otherwise WIRE5001 and the value is refused.
    /// </summary>
    private bool HasRoomFor(string path, WireType type, long items) {
        if (items <= WalkItems.Limit - _items) {
            return true;
        }

        _overLimit = true;
        Report(WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            path,
            type.Name,
            $"{Capitalised(FieldPathSyntax.Describe(path))} ({type.Name}) would take the value past {WalkItems.Limit} items " +
            "(fields, array elements, discriminants, payloads and string characters never set), more than a decoder walks in one call, so the value cannot be built; set fewer elements.",
            expected: "at most " + WalkItems.Limit.ToString(CultureInfo.InvariantCulture) + " items",
            actual: (_items + items).ToString(CultureInfo.InvariantCulture) + " items"));
        return false;
    }

    /// <summary>
    /// The fields of <paramref name="record"/>, set below <paramref name="node"/>: the first at the
    /// current position, each later one padded to its own boundary unless the record is packed. A field that counts a list is
    /// written from it (<see cref="CountField"/>).
    /// </summary>
    private void Fields(WireRecordType record, string path, BuildNode? node) {
        var recordStart = Position;
        var fields = record.Fields;
        for (var index = 0; index < fields.Count && !Refused; index++) {
            var field = fields[index];
            if (index > 0) {
                // UNVERIFIED: IEEE 1516.2-2010 R6. Padding before each field to that field's boundary and none
                // after the last field (implementations agree, beyond the verified trailing padding).
                PadTo(Alignment.StartOf(recordStart, Position, field.Type.Boundary, record.IsPacked));
            }

            var list = record.ListCountedBy(index);
            if (list < 0) {
                var paddingLength = field.Type is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary } padding ? padding.PaddingLengthAt(recordStart, Position) : 0;
                Item(field.Type, FieldPathSyntax.Child(path, field.Name), node?.Child(index), paddingLength: paddingLength);
            } else {
                CountField(field, FieldPathSyntax.Child(path, field.Name), node?.Child(index), fields[list], FieldPathSyntax.Child(path, fields[list].Name), node?.Child(list));
            }
        }
    }

    /// <summary>
    /// A field that holds the element count or length of <paramref name="list"/> (<see cref="CountRule"/>):
    /// what is written for it when it was never set. WIRE5001 when that does not fit or cannot be told from
    /// the octets set for the list, written as zeros, or when a value set by path gives the list another
    /// extent, whose octets are written as set.
    /// </summary>
    private void CountField(WireField field, string path, BuildNode? node, WireField list, string listPath, BuildNode? listNode) {
        var scalar = (WireScalarType)field.Type;
        var array = (WireArrayType)list.Type;
        var rule = list.CountRule;
        var extent = ExtentOf(array, listPath, listNode);
        var role = CountRules.Describe(rule, FieldPathSyntax.Describe(listPath));
        var start = Position;
        if (node?.Octets is { } set) {
            Item(scalar, path, node);
            var written = ScalarReader.ReadInteger(set, 0, scalar);
            if (extent is { } actual && CountRules.ExtentOf(rule, written) != actual) {
                var expected = CountRules.StatedFor(rule, actual);
                ReportCount(
                    scalar,
                    path,
                    start,
                    $"is set to {written}, but it {role}, " + (expected is null ? $"and no value gives the {actual} there are" : $"for which it must be {expected}"),
                    expected is null ? SquareCount : expected.Value.ToString(CultureInfo.InvariantCulture),
                    written);
            }

            return;
        }

        if (!TryCountItems(path, scalar, 1)) {
            return;
        }

        var stated = extent is { } known ? CountRules.StatedFor(rule, known) : null;
        if (stated is { } value && ScalarEncoder.Fits(scalar, value)) {
            Append(ScalarEncoder.Integer(scalar, (ulong)value));
            return;
        }

        AppendZeros(scalar.FixedSize!.Value);
        ReportCount(
            scalar,
            path,
            start,
            (extent, stated) switch {
                (null, _) => $"{role}, whose octets do not show how many there are, so it is written as zeros; set it by path",
                (_, null) => $"{role}, and no value gives the {extent} there are, so it is written as zeros",
                _ => $"{role} but cannot hold {stated}, so it is written as zeros",
            },
            extent is not null && stated is null ? SquareCount : ScalarEncoder.Range(scalar),
            stated);
    }

    /// <summary>
    /// The extent <see cref="CountRules"/> works with of a list as it will be written: its octets for a
    /// null-terminated list, otherwise its elements; null when the octets set for it do not show it.
    /// </summary>
    private long? ExtentOf(WireArrayType array, string path, BuildNode? node) {
        if (node?.Octets is { } octets) {
            return array.Layout == WireArrayLayout.NullTerminatedList ? octets.Length : ElementsIn(array, octets.Length);
        }

        long count = CountOf(array, path, node, out _);
        if (array.Layout != WireArrayLayout.NullTerminatedList) {
            return count;
        }

        // A string never set is written as its terminator alone.
        var textOctets = node?.Children.Sum(text => (text.Octets?.Length ?? array.ElementType.MinimumSize) - (long)array.ElementType.MinimumSize) ?? 0;
        return (count * array.ElementType.MinimumSize) + textOctets + array.TerminatorSize;
    }

    /// <summary>The whole elements <paramref name="length"/> octets of <paramref name="array"/> hold after its own count, where it has one; null when that cannot be told.</summary>
    private static int? ElementsIn(WireArrayType array, int length) {
        var elements = length - array.FirstElementOffset;
        if (elements <= 0) {
            return 0;
        }

        var afterFirst = elements - (array.ElementType.FixedSize ?? int.MaxValue);
        return array.ElementStride is > 0 and { } stride && afterFirst >= 0 && afterFirst % stride == 0 ? (afterFirst / stride) + 1 : null;
    }

    private void ReportCount(WireScalarType scalar, string path, int start, string what, string expected, long? actual) =>
        Report(WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            path,
            scalar.Name,
            $"{Capitalised(FieldPathSyntax.Describe(path))} ({scalar.Name}) {what}.",
            expected: expected,
            actual: actual?.ToString(CultureInfo.InvariantCulture),
            offset: start,
            length: scalar.FixedSize));

    /// <summary>
    /// A variant: the discriminant (as set by path, or the chosen enumerator's first value), then the
    /// chosen alternative's payload at its payload offset, its size written before it where the variant has one. Without a usable choice the variant is
    /// WIRE4006 or WIRE4007 and contributes no octets; a discriminant set by path that selects another
    /// alternative is WIRE5001.
    /// </summary>
    private void Variant(WireVariantType variant, string path, BuildNode? node) {
        if (!VariantChoice.TrySelect(variant, path, _choices, out var alternative, out var chosen, out var error)) {
            Report(error);
            return;
        }

        var start = Position;
        var discriminantPath = FieldPathSyntax.Child(path, variant.DiscriminantName);
        if (node?.Discriminant is { } discriminant) {
            Item(variant.DiscriminantType, discriminantPath, discriminant);
            CheckDiscriminant(variant, discriminantPath, discriminant, alternative, chosen, start);
        } else {
            Discriminant(variant, discriminantPath, chosen);
        }

        // UNVERIFIED: IEEE 1516.2-2010 R9. The payload starts at PayloadOffset, Pad(discriminant size, V), whichever
        // alternative is chosen, and a no-data alternative still has its padding written (implementations agree).
        PadTo(start + alternative.PayloadOffset);
        var payloadStart = Position;
        switch (alternative.Type) {
            case null:
                break;

            case WireRecordType record:
                // The payload's fields sit directly under the variant.
                Fields(record, path, node);
                break;

            default:
                Item(alternative.Type, FieldPathSyntax.Child(path, chosen), node?.Payload);
                break;
        }

        if (variant.HasPayloadSize && !Refused) {
            WritePayloadSize(payloadStart);
        }
    }

    /// <summary>Writes the size of the payload from <paramref name="payloadStart"/> to here over the zeros just before it.</summary>
    private void WritePayloadSize(int payloadStart) {
        var size = new byte[WireVariantType.PayloadSizeSize];
        ScalarEncoder.WriteBits(size, 0, size.Length, Endianness.Big, (ulong)(Position - payloadStart));
        for (var index = 0; index < size.Length; index++) {
            _octets[payloadStart - size.Length + index] = size[index];
        }
    }

    /// <summary>
    /// WIRE5001 when the discriminant set by path selects another alternative than <paramref name="alternative"/>,
    /// the one chosen as <paramref name="chosen"/>, whose payload is written: a decoder would read that
    /// payload as another one. The octets stay as set, so negative tests can still be written.
    /// </summary>
    private void CheckDiscriminant(WireVariantType variant, string path, BuildNode discriminant, WireAlternative alternative, string chosen, int start) {
        var scalar = Discriminants.ScalarOf(variant);
        if (Refused || discriminant.Octets is not { } octets || octets.Length != scalar.FixedSize) {
            return;
        }

        var value = ScalarReader.ReadInteger(octets, 0, scalar);
        if (variant.TryGetAlternative(value, out var selected) && ReferenceEquals(selected, alternative)) {
            return;
        }

        var actual = ScalarReader.Decimal(Discriminants.NumberOf(variant, value), scalar);
        var selects = selected is null ? "no alternative" : $"the alternative '{selected.Name}'";
        Report(WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            path,
            variant.DiscriminantType.Name,
            $"The discriminant of {variant.Name} is set to {actual}, which selects {selects}, but '{chosen}' is chosen and its payload is written; " +
            "a decoder would read the payload as the alternative the discriminant selects.",
            expected: "a value of '" + chosen + "'",
            actual: actual,
            offset: start,
            length: scalar.FixedSize));
    }

    /// <summary>
    /// The discriminant written for the choice <paramref name="chosen"/>: its enumerator's first value
    /// (or, for an integer discriminant, the value it spells), range-checked against the representation.
    /// </summary>
    private void Discriminant(WireVariantType variant, string path, string chosen) {
        var scalar = Discriminants.ScalarOf(variant);
        if (!Discriminants.TryGetValues(variant.DiscriminantType, chosen, out _, out var values)) {
            throw new InvalidOperationException($"The choice '{chosen}' selected an alternative of '{variant.Name}', so it has a value.");
        }

        var value = values[0];
        if (ScalarEncoder.FitsEnumeratorValue(scalar, value)) {
            Append(ScalarEncoder.Integer(scalar, unchecked((ulong)value)));
            return;
        }

        Report(WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            path,
            variant.DiscriminantType.Name,
            $"The value of '{chosen}' does not fit the discriminant of {variant.Name}, so it is written as zeros.",
            expected: ScalarEncoder.Range(scalar),
            actual: ScalarReader.Decimal(value, scalar),
            offset: Position,
            length: scalar.FixedSize));
        AppendZeros(scalar.FixedSize!.Value);
    }

    /// <summary>WIRE5006 for the item of <paramref name="type"/> at <paramref name="path"/>, written from <paramref name="start"/>.</summary>
    private void ReportUnset(WireType type, string path, int start, string what) =>
        Report(WireFinding.ForBuilder(
            WireFindingKind.ValueNotSet,
            path,
            type.Name,
            $"{Capitalised(FieldPathSyntax.Describe(path))} ({type.Name}) {what}.",
            offset: start,
            length: Position - start));

    private void Report(WireFinding finding) => _findings?.Add(finding);

    private void Append(byte[] octets) {
        if (!Refused && !(_tooLong = (long)Position + octets.Length > MaximumLength)) {
            _octets.AddRange(octets);
        }
    }

    private void AppendZeros(long count) {
        if (!Refused && !(_tooLong = Position + count > MaximumLength)) {
            for (var index = 0; index < count; index++) {
                _octets.Add(0);
            }
        }
    }

    /// <summary>Zero padding up to <paramref name="position"/>.</summary>
    private void PadTo(long position) => AppendZeros(position - Position);

    private static string Capitalised(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
}
