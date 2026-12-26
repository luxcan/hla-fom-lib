using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Building;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;
using Lxn.Hla.Fom.Wire.Paths;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// Builds one value of a type from values set by path, with the layout rules the decoder reads:
/// each field in its own byte order, zero padding, counts and discriminants written. Mutable and
/// not thread-safe; use one per value.
/// </summary>
/// <remarks>
/// <para>
/// Paths use the <see cref="WireType.TryResolvePath"/> grammar and rules, with the alternatives and
/// counts chosen so far: a variant's fields are reached through its chosen alternative, and an
/// index is checked against the fixed count, the count set, or the cardinality's maximum. A
/// non-record payload may be addressed by any enumerator of its alternative, but choices and counts
/// below it are keyed by the enumerator chosen for its variant. Offsets that depend on the data are
/// no obstacle here. Path errors are WIRE4xxx findings; values that do
/// not fit are WIRE5xxx findings. Nothing is ever truncated.
/// </para>
/// <para>
/// The last write to a location wins: setting a location replaces what was set below it, and setting
/// something below a location replaces raw octets set for it. Cell-text parsing is not here: callers
/// convert text to a number, a string or octets themselves.
/// </para>
/// <para>
/// A value <see cref="ToBytes"/> writes with no Error findings decodes with no findings, provided the
/// values set lie in their types' domains (enumerators of the FOM), every count written lies within
/// the cardinality (whether set, taken from the highest index set, or 0 for an array never set), and
/// raw octets set for a location are a valid encoding of it. A discriminant set by path that selects
/// another alternative than the one chosen is WIRE5001. A value of more items than a decoder walks in
/// one call (1,048,576 fields, array elements, discriminants and payloads) is refused with WIRE5001.
/// </para>
/// </remarks>
public sealed class WireValueBuilder {
    /// <summary>2^63, an exact double: every integral double from -2^63 up to it converts to a long exactly, and up to 2^64 to a ulong.</summary>
    private const double TwoToThe63 = 9223372036854775808.0;

    private readonly WireType _type;
    private readonly string? _rootName;
    private readonly BuildNode _root = new();
    /// <summary>The alternatives and counts chosen so far: the builder's own copy, changed in place.</summary>
    private readonly WireChoices _choices;

    /// <summary>A builder for a value of <paramref name="type"/>, with no alternatives or counts chosen.</summary>
    /// <param name="type">The value's type, for example from <see cref="WireModel.TryGetMemberType(FomAttribute, out WireType?)"/>.</param>
    /// <param name="rootName">The first segment of every path (the member-first form), or null for relative paths.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public WireValueBuilder(WireType type, string? rootName)
        : this(type, rootName, null) {
    }

    /// <summary>
    /// A builder for a value of <paramref name="type"/>, with alternatives and counts chosen up front;
    /// the discriminants are written from them.
    /// </summary>
    /// <param name="type">The value's type.</param>
    /// <param name="rootName">The first segment of every path, or null for relative paths.</param>
    /// <param name="choices">Variant alternatives and array counts keyed by path (starting with <paramref name="rootName"/>); null for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public WireValueBuilder(WireType type, string? rootName, WireChoices? choices) {
        Guard.NotNull(type);

