using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>
/// The field path grammar (docs/wire-design.md, "Field paths and choices"): segments separated by
/// <c>.</c>, each a name with any number of <c>[i]</c> subscripts; only the first segment may have
/// no name, when the path starts with a subscript. Indexes are non-negative decimal integers.
/// </summary>
internal static class FieldPathSyntax {
    /// <summary>
    /// Splits <paramref name="path"/> into its segments; <c>""</c> has none. Names are kept as spelt
    /// and may hold any character but <c>.</c>, <c>[</c> and <c>]</c>.
    /// </summary>
    /// <param name="path">The path text.</param>
    /// <param name="segments">The segments, in order.</param>
    /// <param name="problem">Otherwise what is malformed, for a WIRE4001 message.</param>
    /// <returns>True when the path is well formed.</returns>
    public static bool TryParse(string path, out List<PathSegment> segments, [NotNullWhen(false)] out string? problem) {
        segments = new List<PathSegment>();
        problem = null;
        var position = 0;
        while (position < path.Length) {
            var start = position;
            while (position < path.Length && path[position] is not ('.' or '[' or ']')) {
                position++;
            }

            var name = path.Substring(start, position - start);
            var indexes = new List<int>();
            while (position < path.Length && path[position] == '[') {
                var close = path.IndexOf(']', position + 1);
                if (close < 0) {
                    problem = $"the '[' at position {position} is never closed";
                    return false;
                }

                var digits = path.Substring(position + 1, close - position - 1);
                if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var index)) {
                    problem = $"the subscript '[{digits}]' is not a decimal integer from 0 to {int.MaxValue}";
                    return false;
                }

                indexes.Add(index);
                position = close + 1;
            }

            if (name.Length == 0 && (segments.Count > 0 || indexes.Count == 0)) {
                problem = $"the segment at position {start} has no name";
                return false;
            }

            segments.Add(new PathSegment(name, indexes));
            if (position < path.Length && path[position] != '.') {
                problem = $"'{path[position]}' at position {position} must be '.' or '['";
                return false;
            }

            if (position == path.Length - 1) {
                problem = "the path ends with '.'";
                return false;
            }

            position++;
        }

        return true;
    }

    /// <summary>The path of the field or segment <paramref name="name"/> under <paramref name="parent"/>.</summary>
    public static string Child(string parent, string name) => parent.Length == 0 ? name : parent + "." + name;

    /// <summary>The path of element <paramref name="index"/> of the array at <paramref name="parent"/>.</summary>
    public static string Element(string parent, int index) => parent + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";

    /// <summary>The element of the array at <paramref name="parent"/> that <paramref name="path"/> names or goes through, ignoring case.</summary>
    /// <returns>False when the path is not one of an element of that array.</returns>
    public static bool TryReadElement(string path, string parent, out int index) {
        index = 0;
        var start = parent.Length + 1;
        if (path.Length <= start || path[parent.Length] != '[' || !path.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var close = path.IndexOf(']', start);
        return close >= 0 && int.TryParse(path.Substring(start, close - start), NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    /// <summary>The path for a message: quoted, or "the root" for <c>""</c>.</summary>
    public static string Describe(string path) => path.Length == 0 ? "the root" : "'" + path + "'";
}
