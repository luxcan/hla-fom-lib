using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>
/// Resolves a field path to its static location in a value of one type (docs/wire-design.md,
/// "Field paths and choices"). Stateless.
/// </summary>
/// <remarks>
/// The walk carries the type reached, its offset from the start of the value, the path reached so
/// far (the caller's names, canonical subscripts) and the key its choices and counts are looked up
/// by. The key is the path, except that a non-record variant payload is named by the enumerator chosen
/// for the variant, whichever of the alternative's enumerators the path uses, as the decoder, the
/// size computation and the builder name it. The offset becomes unknown after a variable-size item and
/// stays so; the walk goes on checking the rest of the path, so a bad name further on is still
/// reported as such, and only a well-formed path whose offset is unknown is WIRE4008.
/// </remarks>
internal static class PathResolver {
    /// <summary>The static location of <paramref name="path"/> in a value of <paramref name="root"/>, or the WIRE4xxx finding.</summary>
    public static bool TryResolve(
        WireType root,
        string? rootName,
        string path,
        WireChoices choices,
        [NotNullWhen(true)] out WireFieldLocation? location,
        [NotNullWhen(false)] out WireFinding? error) {
        location = null;
        if (!TryWalk(root, rootName, path, choices, steps: null, out var cursor, out error)) {
            return false;
        }

        if (cursor.Offset is not { } offset) {
            error = WireFinding.ForPath(
                WireFindingKind.OffsetDependsOnData,
                cursor.Path,
                cursor.Type.Name,
                $"{FieldPathSyntax.Describe(cursor.Path)} comes after an item whose size depends on the data, so it has no static offset; " +
                "decode a value to find it.");
            return false;
        }

        location = new WireFieldLocation(cursor.Path, cursor.Type, (int)offset);
        return true;
    }

    /// <summary>
    /// The type <paramref name="path"/> reaches in a value of <paramref name="root"/>, whether or not
    /// its offset is static, with each step taken added to <paramref name="steps"/> when it is given;
    /// otherwise the WIRE4xxx finding. The builder sets values by path through this walk, so it
    /// follows the same rules as <see cref="WireType.TryResolvePath"/>.
    /// </summary>
    /// <param name="root">The type of the whole value.</param>
    /// <param name="rootName">The root name the path starts with, or null for a relative path.</param>
    /// <param name="path">The path text.</param>
    /// <param name="choices">Variant alternatives and array counts keyed by path.</param>
    /// <param name="steps">Receives the steps after the root, in order; null when not needed.</param>
    /// <param name="type">The type reached.</param>
    /// <param name="reachedPath">The path as resolved, in the caller's spelling.</param>
    /// <param name="choiceKey">The key choices and counts for the location are looked up by.</param>
    /// <param name="error">Otherwise the finding.</param>
    public static bool TryWalk(
        WireType root,
        string? rootName,
        string path,
        WireChoices choices,
        List<PathStep>? steps,
        [NotNullWhen(true)] out WireType? type,
        [NotNullWhen(true)] out string? reachedPath,
        [NotNullWhen(true)] out string? choiceKey,
        [NotNullWhen(false)] out WireFinding? error) {
        var found = TryWalk(root, rootName, path, choices, steps, out var cursor, out error);
        type = found ? cursor.Type : null;
        reachedPath = found ? cursor.Path : null;
        choiceKey = found ? cursor.Key : null;
        return found;
    }