        _type = type;
        _rootName = rootName;
        _choices = WireChoices.MutableCopyOf(choices ?? WireChoices.Empty);
    }

    /// <summary>
    /// Chooses the alternative for the variant at <paramref name="variantPath"/>; the discriminant is
    /// written as the enumerator's first value, replacing one set by path. Choosing again, even the
    /// same alternative, replaces the payload: what was set for it is dropped.
    /// </summary>
    /// <param name="variantPath">The variant's path.</param>
    /// <param name="enumeratorName">An enumerator of the discriminant (ignoring case); one no alternative claims selects HLAother.</param>
    /// <param name="error">Otherwise a path finding, WIRE5002 when the path is not a variant, WIRE5003 for an unknown enumerator, or WIRE4007.</param>
    /// <returns>True when the alternative is chosen.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool TryChooseAlternative(string variantPath, string enumeratorName, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(variantPath);
        Guard.NotNull(enumeratorName);

        if (!TryLocate(variantPath, out var target, out error)) {
            return false;
        }

        if (target.Type is not WireVariantType variant) {
            error = WrongKind(target, "an alternative can only be chosen for a variant");
            return false;
        }

        if (!Discriminants.TryGetValues(variant.DiscriminantType, enumeratorName, out _, out _)) {
            error = UnknownEnumerator(target, enumeratorName, VariantChoice.EnumeratorsOf(variant));
            return false;
        }

        if (!variant.TryGetAlternative(enumeratorName, out _)) {
            error = VariantChoice.UnknownAlternative(variant, target.Path, enumeratorName);
            return false;
        }

        var node = NodeAt(target, create: true)!;
        node.ClearOctets();
        node.Discriminant = null;
        node.ClearParts();
        _choices.SetAlternative(target.Key, enumeratorName);
        return true;
    }

    /// <summary>
    /// Fixes the element count of the array at <paramref name="arrayPath"/>, which may lie outside its
    /// cardinality (for negative tests). Without it the count is the highest index set plus one.
    /// </summary>
    /// <param name="arrayPath">The array's path.</param>
    /// <param name="count">The element count.</param>
    /// <param name="error">
    /// Otherwise a path finding, WIRE5002 when the path is not an array or is one set only as a whole (a null-terminated
    /// string, padding), or WIRE5001 for a fixed array's
    /// other count or a count below an element already set.
    /// </param>
    /// <returns>True when the count is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arrayPath"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public bool TrySetCount(string arrayPath, int count, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(arrayPath);
        Guard.NotNegative(count);

        if (!TryLocate(arrayPath, out var target, out error)) {
            return false;
        }

        if (target.Type is not WireArrayType array) {
            error = WrongKind(target, "only an array has a count");
            return false;
        }

        if (!array.HasAddressableElements) {
            error = WrongKind(target, "a null-terminated string takes its length from its text, and padding from its position");
            return false;
        }

        if (array.FixedCount is { } fixedCount && count != fixedCount) {
            error = OutOfRange(target, $"a fixed array always has {fixedCount} elements", fixedCount.ToString(CultureInfo.InvariantCulture), count);
            return false;
        }

        var highest = NodeAt(target, create: false)?.HighestIndex ?? -1;
        if (highest >= count) {
            error = OutOfRange(target, $"element [{highest}] is already set", "more than " + highest.ToString(CultureInfo.InvariantCulture), count);
            return false;
        }

        NodeAt(target, create: true)!.ClearOctets();
        _choices.SetCount(target.Key, count);
        return true;
    }

    /// <summary>
    /// A signed value into an integer, octet, boolean or enumeration location, range-checked, never
    /// truncated. An enumeration accepts values not in the FOM, so negative tests can be written, and the
    /// FOM's own number of an enumerator that is the bit pattern of a signed representation.
    /// </summary>
    /// <param name="path">The location's path.</param>
    /// <param name="value">The value.</param>
    /// <param name="error">Otherwise a path finding, WIRE5001 when the value does not fit, or WIRE5002 for another kind of location.</param>
    /// <returns>True when the value is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TrySet(string path, long value, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);

        return TryLocate(path, out var target, out error) && TrySetInteger(target, value, out error);
    }

    /// <summary>An unsigned value into an integer, octet, boolean or enumeration location, range-checked, never truncated.</summary>
    /// <param name="path">The location's path.</param>
    /// <param name="value">The value.</param>
    /// <param name="error">Otherwise a path finding, WIRE5001 when the value does not fit, or WIRE5002 for another kind of location.</param>
    /// <returns>True when the value is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TrySet(string path, ulong value, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);

        return TryLocate(path, out var target, out error) && TrySetInteger(target, value, out error);
    }

    /// <summary>
    /// A floating-point location (a binary32 location is range-checked, then rounded to the nearest
    /// float), or an integer, octet, boolean or enumeration location when the value is integral and fits.
    /// </summary>
    /// <param name="path">The location's path.</param>
    /// <param name="value">The value.</param>
    /// <param name="error">Otherwise a path finding, WIRE5001 when the value does not fit, or WIRE5002 for another kind of location.</param>
    /// <returns>True when the value is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TrySet(string path, double value, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);

        if (!TryLocate(path, out var target, out error)) {
            return false;
        }

        if (ScalarEncoder.FloatScalar(target.Type) is { } scalar) {
            if (ScalarEncoder.IsOutsideFloatRange(scalar, value)) {
                error = OutOfRange(target, "it lies outside the binary32 range", "at most " + float.MaxValue.ToString("R", CultureInfo.InvariantCulture) + " in magnitude", value);
                return false;
            }

            Store(target, ScalarEncoder.Float(scalar, value));
            return true;
        }

        if (ScalarEncoder.IntegerScalar(target.Type) is null) {
            error = WrongKind(target, "a number goes into a numeric or enumeration location");
            return false;
        }

        if (double.IsNaN(value) || double.IsInfinity(value) || Math.Floor(value) != value) {
            error = OutOfRange(target, "the location holds integers only", "an integral value", value);
            return false;
        }

        if (value >= -TwoToThe63 && value < TwoToThe63) {
            return TrySetInteger(target, (long)value, out error);
        }

        if (value >= 0 && value < 2 * TwoToThe63) {
            return TrySetInteger(target, (ulong)value, out error);
        }

        error = OutOfRange(target, "it lies outside every 64-bit integer range", null, value);
        return false;
    }

    /// <summary>1 or 0 into a boolean, integer, octet or enumeration location (HLAboolean included).</summary>
    /// <param name="path">The location's path.</param>
    /// <param name="value">The value.</param>
    /// <param name="error">Otherwise a path finding, or WIRE5002 for another kind of location.</param>
    /// <returns>True when the value is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TrySet(string path, bool value, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);

        // R5: HLAboolean is an enumeration with false 0 and true 1.
        return TryLocate(path, out var target, out error) && TrySetInteger(target, value ? 1L : 0L, out error);
    }

    /// <summary>An enumeration location set to the first value of the enumerator named <paramref name="enumeratorName"/> (ignoring case).</summary>
    /// <param name="path">The location's path.</param>
    /// <param name="enumeratorName">The enumerator's name.</param>
    /// <param name="error">
    /// Otherwise a path finding, WIRE5002 when the location is not an enumeration, WIRE5003 when it has no
    /// enumerator of that name or the enumerator's value is unknown, or WIRE5001 when the value does not fit.
    /// </param>
    /// <returns>True when the value is set.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool TrySetEnumerator(string path, string enumeratorName, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);
        Guard.NotNull(enumeratorName);

        if (!TryLocate(path, out var target, out error)) {
            return false;
        }

        if (target.Type is not WireEnumType enumeration) {
            error = WrongKind(target, "an enumerator goes into an enumeration location");
            return false;
        }

        if (!enumeration.TryGetEnumerator(enumeratorName, out var enumerator) || enumerator.NumericValues.Count == 0) {
            error = UnknownEnumerator(target, enumeratorName, enumeration.Enumerators.Select(item => item.Name));
            return false;
        }

        var value = enumerator.NumericValues[0];
        var representation = enumeration.Representation;
        if (!ScalarEncoder.FitsEnumeratorValue(representation, value)) {
            error = OutOfRange(target, $"the value of '{enumerator.Name}' does not fit the representation", ScalarEncoder.Range(representation), value);
            return false;
        }

        Store(target, ScalarEncoder.Integer(representation, unchecked((ulong)value)));
        return true;
    }

    /// <summary>
    /// Text into a string location (the count or the terminator written, Latin-1 or UTF-16BE without a byte order mark),
    /// or into an array of one- or two-octet characters: a fixed array is padded with NULs, and a
    /// counted or length-from-buffer array takes the text's length as its count.
    /// </summary>
    /// <param name="path">The location's path.</param>
    /// <param name="text">The text.</param>
    /// <param name="error">
    /// Otherwise a path finding, WIRE5004 for a character the encoding cannot hold, WIRE5001 when the
    /// text is too long for a fixed array, or WIRE5002 for another kind of location.
    /// </param>
    /// <returns>True when the text is set.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool TrySetText(string path, string text, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);
        Guard.NotNull(text);

        if (!TryLocate(path, out var target, out error)) {
            return false;
        }

        switch (target.Type) {
            case WireStringType characterString:
                return TrySetString(target, characterString, text, out error);

            case WireArrayType { ElementType: WireScalarType { PrimitiveKind: PrimitiveKind.Character, FixedSize: 1 or 2 } element } array:
                return TrySetCharacters(target, array, element, text, out error);

            default:
                error = WrongKind(target, "text goes into a string or an array of characters");
                return false;
        }
    }

    /// <summary>
    /// Raw octets for a whole location, written as they are; the array is copied. The length must equal
    /// the location's fixed size, except at a variable-size or unresolved location, which takes any length;
    /// <see cref="ToBytes"/> refuses a list of more elements than a decoder walks (WIRE5001).
    /// </summary>
    /// <param name="path">The location's path.</param>
    /// <param name="bytes">The octets.</param>
    /// <param name="error">Otherwise a path finding, or WIRE5005 for a length other than the fixed size.</param>
    /// <returns>True when the octets are set.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool TrySetBytes(string path, byte[] bytes, [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);
        Guard.NotNull(bytes);

        if (!TryLocate(path, out var target, out error)) {
            return false;
        }

        if (target.Type.FixedSize is { } size && bytes.Length != size) {
            error = WireFinding.ForBuilder(
                WireFindingKind.WrongByteCount,
                target.Path,
                target.Type.Name,
                $"{Described(target)} takes exactly {OctetText.Octets(size)}, not {bytes.Length.ToString(CultureInfo.InvariantCulture)}.",
                expected: OctetText.Octets(size),
                actual: OctetText.Octets(bytes.Length));
            return false;
        }

        Store(target, (byte[])bytes.Clone());
        return true;
    }

    /// <summary>
    /// Lays the value out: each field in its own byte order, zero padding, counts and discriminants
    /// written, an HLAunicodeString without a byte order mark. Unset leaves are written as zeros, with
    /// one WIRE5006 Info each (a leaf of no octets, HLAtoken, has nothing written and no finding; the
    /// characters of a counted string that were never set are one WIRE5006 for the string; an array never set and given no count is written empty, with one WIRE5006); padding, the zero octet
    /// that ends a null-terminated list and a field that gives the count or length of a list are written without being set; an unresolved part
    /// without octets is left out (WIRE5007); a variant without a usable choice is WIRE4006 or WIRE4007
    /// and left out; a discriminant set by path that selects another alternative than the one chosen is
    /// WIRE5001, its octets written as set. A value too long for a byte array, or of more than 1,048,576
    /// items (fields, array elements, discriminants, payloads and string characters never set), is WIRE5001
    /// and gives no octets.
    /// Never throws on content and may be called again: with no set call in between it gives the same
    /// octets and the same findings, in the same order.
    /// </summary>
    /// <param name="findings">Where the findings are added, when it is given; existing entries are kept.</param>
    /// <returns>The octets of the value.</returns>
    /// <exception cref="ArgumentException"><paramref name="findings"/> is read-only.</exception>
    public byte[] ToBytes(ICollection<WireFinding>? findings) {
        if (findings is { IsReadOnly: true }) {
            throw new ArgumentException("The findings collection is read-only.", nameof(findings));
        }

        return LayoutWriter.Write(_type, _rootName ?? "", _root, _choices, findings);
    }

    /// <summary>
    /// Resolves <paramref name="path"/> with the choices made so far, with the key the walk, the
    /// layout and the size computation look its choices and counts up by.
    /// </summary>
    private bool TryLocate(string path, out Target target, [NotNullWhen(false)] out WireFinding? error) {
        var steps = new List<PathStep>();
        if (!PathResolver.TryWalk(_type, _rootName, path, _choices, steps, out var type, out var reachedPath, out var key, out error)) {
            target = default;
            return false;
        }

        target = new Target(type, reachedPath, key, steps);
        return true;
    }

    /// <summary>
    /// The node of <paramref name="target"/>; with <paramref name="create"/>, created with every node
    /// above it, dropping raw octets set above it; otherwise null when nothing was set there.
    /// </summary>
    private BuildNode? NodeAt(Target target, bool create) {
        var node = _root;
        foreach (var step in target.Steps) {
            if (create) {
                node.ClearOctets();
            }

            var next = step.Kind switch {
                PathStepKind.Discriminant => node.Discriminant,
                PathStepKind.Payload => node.Payload,
                _ => node.Child(step.Index),
            };
            if (next is null) {
                if (!create) {
                    return null;
                }

                next = step.Kind switch {
                    PathStepKind.Discriminant => node.Discriminant = new BuildNode(),
                    PathStepKind.Payload => node.Payload = new BuildNode(),
                    _ => node.GetOrAddChild(step.Index),
                };
            }

            node = next;
        }

        return node;
    }

    private void Store(Target target, byte[] octets) => NodeAt(target, create: true)!.SetOctets(octets);

    private bool TrySetInteger(Target target, long value, [NotNullWhen(false)] out WireFinding? error) {
        if (!TryGetIntegerScalar(target, out var scalar, out error)) {
            return false;
        }

        if (!ScalarEncoder.Fits(scalar, value) && !IsEnumeratorNumber(target, scalar, value)) {
            error = OutOfRange(target, "it does not fit", ScalarEncoder.Range(scalar), value);
            return false;
        }

        Store(target, ScalarEncoder.Integer(scalar, unchecked((ulong)value)));
        return true;
    }

    private bool TrySetInteger(Target target, ulong value, [NotNullWhen(false)] out WireFinding? error) {
        if (!TryGetIntegerScalar(target, out var scalar, out error)) {
            return false;
        }

        if (!ScalarEncoder.Fits(scalar, value) && !(value <= long.MaxValue && IsEnumeratorNumber(target, scalar, (long)value))) {
            error = OutOfRange(target, "it does not fit", ScalarEncoder.Range(scalar), value);
            return false;
        }

        Store(target, ScalarEncoder.Integer(scalar, value));
        return true;
    }

    /// <summary>
    /// True when <paramref name="value"/> is the FOM's own number for an enumerator of the enumeration at
    /// <paramref name="target"/> that is a bit pattern of its signed representation (<see cref="ScalarReader.AsRead"/>).
    /// </summary>
    private static bool IsEnumeratorNumber(Target target, WireScalarType scalar, long value) =>
        target.Type is WireEnumType enumeration && enumeration.TryGetEnumerator(value, out _) && ScalarEncoder.FitsEnumeratorValue(scalar, value);

    private static bool TryGetIntegerScalar(Target target, [NotNullWhen(true)] out WireScalarType? scalar, [NotNullWhen(false)] out WireFinding? error) {
        scalar = ScalarEncoder.IntegerScalar(target.Type);
        error = scalar is null ? WrongKind(target, "an integer goes into an integer, octet, boolean or enumeration location") : null;
        return scalar is not null;
    }

    /// <summary>
    /// A string: for an HLAASCIIstring or HLAunicodeString, the count, padding to the first character, then
    /// the characters; for a null-terminated one, the characters, then a zero octet.
    /// </summary>
    private bool TrySetString(Target target, WireStringType characterString, string text, [NotNullWhen(false)] out WireFinding? error) {
        // UNVERIFIED: IEEE 1516.2-2010 R10 and R11. HLAASCIIstring text is Latin-1 and HLAunicodeString text
        // UTF-16BE without a byte order mark, counted in code units (implementations agree; the layouts are verified).
        var unitSize = characterString.TextEncoding == WireTextEncoding.Latin1 ? 1 : sizeof(char);
        if (!TryCheckEncodable(target, text, unitSize, out error) || !TryCheckTerminated(target, characterString, text, out error)) {
            return false;
        }

        long length = characterString.FirstElementOffset + ((long)unitSize * text.Length) + characterString.TerminatorSize;
        if (Alignment.IsOversize(length)) {
            error = OutOfRange(target, "the text is too long for one value", "at most " + OctetText.Octets(int.MaxValue), text.Length);
            return false;
        }

        var octets = new byte[length];
        if (characterString.Layout == WireArrayLayout.VariableCounted) {
            // UNVERIFIED: IEEE 1516.2-2010 R8. An HLAinteger32BE count, then padding to the element boundary (implementations agree).
            ScalarEncoder.WriteBits(octets, 0, ArrayGeometry.CountSize, Endianness.Big, unchecked((uint)text.Length));
        }

        for (var index = 0; index < text.Length; index++) {
            ScalarEncoder.WriteBits(octets, characterString.FirstElementOffset + (unitSize * index), unitSize, Endianness.Big, text[index]);
        }

        Store(target, octets);
        return true;
    }

    /// <summary>WIRE5004 for a zero character in the text of a null-terminated string, which would end it early.</summary>
    private static bool TryCheckTerminated(Target target, WireStringType characterString, string text, [NotNullWhen(false)] out WireFinding? error) {
        var index = characterString.Layout == WireArrayLayout.NullTerminated ? text.IndexOf('\0') : -1;
        error = index < 0
            ? null
            : WireFinding.ForBuilder(
                WireFindingKind.TextNotEncodable,
                target.Path,
                target.Type.Name,
                $"Character {index.ToString(CultureInfo.InvariantCulture)} of the text for {Described(target)} is U+0000: it would end the null-terminated string there.",
                expected: "characters other than U+0000",
                actual: "U+0000");
        return error is null;
    }

    /// <summary>
    /// An array of character scalars, set element by element: a fixed array padded with NULs, any other
    /// array with the text's length as its count.
    /// </summary>
    private bool TrySetCharacters(Target target, WireArrayType array, WireScalarType element, string text, [NotNullWhen(false)] out WireFinding? error) {
        if (!TryCheckEncodable(target, text, element.FixedSize!.Value, out error)) {
            return false;
        }

        if (array.FixedCount is { } fixedCount && text.Length > fixedCount) {
            error = OutOfRange(target, $"the text is longer than the {fixedCount} characters the array holds", "at most " + fixedCount.ToString(CultureInfo.InvariantCulture) + " characters", text.Length);
            return false;
        }

        var node = NodeAt(target, create: true)!;
        node.ClearParts();
        var count = array.FixedCount ?? text.Length;
        for (var index = 0; index < count; index++) {
            node.GetOrAddChild(index).SetOctets(ScalarEncoder.Integer(element, index < text.Length ? text[index] : '\0'));
        }

        if (array.FixedCount is null) {
            _choices.SetCount(target.Key, text.Length);
        }

        return true;
    }

    /// <summary>WIRE5004 for the first character of <paramref name="text"/> that units of <paramref name="unitSize"/> octets cannot hold.</summary>
    private static bool TryCheckEncodable(Target target, string text, int unitSize, [NotNullWhen(false)] out WireFinding? error) {
        for (var index = 0; index < text.Length; index++) {
            var character = text[index];
            string? problem = null;
            if (unitSize == 1) {
                problem = character > '\u00FF' ? "it is above U+00FF, so Latin-1 cannot hold it" : null;
            } else if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])) {
                index++;
            } else if (char.IsSurrogate(character)) {
                problem = "it is a lone UTF-16 surrogate";
            }

            if (problem is not null) {
                var code = "U+" + ((int)character).ToString("X4", CultureInfo.InvariantCulture);
                error = WireFinding.ForBuilder(
                    WireFindingKind.TextNotEncodable,
                    target.Path,
                    target.Type.Name,
                    $"Character {index.ToString(CultureInfo.InvariantCulture)} of the text for {Described(target)} is {code}: {problem}.",
                    expected: unitSize == 1 ? "Latin-1 characters" : "UTF-16 characters or surrogate pairs",
                    actual: code);
                return false;
            }
        }

        error = null;
        return true;
    }

    private static WireFinding WrongKind(Target target, string reason) =>
        WireFinding.ForBuilder(
            WireFindingKind.WrongValueKind,
            target.Path,
            target.Type.Name,
            $"{Described(target)} is a {target.Type.Kind} location ({target.Type.Name}): {reason}.",
            actual: target.Type.Kind.ToString());

    private static WireFinding OutOfRange<TValue>(Target target, string reason, string? expected, TValue value)
        where TValue : IFormattable =>
        WireFinding.ForBuilder(
            WireFindingKind.ValueOutOfRange,
            target.Path,
            target.Type.Name,
            $"The value {value.ToString(null, CultureInfo.InvariantCulture)} cannot be set at {Described(target)} ({target.Type.Name}): {reason}.",
            expected: expected,
            actual: value.ToString(null, CultureInfo.InvariantCulture));

    private static WireFinding UnknownEnumerator(Target target, string enumeratorName, IEnumerable<string> names) =>
        WireFinding.ForBuilder(
            WireFindingKind.UnknownEnumerator,
            target.Path,
            target.Type.Name,
            $"{Described(target)} ({target.Type.Name}) has no enumerator '{enumeratorName}' with a known value.",
            expected: string.Join(", ", names),
            actual: enumeratorName);

    private static string Described(Target target) => FieldPathSyntax.Describe(target.Path);

    /// <summary>A resolved location: its type, the path as the caller spelt it, the key choices and counts use, and the steps to it.</summary>
    private readonly struct Target {
        public Target(WireType type, string path, string key, List<PathStep> steps) {
            Type = type;
            Path = path;
            Key = key;
            Steps = steps;
        }

        public WireType Type { get; }

        public string Path { get; }

        public string Key { get; }

        public List<PathStep> Steps { get; }
    }
}
