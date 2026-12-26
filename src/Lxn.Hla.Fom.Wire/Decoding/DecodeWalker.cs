using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire.Decoding;

/// <summary>
/// One walk over the octets of one value (docs/wire-design.md, "Decoding"), shared by
/// <see cref="WireDecoder.Decode(WireType, byte[], int, int, string?)"/>, which builds the value
/// tree, and <see cref="WireDecoder.Validate"/>, which builds none and allocates nothing on
/// well-formed input.
/// </summary>
/// <remarks>
/// <para>
/// Positions are octets from the start of the range (R1) and are kept in 64 bits. Every item is
/// checked against the octets that remain before it is read, so the walk never reads outside the
/// range, and an array's count is checked against them before anything is allocated for its elements.
/// Elements of no octets pass that check whatever their count, so the work is bounded by items
/// instead: every item below the root counts towards <see cref="WalkItems.Limit"/> per call.
/// </para>
/// <para>
/// Recoverable findings let the walk go on. An unrecoverable one stops it: the item where it
/// stopped becomes one opaque node reaching the end of the range, and every enclosing record, array
/// and variant ends there too. Findings come in walk order, which rises with offset.
/// </para>
/// <para>
/// An item is in tail position when nothing follows it in the value: the root, the last field of a
/// record in tail position, a variant payload in tail position, the last element of an array in
/// tail position and every element of a length-from-buffer array. Only there may padding that would
/// precede nothing be absent (R13); anywhere else the item after it is too short.
/// </para>
/// </remarks>
internal ref struct DecodeWalker {
    private readonly byte[] _data;
    private readonly int _start;
    private readonly long _length;
    private readonly bool _buildsTree;
    private readonly ICollection<WireFinding> _findings;
    private readonly PathTrail _trail;
    private long _itemsWalked;

    /// <summary>True from the first length-from-buffer list of variable-size elements on; such a list ends with the value.</summary>
    private bool _inUncountedList;
    private bool _stopped;

    /// <summary>A walk over <c>data[start .. start + length)</c>.</summary>
    /// <param name="data">The octets.</param>
    /// <param name="start">Where the range starts in <paramref name="data"/>.</param>
    /// <param name="length">The octets in the range.</param>
    /// <param name="buildsTree">True to build value nodes; they then refer to <paramref name="data"/>, which must be the decode's own copy starting at 0.</param>
    /// <param name="findings">Where findings are added, in walk order.</param>
    public DecodeWalker(byte[] data, int start, int length, bool buildsTree, ICollection<WireFinding> findings) {
        _data = data;
        _start = start;
        _length = length;
        _buildsTree = buildsTree;
        _findings = findings;
        _trail = PathTrail.Start();

        // The root is not an item: counting starts below it.
        _itemsWalked = -1;
        _inUncountedList = false;
        _stopped = false;
        HasErrors = false;
    }

    /// <summary>True once an error finding has been added.</summary>
    public bool HasErrors { get; private set; }

    /// <summary>Walks a whole value of <paramref name="type"/>; paths start with <paramref name="rootName"/> when it is given.</summary>
    /// <param name="type">The value's type.</param>
    /// <param name="rootName">The root path, or null for relative paths.</param>
    /// <param name="consumedLength">The octets the value occupies; after a stop, the whole range.</param>
    /// <returns>The root node, or null when the walk builds no tree.</returns>
    public WireValue? WalkRoot(WireType type, string? rootName, out int consumedLength) {
        if (rootName is not null) {
            _trail.PushName(rootName);
        }

        // UNVERIFIED: IEEE 1516.2-2010 R1. Offsets and padding are measured from the start of the value,
        // where this walk starts (implementations agree).
        var value = Item(type, 0, tail: true, out var end);
        if (!_stopped && end < _length) {
            // Policy R12: octets after the root value are a warning and do not stop the walk.
            Report(WireFindingKind.TrailingBytes, end, _length - end, type,
                $"The {type.Name} value ends after {end} octets, but {_length - end} more octets follow it.",
                OctetText.Octets(end), OctetText.Octets(_length));
        }

        consumedLength = (int)(_stopped ? _length : end);
        return value;
    }

    /// <summary>Releases the walk's path trail for the next walk on this thread; call once the walk is over.</summary>
    public readonly void Release() => _trail.Release();

    /// <summary>
    /// Walks one item that starts (after its padding) at <paramref name="start"/>; <paramref name="tail"/>
    /// is true when it is in tail position. <paramref name="end"/> is where the next item is laid out
    /// from, which lies past the range when padding the value ends inside precedes something.
    /// <paramref name="extent"/> is what the record around it says of its length: the element count of a
    /// list another field counts, or the octets of a padding field or a null-terminated list.
    /// </summary>
    private WireValue? Item(WireType type, long start, bool tail, out long end, long? extent = null) {
        if (start > _length) {
            // The range ended inside the padding before this item, or before the terminator of a string before
            // it: the finding covers what is absent there and the item, from where the range ends.
            Report(WireFindingKind.TooShort, _length, start - _length + type.MinimumSize, type,
                $"The value ends before this {type.Name} value starts.",
                OctetText.Octets(type.MinimumSize), OctetText.Octets(0));
            end = _length;
            return Stop(type, start);
        }

        if (++_itemsWalked > WalkItems.Limit) {
            end = _length;
            return LimitExceeded(type, start, "more than " + WalkItems.Limit.ToString(CultureInfo.InvariantCulture) + " items");
        }

        switch (type) {
            case WireScalarType scalar:
                return Fits(scalar, start, scalar.FixedSize!.Value, out end, out var stopped) ? Leaf(scalar, start, end, null) : stopped;

            case WireEnumType enumeration:
                return Enumeration(enumeration, start, out end);

            case WireStringType text:
                return CharacterString(text, start, tail, out end);

            case WireArrayType { Layout: WireArrayLayout.PaddingToBoundary } padding:
                return PaddingField(padding, start, extent ?? 0, tail, out end);

            case WireArrayType { Layout: WireArrayLayout.NullTerminatedList } list:
                // On its own it takes the rest of the value.
                return TerminatedList(list, start, extent ?? _length - start, out end);

            case WireArrayType array when extent is { } count:
                return ListOfCount(array, start, count, tail, out end);

            case WireArrayType array:
                return Array(array, start, tail, out end);

            case WireRecordType record:
                var fields = _buildsTree ? new List<WireValue>(record.Fields.Count) : null;
                end = Fields(record, start, start, tail, fields);
                return Aggregate(record, start, end, fields);

            case WireVariantType variant:
                return Variant(variant, start, tail, out end);

            case WireUnresolvedType unresolved:
                Report(WireFindingKind.UnresolvedType, start, _length - start, unresolved,
                    $"The type {DisplayName(unresolved)} cannot be laid out ({unresolved.Reason}), so the rest of the value is opaque: {unresolved.Message}",
                    null, null, FindingSeverity.OfUnresolved(unresolved.Reason));
                end = _length;
                return Stop(unresolved, start);

            default:
                throw new InvalidOperationException($"The decoder has no rule for a {type.Kind} type.");
        }
    }

    /// <summary>An enumeration value: its representation, then the membership check (WIRE3001) when the values are known.</summary>
    private WireValue? Enumeration(WireEnumType enumeration, long start, out long end) {
        var representation = enumeration.Representation;
        if (!Fits(enumeration, start, representation.FixedSize!.Value, out end, out var stopped)) {
            return stopped;
        }

        // UNVERIFIED: IEEE 1516.2-2010 R4. An enumeration is encoded as its representation (implementations agree).
        var value = ReadInteger(representation, start);
        if (!enumeration.TryGetEnumerator(value, out var enumerator) && enumeration.HasKnownValues) {
            // R5 policy for HLAboolean: a value other than 0 and 1 is reported like any other, and decoding goes on.
            var actual = ScalarReader.Decimal(value, representation);
            Report(WireFindingKind.EnumValueNotInFom, start, end - start, enumeration,
                $"The value {actual} is not an enumerator of {enumeration.Name}.",
                enumeration.EnumeratorList,
                actual);
        }

        return Leaf(enumeration, start, end, enumerator);
    }

    /// <summary>A string: a null-terminated one, or an HLAASCIIstring or HLAunicodeString, a count, then that many characters (R8, R10, R11).</summary>
    private WireValue? CharacterString(WireStringType text, long start, bool tail, out long end) {
        if (text.Layout == WireArrayLayout.NullTerminated) {
            return NullTerminatedString(text, start, tail, out end);
        }

        if (!TryReadCount(text, start, out var count, out end, out var stopped) || !CountFits(text, start, count, out end, out stopped)) {
            return stopped;
        }

        CheckCardinality(text, start, ArrayGeometry.CountSize, count);
        var first = start + text.FirstElementOffset;
        var afterCount = start + ArrayGeometry.CountSize;
        if (count == 0) {
            end = Padding(afterCount, first, text, precedesNothing: tail);
            return TextLeaf(text, start, end, 0, "");
        }

        Padding(afterCount, first, text, precedesNothing: false);
        end = first + ((long)count * text.ElementType.FixedSize!.Value);

        // UNVERIFIED: IEEE 1516.2-2010 R10 and R11. HLAASCIIstring text is Latin-1 and HLAunicodeString text
        // UTF-16BE without a byte order mark (implementations agree; the layouts are verified).
        var decoded = text.TextEncoding == WireTextEncoding.Latin1 ? Latin1Text(first, count) : Utf16Text(text, first, count);
        return TextLeaf(text, start, end, count, decoded);
    }

    /// <summary>
    /// A null-terminated string: characters up to the first zero octet, which ends it and is not counted;
    /// WIRE3005 when the value ends first, with the string ending past the range unless nothing follows it,
    /// so an item after it is too short. A terminator missing before a later zero octet cannot be told.
    /// </summary>
    private WireValue? NullTerminatedString(WireStringType text, long start, bool tail, out long end) {
        var terminator = start;
        while (terminator < _length && At(terminator) != 0) {
            terminator++;
        }

        var count = (int)(terminator - start);
        CheckCardinality(text, start, count, count);
        end = terminator + text.TerminatorSize;
        if (terminator == _length) {
            Report(WireFindingKind.StringNotTerminated, terminator, text.TerminatorSize, text,
                $"The {text.Name} value ends after {count} characters without the zero octet that ends the text.",
                "00", null);
            end = tail ? _length : end;
        }

        return TextLeaf(text, start, end, count, Latin1Text(start, count));
    }

    /// <summary>Latin-1 text of <paramref name="count"/> octets; null when the walk builds no tree.</summary>
    private string? Latin1Text(long first, int count) {
        if (!_buildsTree) {
            return null;
        }

        var characters = new char[count];
        for (var index = 0; index < count; index++) {
            characters[index] = (char)At(first + index);
        }

        return new string(characters);
    }

    /// <summary>
    /// UTF-16BE text of <paramref name="count"/> code units: a leading byte order mark is left out
    /// (WIRE3004) and each lone surrogate becomes U+FFFD (WIRE3003). Null when the walk builds no tree.
    /// </summary>
    private string? Utf16Text(WireStringType text, long first, int count) {
        var characters = _buildsTree ? new char[count] : null;
        var written = 0;
        var index = 0;
        if (Unit(first) == ScalarReader.ByteOrderMark) {
            // Policy: tolerated with a warning; the count as written includes it (that encoder counts it).
            Report(WireFindingKind.ByteOrderMarkPresent, first, sizeof(char), text,
                $"The {text.Name} value starts with the byte order mark FE FF, which the standard encoding does not write; the text leaves it out.",
                null, "feff");
            index = 1;
        }

        for (; index < count; index++) {
            var unit = Unit(first + (2L * index));
            if (char.IsHighSurrogate(unit) && index + 1 < count && char.IsLowSurrogate(Unit(first + (2L * (index + 1))))) {
                if (characters is not null) {
                    characters[written++] = unit;
                    characters[written++] = Unit(first + (2L * (index + 1)));
                }

                index++;
                continue;
            }

            if (char.IsSurrogate(unit)) {
                Report(WireFindingKind.InvalidString, first + (2L * index), sizeof(char), text,
                    $"Code unit {index} of the {text.Name} value is a lone UTF-16 surrogate; the text holds U+FFFD instead.",
                    "a character or a surrogate pair", ((int)unit).ToString("x4", CultureInfo.InvariantCulture));
                unit = '\uFFFD';
            }

            if (characters is not null) {
                characters[written++] = unit;
            }
        }

        return characters is null ? null : new string(characters, 0, written);
    }

    /// <summary>An array other than a string, by its layout.</summary>
    private WireValue? Array(WireArrayType array, long start, bool tail, out long end) {
        switch (array.Layout) {
            case WireArrayLayout.Fixed:
                return FixedArray(array, start, tail, out end);

            case WireArrayLayout.VariableCounted:
                if (!TryReadCount(array, start, out var count, out end, out var stopped) || !CountFits(array, start, count, out end, out stopped)) {
                    return stopped;
                }

                CheckCardinality(array, start, ArrayGeometry.CountSize, count);
                var afterCount = start + ArrayGeometry.CountSize;
                if (count == 0) {
                    end = Padding(afterCount, start + array.FirstElementOffset, array, precedesNothing: tail);
                    return Aggregate(array, start, end, _buildsTree ? new List<WireValue>() : null, countAsWritten: 0);
                }

                // UNVERIFIED: IEEE 1516.2-2010 R8. After the count, padding to the element boundary, which
                // element [0] owns (implementations agree).
                return CountedElements(array, start, afterCount, count, count, tail, out end);

            default:
                return array.ElementStride is { } stride
                    ? StridedLengthFromBuffer(array, start, stride, tail, out end)
                    : VariableLengthFromBuffer(array, start, tail, out end);
        }
    }

    /// <summary>
    /// Convention "RPR padding": a field that is <paramref name="length"/> octets of padding itself, as many
    /// as bring the next field to its boundary; at the very end of the value they may be absent, as any
    /// padding (R13). On its own it starts on every boundary, so it is empty.
    /// </summary>
    private WireValue? PaddingField(WireArrayType array, long start, long length, bool tail, out long end) {
        end = Padding(start, start + length, array, precedesNothing: tail);
        return Aggregate(array, start, end, _buildsTree ? new List<WireValue>() : null);
    }

    /// <summary>
    /// A list whose element count, <paramref name="count"/>, an earlier field of the record gives: WIRE2004
    /// and a stop when the octets that remain cannot hold that many elements.
    /// </summary>
    private WireValue? ListOfCount(WireArrayType array, long start, long count, bool tail, out long end) {
        if (!CountFits(array, start, count, 0, _length - start, out end, out var stopped)) {
            return stopped;
        }

        CheckCardinality(array, start, 0, count);
        return CountedElements(array, start, start, count, unchecked((int)count), tail, out end);
    }

    /// <summary>
    /// RPR FOM 1.0 note 5: null-terminated strings in <paramref name="length"/> octets, the last of which is
    /// the zero octet that ends the list. WIRE2001 when fewer octets remain, and WIRE2011 when the last
    /// octet is not zero or the list ends before it, all with a stop. A length of 0, or strings that fill
    /// it, lack only that last octet: WIRE3005, and the walk goes on after the length.
    /// </summary>
    private WireValue? TerminatedList(WireArrayType list, long start, long length, out long end) {
        if (!Fits(list, start, length, out end, out var stopped)) {
            return stopped;
        }

        var last = end - 1;
        if (length > 0 && At(last) != 0) {
            ReportListLength(list, last, $"does not end with a zero octet after the {length} octets its length gives");
            end = _length;
            return Stop(list, start);
        }

        // The last octet is zero, so no string runs past it.
        var elements = _buildsTree ? new List<WireValue>() : null;
        var position = start;
        var count = 0;
        while (position < last && !_stopped) {
            _trail.PushIndex(count);
            var isEndOfList = At(position) == 0;
            var element = isEndOfList ? Stop(list.ElementType, position) : Item(list.ElementType, position, tail: false, out position);
            _trail.Pop();
            elements?.Add(element!);
            if (isEndOfList) {
                ReportListLength(list, position, $"ends after {position + 1 - start} octets, but its length gives {length}");
            } else {
                count++;
            }
        }

        if (!_stopped && position != last) {
            Report(WireFindingKind.StringNotTerminated, end, 0, list,
                $"The {list.Name} value has {count} strings in the {length} octets its length gives, without the zero octet that ends the list.",
                "00", null);
        }

        end = _stopped ? _length : end;
        return Aggregate(list, start, end, elements, count);
    }

    /// <summary>WIRE2011 for the octet at <paramref name="offset"/>, where a null-terminated list and its length disagree.</summary>
    private void ReportListLength(WireArrayType list, long offset, string what) =>
        Report(WireFindingKind.PayloadSizeMismatch, offset, 1, list,
            $"The {list.Name} value {what}; the rest of the value is opaque.",
            null, OctetText.Hex(_data, Index(offset), 1));

    /// <summary>
    /// An HLAfixedArray: WIRE2001 and a stop when the octets that remain cannot hold its minimum
    /// size, checked in 64 bits before any element is walked or counted towards the item limit.
    /// </summary>
    private WireValue? FixedArray(WireArrayType array, long start, bool tail, out long end) =>
        Fits(array, start, array.MinimumSize, out end, out var stopped)
            ? CountedElements(array, start, start, array.FixedCount!.Value, countAsWritten: null, tail, out end)
            : stopped;

    /// <summary>
    /// <paramref name="count"/> elements of an array starting at <paramref name="arrayStart"/>, the
    /// first after padding from <paramref name="position"/>; WIRE2010 instead when they would take the
    /// walk past <see cref="WalkItems.Limit"/>.
    /// </summary>
    private WireValue? CountedElements(WireArrayType array, long arrayStart, long position, long count, int? countAsWritten, bool tail, out long end) {
        if (!WithinItemLimit(array, arrayStart, count, out var stopped)) {
            end = _length;
            return stopped;
        }

        var elements = WalkElements(array, arrayStart, position, count, tail, out end);
        return Aggregate(array, arrayStart, end, elements, countAsWritten);
    }

    /// <summary>
    /// A length-from-buffer array of fixed-size elements: as many whole elements as the rest of the
    /// value holds, then WIRE2007 for any octets left over, unless they are the padding of the last element.
    /// </summary>
    private WireValue? StridedLengthFromBuffer(WireArrayType array, long start, int stride, bool tail, out long end) {
        var remaining = _length - start;
        var size = array.ElementType.FixedSize!.Value;
        if (remaining > 0 && stride == 0) {
            // Elements of no octets: the rest of the value holds any number of them.
            end = _length;
            return LimitExceeded(array, start, "unbounded");
        }

        var count = stride == 0 || remaining < size ? 0 : ((remaining - size) / stride) + 1;
        CheckCardinality(array, start, remaining, count);
        if (!WithinItemLimit(array, start, count, out var stopped)) {
            end = _length;
            return stopped;
        }

        var elements = WalkElements(array, start, start, count, tail, out end);
        if (!_stopped && count > 0 && _length - end == stride - size) {
            end = PaddingAfterLast(array, end);
        }

        if (!_stopped && end < _length) {
            var partial = PartialElement(array, (int)count, end);
            elements?.Add(partial!);
            end = _length;
        }

        return Aggregate(array, start, end, elements, (int)count);
    }

    /// <summary>
    /// A length-from-buffer array of variable-size elements: elements one after another until the
    /// value ends. The count is known only as they are walked, so WIRE2006 is reported where it
    /// becomes known, keeping findings in offset order: at the first element past the cardinality's
    /// maximum, or where the array ends short of its minimum. Each element may be the last, so each
    /// is in tail position when the array is. An element of no octets is WIRE2010 for the array, as
    /// for fixed-size elements of no octets: the rest of the value holds any number of them. Octets that
    /// only bring the end of the value to the element boundary are the padding of the last element.
    /// </summary>
    private WireValue? VariableLengthFromBuffer(WireArrayType array, long start, bool tail, out long end) {
        var element = array.ElementType;
        var elements = _buildsTree ? new List<WireValue>() : null;
        var position = start;
        var count = 0;
        _inUncountedList = true;
        while (!_stopped && position < _length) {
            var elementStart = Alignment.StartOf(start, position, element.Boundary, array.IsPacked);
            if (count > 0 && elementStart == _length) {
                position = PaddingAfterLast(array, position);
                break;
            }

            if (elementStart + element.MinimumSize > _length) {
                var partial = PartialElement(array, count, position);
                elements?.Add(partial!);
                break;
            }

            _trail.PushIndex(count);
            Padding(position, elementStart, element, precedesNothing: false);
            _trail.Pop();
            if (count == array.Cardinality.Maximum) {
                ReportCardinality(array, elementStart, _length - elementStart, "more than " + count.ToString(CultureInfo.InvariantCulture));
            }

            _trail.PushIndex(count);
            var value = Item(element, elementStart, tail, out position);
            _trail.Pop();
            if (!_stopped && position == elementStart) {
                end = _length;
                return LimitExceeded(array, start, "unbounded");
            }

            elements?.Add(value!);
            count++;
        }

        if (!_stopped && count < array.Cardinality.Minimum) {
            ReportCardinality(array, position, 0, count.ToString(CultureInfo.InvariantCulture));
        }

        end = _stopped ? _length : position;
        return Aggregate(array, start, end, elements, count);
    }

    /// <summary>
    /// The octets from <paramref name="from"/> to the end of the value, the padding after the last element of a
    /// length-from-buffer array, which belong to it: WIRE2003 when one is not zero. GRIM 6.8.5.1 counts them in
    /// the size of a <c>RPRlengthlessArray</c>, while R7, to which it refers for the padding, has none there, so a
    /// value may end with or without them. Returns the end of the value.
    /// </summary>
    private long PaddingAfterLast(WireArrayType array, long from) {
        if (!AllZero(from, _length)) {
            Report(WireFindingKind.NonZeroPadding, from, _length - from, array,
                $"The {_length - from} octets of padding after the last element of this {array.Name} value are not all zero.",
                OctetText.Zeros(_length - from), OctetText.Hex(_data, Index(from), (int)(_length - from)));
        }

        return _length;
    }

    /// <summary>
    /// Walks <paramref name="count"/> elements of the array at <paramref name="arrayStart"/>, the first at its
    /// first element offset, after padding from <paramref name="position"/>, each later one on the element
    /// boundary, or right after the one before it in a packed array; the list of element nodes, or null when the walk builds no tree.
    /// The last element is in tail position when the array is.
    /// </summary>
    private List<WireValue>? WalkElements(WireArrayType array, long arrayStart, long position, long count, bool tail, out long end) {
        var element = array.ElementType;

        // Sized from octets already checked to be there; elements of no octets grow the list as they are walked.
        var elements = _buildsTree ? new List<WireValue>(element.MinimumSize > 0 ? (int)Math.Min(count, _length) : 0) : null;
        for (var index = 0; index < count && !_stopped; index++) {
            // UNVERIFIED: IEEE 1516.2-2010 R7. Each element starts on the element boundary, so the stride is the
            // element size padded to it, with nothing after the last element (implementations agree).
            var elementStart = index == 0
                ? arrayStart + array.FirstElementOffset
                : Alignment.StartOf(arrayStart, position, element.Boundary, array.IsPacked);
            _trail.PushIndex(index);
            Padding(position, elementStart, element, precedesNothing: false);
            var value = Item(element, elementStart, tail && index == count - 1, out position);
            _trail.Pop();
            elements?.Add(value!);
        }

        end = _stopped ? _length : position;
        return elements;
    }

    /// <summary>
    /// The fields of <paramref name="record"/>, the first at <paramref name="recordStart"/> after
    /// padding from <paramref name="paddingFrom"/> (a variant payload's; otherwise the same position),
    /// each later one padded to its boundary unless the record is packed. The last field is in tail position when the record is.
    /// Returns where the last field ends.
    /// </summary>
    private long Fields(WireRecordType record, long paddingFrom, long recordStart, bool tail, List<WireValue>? children) {
        var position = paddingFrom;
        var fields = record.Fields;
        for (var index = 0; index < fields.Count; index++) {
            var field = fields[index];

            // UNVERIFIED: IEEE 1516.2-2010 R6. Padding before each field to that field's boundary and none after
            // the last field (implementations agree, beyond the verified trailing padding). The field owns it.
            var fieldStart = index == 0 ? recordStart : Alignment.StartOf(recordStart, position, field.Type.Boundary, record.IsPacked);
            _trail.PushName(field.Name);
            Padding(position, fieldStart, field.Type, precedesNothing: false);
            var extent = field.Type is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary } padding ? padding.PaddingLengthAt(recordStart, fieldStart)
                : field.CountFieldIndex is { } counter ? CountRules.ExtentOf(field.CountRule, CountIn(fields[counter], recordStart))
                : (long?)null;
            var value = Item(field.Type, fieldStart, tail && index == fields.Count - 1, out position, extent);
            _trail.Pop();
            children?.Add(value!);
            if (_stopped) {
                return _length;
            }
        }

        return position;
    }

    /// <summary>The value of <paramref name="counter"/>, a count field already walked, in the record at <paramref name="recordStart"/>.</summary>
    private readonly long CountIn(WireField counter, long recordStart) =>
        ReadInteger((WireScalarType)counter.Type, recordStart + counter.Offset!.Value);

    /// <summary>
    /// A variant: the discriminant, then the payload of the alternative it selects at the payload
    /// offset; WIRE3002 and a stop when it selects none, unless it may carry no data
    /// (<see cref="EndsWithoutAlternative"/>). The payload is in tail position when the variant is.
    /// </summary>
    private WireValue? Variant(WireVariantType variant, long start, bool tail, out long end) {
        var children = _buildsTree ? new List<WireValue>() : null;
        _trail.PushName(variant.DiscriminantName);
        var discriminant = Item(variant.DiscriminantType, start, tail: false, out var discriminantEnd);
        _trail.Pop();
        children?.Add(discriminant!);
        if (_stopped) {
            end = _length;
            return Aggregate(variant, start, end, children);
        }

        var scalar = Discriminants.ScalarOf(variant);
        var value = ReadInteger(scalar, start);
        if (variant.HasPayloadSize) {
            return SizedVariant(variant, scalar, value, start, tail, children, out end);
        }

        if (!variant.TryGetAlternative(value, out var alternative)) {
            if (tail && EndsWithoutAlternative(variant, value, start, out var enumerator)) {
                return NoAlternativeDefined(variant, enumerator, start, discriminantEnd, children, out end);
            }

            end = _length;
            return NoMatchingAlternative(variant, scalar, value, start, discriminantEnd, children);
        }

        // UNVERIFIED: IEEE 1516.2-2010 R9. The payload starts at PayloadOffset, Pad(discriminant size, V) unless an
        // HLA 1.3 FOM lists another, whichever alternative is chosen, and a no-data alternative still has its padding written (implementations agree).
        end = Payload(variant, alternative, scalar, value, discriminantEnd, start + alternative.PayloadOffset, tail, children);
        return Aggregate(variant, start, _stopped ? _length : end, children, alternative: alternative);
    }

    /// <summary>
    /// The payload of <paramref name="alternative"/> at <paramref name="payloadStart"/>, after padding from
    /// <paramref name="paddingFrom"/>; its nodes are added to <paramref name="children"/>. Returns where it ends.
    /// </summary>
    private long Payload(
        WireVariantType variant,
        WireAlternative alternative,
        WireScalarType scalar,
        long value,
        long paddingFrom,
        long payloadStart,
        bool tail,
        List<WireValue>? children) {
        switch (alternative.Type) {
            case WireRecordType { Fields.Count: > 0 } record:
                // The payload's fields sit directly under the variant; the first owns the padding.
                return Fields(record, paddingFrom, payloadStart, tail, children);

            case null or WireRecordType:
                // No data: the variant owns the padding, which may be absent at the end of the value (R13).
                return Padding(paddingFrom, payloadStart, variant, precedesNothing: tail);

            default:
                PushPayloadName(variant, scalar, value);
                Padding(paddingFrom, payloadStart, alternative.Type, precedesNothing: false);
                var payload = Item(alternative.Type, payloadStart, tail, out var end);
                _trail.Pop();
                children?.Add(payload!);
                return end;
        }
    }

    /// <summary>
    /// The rest of a <c>RPRextendedVariantRecord</c> after its discriminant: the payload's size, then the
    /// payload. A size that does not fit the octets that remain is WIRE2001, one the payload does not have
    /// WIRE2011, both with a stop. The size lets the walk pass over a payload no alternative describes.
    /// </summary>
    private WireValue? SizedVariant(WireVariantType variant, WireScalarType scalar, long value, long start, bool tail, List<WireValue>? children, out long end) {
        var payloadStart = start + variant.PayloadOffset;
        var sizeStart = payloadStart - WireVariantType.PayloadSizeSize;
        end = _length;
        if (payloadStart > _length) {
            Report(WireFindingKind.TooShort, sizeStart, WireVariantType.PayloadSizeSize, variant,
                $"The {variant.Name} value ends inside the payload size after its discriminant.",
                OctetText.Octets(WireVariantType.PayloadSizeSize), OctetText.Octets(_length - sizeStart));
            return StopInside(variant, start, sizeStart, children);
        }

        var size = unchecked((uint)ScalarReader.ReadInt32BigEndian(_data, Index(sizeStart)));
        var payloadEnd = payloadStart + size;
        if (payloadEnd > _length) {
            Report(WireFindingKind.TooShort, payloadStart, size, variant,
                $"The {variant.Name} value states a payload of {size} octets, but only {_length - payloadStart} remain.",
                OctetText.Octets(size), OctetText.Octets(_length - payloadStart));
            return StopInside(variant, start, payloadStart, children);
        }

        if (!variant.TryGetAlternative(value, out var alternative)) {
            end = payloadEnd;
            return SkippedPayload(variant, scalar, value, start, payloadStart, payloadEnd, children);
        }

        var expected = alternative.Type is null ? 0 : alternative.Type.FixedSize;
        if (expected is { } fixedSize && fixedSize != size) {
            ReportPayloadSize(variant, sizeStart, WireVariantType.PayloadSizeSize, fixedSize, size);
            return StopInside(variant, start, payloadStart, children);
        }

        // Only a payload the value ends with is in tail position, whatever the size says follows it.
        end = Payload(variant, alternative, scalar, value, payloadStart, payloadStart, tail && payloadEnd == _length, children);
        if (!_stopped && end != payloadEnd) {
            var read = end - payloadStart;
            var stoppedAt = InRange(end);
            end = _length;
            ReportPayloadSize(variant, stoppedAt, 0, read, size);
            return StopInside(variant, start, stoppedAt, children);
        }

        return Aggregate(variant, start, _stopped ? _length : end, children, alternative: alternative);
    }

    private void ReportPayloadSize(WireVariantType variant, long offset, long length, long actualSize, long statedSize) =>
        Report(WireFindingKind.PayloadSizeMismatch, offset, length, variant,
            $"The {variant.Name} value states a payload of {statedSize} octets, but the payload its discriminant selects takes {actualSize}; the rest of the value is opaque.",
            OctetText.Octets(actualSize), OctetText.Octets(statedSize));

    /// <summary>
    /// A sized payload no alternative describes, kept as one opaque node; the walk goes on after it. A value
    /// the FOM does not declare is already WIRE3001. A declared enumerator is WIRE3006 when its payload is
    /// empty; anything else is WIRE3002.
    /// </summary>
    private WireValue? SkippedPayload(
        WireVariantType variant,
        WireScalarType scalar,
        long value,
        long start,
        long payloadStart,
        long payloadEnd,
        List<WireValue>? children) {
        var discriminantSize = scalar.FixedSize!.Value;
        var enumeration = variant.DiscriminantType as WireEnumType;
        EnumeratorValue? enumerator = null;
        if (enumeration?.TryGetEnumerator(value, out enumerator) == true && payloadEnd == payloadStart) {
            ReportNoAlternative(variant, enumerator!, start, discriminantSize, "its payload is empty");
        } else if (enumeration is null || enumerator is not null) {
            ReportNoMatch(variant, scalar, value, start, discriminantSize, $"its {payloadEnd - payloadStart} payload octets are skipped");
        }

        if (payloadEnd > payloadStart) {
            children?.Add(OpaqueRest(variant, payloadStart, payloadEnd));
        }

        return Aggregate(variant, start, payloadEnd, children);
    }

    /// <summary>
    /// True when <paramref name="value"/> is an enumerator the FOM declares without giving it an
    /// alternative and the value ends in the padding after it, or has nothing but zero octets after it.
    /// No source says what follows such an enumerator, so any other octet makes it WIRE3002. In a list
    /// without a count, zeros could be further elements, so there the value must end with the padding.
    /// </summary>
    private readonly bool EndsWithoutAlternative(WireVariantType variant, long value, long start, [NotNullWhen(true)] out EnumeratorValue? enumerator) {
        enumerator = null;
        var afterDiscriminant = start + variant.DiscriminantType.FixedSize!.Value;
        return (_length <= start + variant.PayloadOffset || (!_inUncountedList && AllZero(afterDiscriminant, _length))) &&
               variant.DiscriminantType is WireEnumType enumeration &&
               enumeration.TryGetEnumerator(value, out enumerator);
    }

    /// <summary>
    /// WIRE3006 on the discriminant, then the padding after it, which the variant owns, and any zero octets
    /// up to the end of the value: a variant with no data.
    /// </summary>
    private WireValue? NoAlternativeDefined(
        WireVariantType variant,
        EnumeratorValue enumerator,
        long start,
        long discriminantEnd,
        List<WireValue>? children,
        out long end) {
        var payloadStart = start + variant.PayloadOffset;
        ReportNoAlternative(variant, enumerator, start, discriminantEnd - start,
            _length > payloadStart ? $"only {_length - payloadStart} zero octets follow" : "the value ends here");
        Padding(discriminantEnd, payloadStart, variant, precedesNothing: true);
        end = _length;
        return Aggregate(variant, start, end, children);
    }

    private void ReportNoAlternative(WireVariantType variant, EnumeratorValue enumerator, long start, long discriminantSize, string why) {
        _trail.PushName(variant.DiscriminantName);
        Report(WireFindingKind.NoAlternativeDefined, start, discriminantSize, variant.DiscriminantType,
            $"The FOM declares '{enumerator.Name}' but gives {variant.Name} no alternative for it; {why}, so it is read as carrying no data.",
            null, enumerator.Name);
        _trail.Pop();
    }

    /// <summary>WIRE3002 on the discriminant, then a stop: the rest of the value after the discriminant is opaque.</summary>
    private WireValue? NoMatchingAlternative(
        WireVariantType variant,
        WireScalarType scalar,
        long value,
        long start,
        long discriminantEnd,
        List<WireValue>? children) {
        ReportNoMatch(variant, scalar, value, start, discriminantEnd - start, "the rest of the value is opaque");
        return StopInside(variant, start, discriminantEnd, children);
    }

    private void ReportNoMatch(WireVariantType variant, WireScalarType scalar, long value, long start, long discriminantSize, string outcome) {
        var actual = ScalarReader.Decimal(Discriminants.NumberOf(variant, value), scalar);
        _trail.PushName(variant.DiscriminantName);
        Report(WireFindingKind.NoMatchingAlternative, start, discriminantSize, variant.DiscriminantType,
            $"The discriminant value {actual} selects no alternative of {variant.Name}, which has no HLAother alternative; {outcome}.",
            variant.SelectingNames,
            actual);
        _trail.Pop();
    }

    /// <summary>Stops the walk inside a variant: everything from <paramref name="from"/> on becomes one opaque node under it.</summary>
    private WireValue? StopInside(WireVariantType variant, long start, long from, List<WireValue>? children) {
        _stopped = true;
        children?.Add(OpaqueRest(variant, from, _length));
        return Aggregate(variant, start, _length, children);
    }

    /// <summary>The octets <c>[from, to)</c> of a variant, not interpreted, at the variant's own path.</summary>
    private readonly WireValue OpaqueRest(WireVariantType variant, long from, long to) =>
        new(variant, _trail.Render(), null, _data, (int)from, (int)(to - from), isOpaque: true);

    /// <summary>Steps to a non-record payload, named by the decoded discriminant's enumerator, or its value when none names it.</summary>
    private void PushPayloadName(WireVariantType variant, WireScalarType scalar, long value) {
        if (variant.DiscriminantType is WireEnumType enumeration && enumeration.TryGetEnumerator(value, out var enumerator)) {
            _trail.PushName(enumerator.Name);
        } else {
            _trail.PushNumber(Discriminants.NumberOf(variant, value), !ScalarReader.IsSigned(scalar));
        }
    }

    /// <summary>
    /// Reads an array's <c>HLAinteger32BE</c> count at <paramref name="start"/>: WIRE2001 when it is
    /// cut off, WIRE2005 when it is negative, both with a stop.
    /// </summary>
    private bool TryReadCount(WireArrayType array, long start, out int count, out long end, out WireValue? stopped) {
        count = 0;
        if (!Fits(array, start, ArrayGeometry.CountSize, out end, out stopped)) {
            return false;
        }

        // UNVERIFIED: IEEE 1516.2-2010 R8. The count is an HLAinteger32BE (implementations agree).
        count = ScalarReader.ReadInt32BigEndian(_data, Index(start));
        if (count >= 0) {
            return true;
        }

        Report(WireFindingKind.NegativeCount, start, ArrayGeometry.CountSize, array,
            $"The {array.Name} value has a count of {count}, which is below zero.",
            "0 or more", count.ToString(CultureInfo.InvariantCulture));
        end = _length;
        stopped = Stop(array, start);
        return false;
    }

    /// <summary>
    /// WIRE2004 and a stop when <paramref name="count"/> elements need more octets than remain,
    /// checked in 64 bits before anything is allocated for them. An empty array needs only its count,
    /// whose padding may be absent (R13).
    /// </summary>
    private bool CountFits(WireArrayType array, long start, int count, out long end, out WireValue? stopped) =>
        CountFits(array, start, count, ArrayGeometry.CountSize, ArrayGeometry.CountSize, out end, out stopped);

    /// <summary>
    /// The same for a count of at most 32 bits read from anywhere: <paramref name="countSize"/> is the
    /// octets it takes in the array itself, <paramref name="findingLength"/> the length WIRE2004 reports.
    /// </summary>
    private bool CountFits(WireArrayType array, long start, long count, int countSize, long findingLength, out long end, out WireValue? stopped) {
        end = start + countSize;
        stopped = null;
        if (count == 0) {
            return true;
        }

        var element = array.ElementType;
        var span = array.ElementStride is { } stride
            ? ((count - 1L) * stride) + element.FixedSize!.Value
            : count * (long)element.MinimumSize;
        var needed = array.FirstElementOffset + span;
        if (start + needed <= _length) {
            return true;
        }

        Report(WireFindingKind.CountExceedsRemaining, start, findingLength, array,
            $"The {array.Name} value has a count of {count}, which needs {needed} octets, but only {_length - start} remain.",
            OctetText.Octets(needed), OctetText.Octets(_length - start));
        end = _length;
        stopped = Stop(array, start);
        return false;
    }

    /// <summary>WIRE2006 when <paramref name="count"/> lies outside the array's cardinality bounds; decoding goes on.</summary>
    private void CheckCardinality(WireArrayType array, long offset, long length, long count) {
        if (count < array.Cardinality.Minimum || count > array.Cardinality.Maximum) {
            ReportCardinality(array, offset, length, count.ToString(CultureInfo.InvariantCulture));
        }
    }

    private void ReportCardinality(WireArrayType array, long offset, long length, string count) =>
        Report(WireFindingKind.CountOutsideCardinality, offset, length, array,
            $"The {array.Name} value has {count} elements, outside its cardinality '{array.Cardinality.Text}'.",
            array.Cardinality.Text, count);

    /// <summary>
    /// WIRE2010 and a stop, before any element is walked, when <paramref name="count"/> elements and
    /// the items each holds at least would take the walk past <see cref="WalkItems.Limit"/>. The
    /// elements count as they are walked.
    /// </summary>
    private bool WithinItemLimit(WireArrayType array, long start, long count, out WireValue? stopped) {
        var items = count * (1L + array.ElementType.ItemsBelow);
        if (items <= WalkItems.Limit - _itemsWalked) {
            stopped = null;
            return true;
        }

        stopped = LimitExceeded(array, start, (_itemsWalked + items).ToString(CultureInfo.InvariantCulture) + " items");
        return false;
    }

    /// <summary>
    /// WIRE2010 for the item of <paramref name="type"/> at <paramref name="start"/> (an array, or the
    /// item where the limit was reached), and a stop; <paramref name="actual"/> is the items it would
    /// take, as far as they are known.
    /// </summary>
    private WireValue? LimitExceeded(WireType type, long start, string actual) {
        Report(WireFindingKind.LimitExceeded, start, _length - start, type,
            $"Decoding would walk more than {WalkItems.Limit} items (fields, array elements, discriminants and payloads) in one call; " +
            "the rest of the value is not decoded.",
            $"at most {WalkItems.Limit} items", actual);
        return Stop(type, start);
    }

    /// <summary>
    /// WIRE2007 for element <paramref name="index"/> of a length-from-buffer array, cut off by the end of
    /// the value after <paramref name="position"/>, then a stop: the element node, opaque.
    /// </summary>
    private WireValue? PartialElement(WireArrayType array, int index, long position) {
        var element = array.ElementType;
        _trail.PushIndex(index);
        Report(WireFindingKind.PartialElement, position, _length - position, element,
            $"The {array.Name} value takes its elements from the rest of the value, which ends inside element {index}.",
            OctetText.Octets(element.MinimumSize), OctetText.Octets(_length - position));
        var stopped = Stop(element, position);
        _trail.Pop();
        return stopped;
    }

    /// <summary>
    /// The padding octets <c>[from, to)</c>, owned by <paramref name="owner"/>, the item at the
    /// current path: WIRE2003 when one is not zero (Policy R12). When the padding precedes nothing
    /// (its item is in tail position) and the value ends inside it, WIRE2008 (Policy R13) and the
    /// return is where the value ends. Otherwise returns where the padding ends, even past the range:
    /// the item that follows is laid out there and is too short.
    /// </summary>
    private long Padding(long from, long to, WireType owner, bool precedesNothing) {
        if (to <= from) {
            return to;
        }

        var presentEnd = Math.Min(to, _length);
        if (presentEnd > from && !AllZero(from, presentEnd)) {
            Report(WireFindingKind.NonZeroPadding, from, presentEnd - from, owner,
                owner is WireArrayType { Layout: WireArrayLayout.PaddingToBoundary }
                    ? $"The {presentEnd - from} octets of this {owner.Name} value, which is padding, are not all zero."
                    : $"The {presentEnd - from} octets of padding before this {owner.Name} value are not all zero.",
                OctetText.Zeros(presentEnd - from), OctetText.Hex(_data, Index(from), (int)(presentEnd - from)));
        }

        if (presentEnd == to || !precedesNothing) {
            return to;
        }

        var present = Math.Max(presentEnd, from);
        Report(WireFindingKind.PaddingAbsent, present, to - present, owner,
            $"The value ends where only {to - from} octets of padding would follow, and {to - present} of them are absent.",
            OctetText.Octets(to - from), OctetText.Octets(present - from));
        return present;
    }

    /// <summary>
    /// True when <paramref name="size"/> octets from <paramref name="start"/> lie inside the range;
    /// otherwise WIRE2001 for the item and a stop.
    /// </summary>
    private bool Fits(WireType type, long start, long size, out long end, out WireValue? stopped) {
        if (start + size <= _length) {
            end = start + size;
            stopped = null;
            return true;
        }

        var present = _length - start;
        Report(WireFindingKind.TooShort, start, size, type,
            $"A {type.Name} value needs {size} octets here, but only {present} remain.",
            OctetText.Octets(size), OctetText.Octets(present));
        end = _length;
        stopped = Stop(type, start);
        return false;
    }

    /// <summary>Stops the walk: the item of <paramref name="type"/> at <paramref name="start"/> becomes one opaque node reaching the end of the range.</summary>
    private WireValue? Stop(WireType type, long start) {
        _stopped = true;
        var offset = Math.Min(start, _length);
        return _buildsTree
            ? new WireValue(type, _trail.Render(), _trail.Segment(), _data, (int)offset, (int)(_length - offset), isOpaque: true)
            : null;
    }

    private void Report(
        WireFindingKind kind,
        long offset,
        long length,
        WireType type,
        string message,
        string? expected,
        string? actual,
        DiagnosticSeverity? severity = null) {
        var finding = WireFinding.ForDecode(
            kind, ClampToInt(offset), ClampToInt(length), _trail.Render(), type.Name, message, expected, actual, severity);
        _findings.Add(finding);
        HasErrors |= finding.Severity == DiagnosticSeverity.Error;
    }

    private readonly WireValue? Leaf(WireType type, long start, long end, EnumeratorValue? enumerator) =>
        _buildsTree
            ? new WireValue(type, _trail.Render(), _trail.Segment(), _data, (int)start, (int)(end - start), enumerator: enumerator)
            : null;

    /// <summary>A string node; it ends at the end of the range when the padding of an empty string is cut off there.</summary>
    private readonly WireValue? TextLeaf(WireStringType type, long start, long end, int count, string? text) =>
        _buildsTree
            ? new WireValue(type, _trail.Render(), _trail.Segment(), _data, (int)start, (int)(InRange(end) - start), countAsWritten: count, text: text)
            : null;

    /// <summary>A record, array or variant node; it ends at the end of the range when padding it holds is cut off there.</summary>
    private readonly WireValue? Aggregate(
        WireType type,
        long start,
        long end,
        List<WireValue>? children,
        int? countAsWritten = null,
        WireAlternative? alternative = null) =>
        children is not null
            ? new WireValue(
                type,
                _trail.Render(),
                _trail.Segment(),
                _data,
                (int)start,
                (int)(InRange(end) - start),
                new ReadOnlyCollection<WireValue>(children),
                countAsWritten: countAsWritten,
                alternative: alternative)
            : null;

    /// <summary>The integer value of <paramref name="scalar"/> at <paramref name="position"/>, which the caller checked.</summary>
    private readonly long ReadInteger(WireScalarType scalar, long position) => ScalarReader.ReadInteger(_data, Index(position), scalar);

    private readonly char Unit(long position) => ScalarReader.ReadUtf16BigEndian(_data, Index(position));

    private readonly byte At(long position) => _data[Index(position)];

    private readonly int Index(long position) => _start + (int)position;

    private readonly long InRange(long position) => Math.Min(position, _length);

    private readonly bool AllZero(long from, long to) {
        for (var position = from; position < to; position++) {
            if (At(position) != 0) {
                return false;
            }
        }

        return true;
    }

    private static string DisplayName(WireType type) => type.Name.Length > 0 ? "'" + type.Name + "'" : "of this member";

    private static int ClampToInt(long value) => (int)Math.Min(value, int.MaxValue);
}