    private static bool TryWalk(
        WireType root,
        string? rootName,
        string path,
        WireChoices choices,
        List<PathStep>? steps,
        out Cursor cursor,
        [NotNullWhen(false)] out WireFinding? error) {
        cursor = new Cursor(root, 0, "", "");
        if (!FieldPathSyntax.TryParse(path, out var segments, out var problem)) {
            error = WireFinding.ForPath(WireFindingKind.PathSyntax, "", root.Name, $"The path '{path}' is malformed: {problem}.", actual: path);
            return false;
        }

        if (rootName is not null) {
            var given = segments.Count > 0 ? segments[0].Name : "";
            if (!NameComparison.AreEqual(given, rootName)) {
                error = WireFinding.ForPath(
                    WireFindingKind.RootNameMismatch,
                    "",
                    root.Name,
                    $"The path '{path}' does not start with the root name '{rootName}'.",
                    expected: rootName,
                    actual: given);
                return false;
            }

            cursor = new Cursor(root, 0, given, given);
        }

        // The builder writes a part with no layout from its octets, or reports it, whatever comes after it.
        var isBuilding = steps is not null;

        // The first segment's name is the root name, or empty before a leading subscript; any other names a field.
        var rootSegment = rootName is not null || (segments.Count > 0 && segments[0].Name.Length == 0) ? 0 : -1;
        for (var index = 0; index < segments.Count; index++) {
            var segment = segments[index];
            if (index != rootSegment) {
                if (!TryStepToName(cursor, segment.Name, choices, isBuilding, out cursor, out var step, out error)) {
                    return false;
                }

                steps?.Add(step);
            }

            foreach (var subscript in segment.Indexes) {
                if (!TryStepToElement(cursor, subscript, choices, isBuilding, out cursor, out error)) {
                    return false;
                }

                steps?.Add(new PathStep(PathStepKind.Part, subscript));
            }
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Steps from a record to its field, or from a variant to its discriminant, a field of its record
    /// payload, or its other payload by an enumerator name of the chosen alternative, in that order.
    /// </summary>
    private static bool TryStepToName(
        Cursor cursor,
        string name,
        WireChoices choices,
        bool isBuilding,
        out Cursor next,
        out PathStep step,
        [NotNullWhen(false)] out WireFinding? error) {
        next = cursor;
        step = default;
        var path = FieldPathSyntax.Child(cursor.Path, name);
        var key = FieldPathSyntax.Child(cursor.Key, name);
        switch (cursor.Type) {
            case WireUnresolvedType unresolved:
                error = ThroughUnresolved(cursor.Path, unresolved);
                return false;

            case WireRecordType record:
                return TryStepToField(cursor, record, 0, name, path, key, choices, isBuilding, out next, out step, out error);

            case WireVariantType variant when NameComparison.AreEqual(name, variant.DiscriminantName):
                next = new Cursor(variant.DiscriminantType, cursor.Offset, path, key);
                step = new PathStep(PathStepKind.Discriminant, 0);
                error = null;
                return true;

            case WireVariantType variant:
                if (!VariantChoice.TrySelect(variant, cursor.Path, cursor.Key, choices, out var alternative, out var chosen, out error)) {
                    return false;
                }

                switch (alternative.Type) {
                    case WireRecordType payload:
                        return TryStepToField(cursor, payload, alternative.PayloadOffset, name, path, key, choices, isBuilding, out next, out step, out error);

                    case WireUnresolvedType unresolved:
                        error = ThroughUnresolved(cursor.Path, unresolved);
                        return false;

                    case { } payload when NameComparison.AreEqual(name, chosen) ||
                                          alternative.EnumeratorNames.Any(enumerator => NameComparison.AreEqual(name, enumerator)):
                        next = new Cursor(payload, cursor.Offset + alternative.PayloadOffset, path, FieldPathSyntax.Child(cursor.Key, chosen));
                        step = new PathStep(PathStepKind.Payload, 0);
                        error = null;
                        return true;

                    default:
                        error = UnknownField(cursor, name, alternative.Type is null
                            ? $"the chosen alternative '{alternative.Name}' carries no data"
                            : $"it is neither the discriminant nor an enumerator of the chosen alternative '{alternative.Name}'");
                        return false;
                }

            default:
                error = UnknownField(cursor, name, $"{cursor.Type.Name} is a {cursor.Type.Kind} type, which has no fields");
                return false;
        }
    }

    /// <summary>
    /// Steps to the field <paramref name="name"/> of <paramref name="record"/>, which starts
    /// <paramref name="recordOffset"/> octets after the cursor (a variant payload) or at it.
    /// </summary>
    private static bool TryStepToField(
        Cursor cursor,
        WireRecordType record,
        int recordOffset,
        string name,
        string path,
        string key,
        WireChoices choices,
        bool isBuilding,
        out Cursor next,
        out PathStep step,
        [NotNullWhen(false)] out WireFinding? error) {
        next = cursor;
        step = default;
        if (!record.TryGetField(name, out var field)) {
            error = UnknownField(cursor, name, $"record {record.Name} has no field of that name");
            return false;
        }

        // A field whose offset is null follows a variable-size field: its offset depends on the data,
        // unless an earlier field, with the alternatives chosen, cannot be laid out, when not even a decoded value gives it.
        if (field.Offset is null && FirstUnresolvedField(record, field, cursor.Key, choices, isBuilding, out var unresolved) is { } blocker) {
            error = AfterUnresolved(path, FieldPathSyntax.Child(cursor.Path, blocker.Name), unresolved!);
            return false;
        }

        next = new Cursor(field.Type, cursor.Offset + recordOffset + field.Offset, path, key);
        step = new PathStep(PathStepKind.Part, IndexOf(record, field));
        error = null;
        return true;
    }

    private static int IndexOf(WireRecordType record, WireField field) {
        var index = 0;
        while (!ReferenceEquals(record.Fields[index], field)) {
            index++;
        }

        return index;
    }

    /// <summary>
    /// Steps from an array to element <paramref name="index"/>, range-checked against the fixed
    /// count, else the count in <paramref name="choices"/>, else the cardinality's maximum.
    /// </summary>
    private static bool TryStepToElement(Cursor cursor, int index, WireChoices choices, bool isBuilding, out Cursor next, [NotNullWhen(false)] out WireFinding? error) {
        next = cursor;
        if (cursor.Type is WireUnresolvedType unresolved) {
            error = ThroughUnresolved(cursor.Path, unresolved);
            return false;
        }

        if (cursor.Type is not WireArrayType array) {
            error = WireFinding.ForPath(
                WireFindingKind.NotIndexable,
                cursor.Path,
                cursor.Type.Name,
                $"{FieldPathSyntax.Describe(cursor.Path)} is a {cursor.Type.Kind} type ({cursor.Type.Name}), not an array, so it takes no subscript.");
            return false;
        }

        if (!array.HasAddressableElements) {
            error = WireFinding.ForPath(
                WireFindingKind.NotIndexable,
                cursor.Path,
                array.Name,
                $"{FieldPathSyntax.Describe(cursor.Path)} ({array.Name}) is {(array is WireStringType ? "a null-terminated string" : "padding")}, " +
                "addressed only as a whole, so it takes no subscript.");
            return false;
        }

        if (TryFindLimit(array, cursor.Key, choices, out var limit, out var source) && index >= limit) {
            error = OutOfRange(cursor, index, source, limit);
            return false;
        }

        // Past an element that, with the alternatives chosen, cannot be laid out, not even a decoded value gives the offset.
        if (array.ElementStride is null && FirstUnresolvedElement(array, index, cursor.Key, choices, isBuilding, out var blocker) is { } notLaidOut) {
            error = AfterUnresolved(FieldPathSyntax.Element(cursor.Path, index), FieldPathSyntax.Element(cursor.Path, blocker), notLaidOut);
            return false;
        }

        // UNVERIFIED: IEEE 1516.2-2010 R7 and R8. Element i starts at FirstElementOffset + i * stride
        // (implementations agree); with a variable-size element only element 0 has a static offset.
        long? elementOffset = index == 0 ? array.FirstElementOffset : array.FirstElementOffset + ((long)index * array.ElementStride);
        var offset = cursor.Offset + elementOffset;
        if (Alignment.IsOversize(offset)) {
            error = OutOfRange(cursor, index, $"element {index} would start more than {int.MaxValue} octets into the value", limit: null);
            return false;
        }

        next = new Cursor(array.ElementType, offset, FieldPathSyntax.Element(cursor.Path, index), FieldPathSyntax.Element(cursor.Key, index));
        error = null;
        return true;
    }

    /// <summary>
    /// The element count an index must stay below: the fixed count, else the count given for
    /// <paramref name="arrayKey"/>, else the cardinality's maximum; false when there is none.
    /// </summary>
    private static bool TryFindLimit(WireArrayType array, string arrayKey, WireChoices choices, out int limit, out string source) {
        if (array.FixedCount is { } fixedCount) {
            (limit, source) = (fixedCount, $"the array has {fixedCount} elements");
            return true;
        }

        if (choices.TryGetCount(arrayKey, out limit)) {
            source = $"the given count is {limit}";
            return true;
        }

        if (array.Cardinality.Maximum is { } maximum) {
            (limit, source) = (maximum, $"its cardinality '{array.Cardinality.Text}' allows at most {maximum} elements");
            return true;
        }

        source = "";
        return false;
    }

    private static WireFinding UnknownField(Cursor cursor, string name, string reason) =>
        WireFinding.ForPath(
            WireFindingKind.UnknownField,
            cursor.Path,
            cursor.Type.Name,
            $"{FieldPathSyntax.Describe(cursor.Path)} has no field '{name}': {reason}.",
            actual: name);

    private static WireFinding OutOfRange(Cursor cursor, int index, string reason, int? limit) =>
        WireFinding.ForPath(
            WireFindingKind.IndexOutOfRange,
            cursor.Path,
            cursor.Type.Name,
            $"Index {index} is out of range for {FieldPathSyntax.Describe(cursor.Path)}: {reason}.",
            expected: limit is { } bound ? "below " + bound.ToString(CultureInfo.InvariantCulture) : null,
            actual: index.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The first field of the record at <paramref name="key"/>, before <paramref name="end"/> when it is given,
    /// that holds a type with no layout (<see cref="FirstUnresolvedIn"/>), or null.
    /// </summary>
    private static WireField? FirstUnresolvedField(WireRecordType record, WireField? end, string key, WireChoices choices, bool isBuilding, out WireUnresolvedType? unresolved) {
        unresolved = null;
        foreach (var field in record.Fields) {
            if (ReferenceEquals(field, end)) {
                break;
            }

            unresolved = FirstUnresolvedIn(field.Type, FieldPathSyntax.Child(key, field.Name), choices, isBuilding);
            if (unresolved is not null) {
                return field;
            }
        }

        return null;
    }

    /// <summary>
    /// The type with no layout (<see cref="FirstUnresolvedIn"/>) in the first of the <paramref name="count"/>
    /// elements at <paramref name="key"/> that holds one, <paramref name="index"/>; null when none does.
    /// </summary>
    private static WireUnresolvedType? FirstUnresolvedElement(WireArrayType array, int count, string key, WireChoices choices, bool isBuilding, out int index) {
        index = 0;
        if (array.ElementType.IsResolved) {
            return null;
        }

        // Elements differ only by the choices made for them, so the ones those name and the first other one settle it.
        // To the builder a choice never makes an element unresolved, so any one element settles it.
        var distinct = isBuilding ? new SortedSet<int>() : choices.ElementsNamedIn(key);
        var other = 0;
        while (distinct.Contains(other)) {
            other++;
        }

        distinct.Add(other);
        foreach (var element in distinct.TakeWhile(element => element < count)) {
            index = element;
            if (FirstUnresolvedIn(array.ElementType, FieldPathSyntax.Element(key, index), choices, isBuilding) is { } unresolved) {
                return unresolved;
            }
        }

        return null;
    }

    /// <summary>
    /// WIRE4010 for <paramref name="path"/>, whose offset depends on the size of the item at
    /// <paramref name="blockerPath"/>, which holds <paramref name="unresolved"/>, a type with no layout.
    /// </summary>
    private static WireFinding AfterUnresolved(string path, string blockerPath, WireUnresolvedType unresolved) =>
        WireFinding.ForPath(
            WireFindingKind.UnresolvedPath,
            blockerPath,
            unresolved.Name,
            $"{FieldPathSyntax.Describe(path)} comes after {FieldPathSyntax.Describe(blockerPath)}, which holds a type that cannot be laid out " +
            $"({unresolved.Reason}): {unresolved.Message}");

    /// <summary>
    /// The first type with no layout in the item of <paramref name="type"/> at <paramref name="key"/>, or null.
    /// A variant holds one only when the alternative chosen for it does; to the builder it never does, as
    /// the whole variant can be set as octets and its payload is reported when it is not (WIRE5007).
    /// </summary>
    private static WireUnresolvedType? FirstUnresolvedIn(WireType type, string key, WireChoices choices, bool isBuilding) {
        if (type.IsResolved || type.FixedSize is not null) {
            return null;
        }

        switch (type) {
            case WireUnresolvedType unresolved:
                return unresolved;

            case WireRecordType record:
                FirstUnresolvedField(record, end: null, key, choices, isBuilding, out var inField);
                return inField;

            case WireArrayType array:
                // A count not given is taken as one element.
                var count = array.FixedCount ?? (choices.TryGetCount(key, out var given) ? given : 1);
                return FirstUnresolvedElement(array, count, key, choices, isBuilding, out _);

            case WireVariantType variant when !isBuilding &&
                                              choices.TryGetAlternative(key, out var chosen) &&
                                              variant.TryGetAlternative(chosen, out var alternative) &&
                                              alternative.Type is { } payload:
                return FirstUnresolvedIn(payload, payload is WireRecordType ? key : FieldPathSyntax.Child(key, chosen), choices, isBuilding);

            default:
                return null;
        }
    }

    /// <summary>WIRE4010: the path goes on through <paramref name="unresolved"/>, which has no layout.</summary>
    internal static WireFinding ThroughUnresolved(string path, WireUnresolvedType unresolved) =>
        WireFinding.ForPath(
            WireFindingKind.UnresolvedPath,
            path,
            unresolved.Name,
            $"{FieldPathSyntax.Describe(path)} is of a type that cannot be laid out ({unresolved.Reason}): {unresolved.Message}");

    /// <summary>
    /// Where the walk is: the type reached, its offset (null once it depends on the data), the path
    /// reached so far and the key its choices and counts are looked up by.
    /// </summary>
    private readonly struct Cursor {
        public Cursor(WireType type, long? offset, string path, string key) {
            Type = type;
            Offset = offset;
            Path = path;
            Key = key;
        }

        public WireType Type { get; }

        public long? Offset { get; }

        public string Path { get; }

        public string Key { get; }
    }
}
