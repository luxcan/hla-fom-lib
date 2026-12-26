using System;
using System.Collections.Generic;
using System.Globalization;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// Reads the typed companions of the model's raw text. Every method is pure and never throws:
/// text it cannot read gives the companion's "unspecified" or "unrecognized" reading.
/// </summary>
/// <remarks>
/// Keywords (transportation, order, encoding and endian names, <c>HLAother</c>) are matched
/// ignoring case and the white space around them, so the HLA 1.3 lower-case spellings and the
/// IEEE 1516 spellings read the same.
/// </remarks>
internal static class TypedValueParsers {
    private const string HlaReliable = "HLAreliable";
    private const string Hla13Reliable = "reliable";
    private const string HlaBestEffort = "HLAbestEffort";
    private const string Hla13BestEffort = "best_effort";
    private const string Receive = "Receive";
    private const string TimeStamp = "TimeStamp";
    private const string HlaFixedArray = "HLAfixedArray";
    private const string HlaVariableArray = "HLAvariableArray";
    private const string Big = "Big";
    private const string Little = "Little";
    private const string HlaOther = "HLAother";
    private const char ListSeparator = ',';

    /// <summary>Reads a non-negative decimal count made of ASCII digits only, with no sign or white space.</summary>
    public static bool TryParseCount(string text, out int count) {
        count = 0;
        if (text.Length == 0) {
            return false;
        }

        foreach (var c in text) {
            if (!CharChecks.IsAsciiDigit(c)) {
                return false;
            }
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);
    }

    /// <summary>
    /// <c>HLAreliable</c> or <c>reliable</c> is Reliable, <c>HLAbestEffort</c> or <c>best_effort</c>
    /// is BestEffort, blank is Unspecified, and any other name is Custom.
    /// </summary>
    public static FomTransportationKind ParseTransportation(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return FomTransportationKind.Unspecified;
        }

        var name = text.Trim();
        if (IsKeyword(name, HlaReliable) || IsKeyword(name, Hla13Reliable)) {
            return FomTransportationKind.Reliable;
        }

        if (IsKeyword(name, HlaBestEffort) || IsKeyword(name, Hla13BestEffort)) {
            return FomTransportationKind.BestEffort;
        }

        return FomTransportationKind.Custom;
    }

    /// <summary><c>Receive</c> and <c>TimeStamp</c> in any case; blank is Unspecified and anything else Unrecognized.</summary>
    public static FomOrderKind ParseOrder(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return FomOrderKind.Unspecified;
        }

        var name = text.Trim();
        if (IsKeyword(name, Receive)) {
            return FomOrderKind.Receive;
        }

        return IsKeyword(name, TimeStamp) ? FomOrderKind.TimeStamp : FomOrderKind.Unrecognized;
    }

    /// <summary><c>HLAfixedArray</c> and <c>HLAvariableArray</c>; blank is Unspecified and any other name Custom.</summary>
    public static FomEncodingKind ParseArrayEncoding(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return FomEncodingKind.Unspecified;
        }

        var name = text.Trim();
        if (IsKeyword(name, HlaFixedArray)) {
            return FomEncodingKind.HlaFixedArray;
        }

        return IsKeyword(name, HlaVariableArray) ? FomEncodingKind.HlaVariableArray : FomEncodingKind.Custom;
    }

    /// <summary>A basic type's size: a non-negative decimal count of bits, or null when the text is not one.</summary>
    public static int? ParseSizeInBits(string? text) =>
        text is not null && TryParseCount(text.Trim(), out var bits) ? bits : null;

    /// <summary><c>Big</c> and <c>Little</c> in any case; anything else is Unspecified.</summary>
    public static Endianness ParseEndianness(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return Endianness.Unspecified;
        }

        var name = text.Trim();
        if (IsKeyword(name, Big)) {
            return Endianness.Big;
        }

        return IsKeyword(name, Little) ? Endianness.Little : Endianness.Unspecified;
    }

    /// <summary>
    /// An enumerator's values: the comma-separated decimal integers of <paramref name="text"/>, in
    /// order. Empty when the text is blank or any token is not an integer, an empty token included.
    /// </summary>
    public static FomReadOnlyList<long> ParseNumericValues(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return FomReadOnlyList<long>.Empty;
        }

        var values = new List<long>();
        foreach (var token in text.Split(ListSeparator)) {
            if (!long.TryParse(token.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)) {
                return FomReadOnlyList<long>.Empty;
            }

            values.Add(value);
        }

        return FomReadOnlyList<long>.Frozen(values);
    }

    /// <summary>A variant alternative's enumerator names: <paramref name="text"/> split on commas and trimmed, blank entries left out.</summary>
    public static FomReadOnlyList<string> ParseEnumeratorNames(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return FomReadOnlyList<string>.Empty;
        }

        var names = new List<string>();
        foreach (var token in text.Split(ListSeparator)) {
            var name = token.Trim();
            if (name.Length > 0) {
                names.Add(name);
            }
        }

        return FomReadOnlyList<string>.Frozen(names);
    }

    /// <summary>True when <paramref name="enumeratorNames"/> lists <c>HLAother</c>, in any case.</summary>
    public static bool ListsOther(IReadOnlyList<string> enumeratorNames) {
        foreach (var name in enumeratorNames) {
            if (IsKeyword(name, HlaOther)) {
                return true;
            }
        }

        return false;
    }

    private static bool IsKeyword(string name, string keyword) =>
        string.Equals(name, keyword, StringComparison.OrdinalIgnoreCase);
}
