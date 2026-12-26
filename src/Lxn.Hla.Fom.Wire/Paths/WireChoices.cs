using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Paths;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// Chosen variant alternatives and array counts, keyed by path. Immutable, with value equality, so
/// any number of threads may share one.
/// </summary>
/// <remarks>
/// Keys are paths as the caller spells them, subscripts included (<c>"Spatial"</c>,
/// <c>"Foo[2].Bar"</c>); they must match the path reached during resolution, ignoring case. Below a
/// non-record variant payload the payload segment is the enumerator chosen for that variant, whichever
/// of the alternative's enumerators a path uses. With no root name the root's own path is <c>""</c>.
/// </remarks>
public sealed class WireChoices : IEquatable<WireChoices> {
    /// <summary>The characters <see cref="ToString"/> escapes: its own separators and the escape itself.</summary>
    private static readonly char[] Separators = { '\\', ';', '=', '#' };

    private readonly Dictionary<string, string> _alternatives;
    private readonly Dictionary<string, int> _counts;

    private WireChoices(Dictionary<string, string> alternatives, Dictionary<string, int> counts) {
        _alternatives = alternatives;
        _counts = counts;
    }

    /// <summary>No choices.</summary>
    public static WireChoices Empty { get; } =
        new(new Dictionary<string, string>(NameComparison.Comparer), new Dictionary<string, int>(NameComparison.Comparer));

    /// <summary>
    /// Variant path to enumerator name, for example an <c>IDictionary&lt;string, string&gt;</c>.
    /// A later duplicate key (ignoring case) replaces an earlier one, spelling included.
    /// </summary>
    /// <param name="alternatives">The chosen enumerator name for each variant path.</param>
    /// <returns>Choices holding those alternatives and no counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alternatives"/>, a key or a value is null.</exception>
    public static WireChoices FromAlternatives(IEnumerable<KeyValuePair<string, string>> alternatives) {
        Guard.NotNull(alternatives);

        var chosen = new Dictionary<string, string>(NameComparison.Comparer);
        foreach (var pair in alternatives) {
            Guard.NotNull(pair.Key, nameof(alternatives));
            Guard.NotNull(pair.Value, nameof(alternatives));
            Replace(chosen, pair.Key, pair.Value);
        }

        return new WireChoices(chosen, Empty._counts);
    }

    /// <summary>A copy with this alternative set, replacing any for the same path (ignoring case).</summary>
    /// <param name="variantPath">The variant's path.</param>
    /// <param name="enumeratorName">An enumerator of the variant's discriminant.</param>
    /// <returns>The new choices; this instance is unchanged.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public WireChoices WithAlternative(string variantPath, string enumeratorName) {
        Guard.NotNull(variantPath);
        Guard.NotNull(enumeratorName);

        var alternatives = new Dictionary<string, string>(_alternatives, NameComparison.Comparer);
        Replace(alternatives, variantPath, enumeratorName);
        return new WireChoices(alternatives, _counts);
    }

    /// <summary>A copy with this array count set, replacing any for the same path (ignoring case).</summary>
    /// <param name="arrayPath">The array's path.</param>
    /// <param name="count">The element count, which may lie outside the array's cardinality.</param>
    /// <returns>The new choices; this instance is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arrayPath"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public WireChoices WithCount(string arrayPath, int count) {
        Guard.NotNull(arrayPath);
        Guard.NotNegative(count);

        var counts = new Dictionary<string, int>(_counts, NameComparison.Comparer);
        Replace(counts, arrayPath, count);
        return new WireChoices(_alternatives, counts);
    }

    /// <summary>
    /// A private copy of <paramref name="source"/> that <see cref="SetAlternative"/> and <see cref="SetCount"/>
    /// change in place, for <see cref="WireValueBuilder"/>: each choice it makes then costs O(1), not a copy
    /// of every entry. The builder never hands the copy out, so every instance callers see stays immutable.
    /// </summary>
    internal static WireChoices MutableCopyOf(WireChoices source) =>
        new(new Dictionary<string, string>(source._alternatives, NameComparison.Comparer), new Dictionary<string, int>(source._counts, NameComparison.Comparer));

    /// <summary>Sets an alternative in place, as <see cref="WithAlternative"/> does in a copy; only on a <see cref="MutableCopyOf"/>.</summary>
    internal void SetAlternative(string variantPath, string enumeratorName) => Replace(_alternatives, variantPath, enumeratorName);

    /// <summary>Sets a count in place, as <see cref="WithCount"/> does in a copy; only on a <see cref="MutableCopyOf"/>.</summary>
    internal void SetCount(string arrayPath, int count) => Replace(_counts, arrayPath, count);

    /// <summary>The elements of the array at <paramref name="arrayPath"/> that a choice or count was given for or inside, in increasing order.</summary>
    internal SortedSet<int> ElementsNamedIn(string arrayPath) {
        var elements = new SortedSet<int>();
        foreach (var path in _alternatives.Keys.Concat(_counts.Keys)) {
            if (FieldPathSyntax.TryReadElement(path, arrayPath, out var index)) {
                elements.Add(index);
            }
        }

        return elements;
    }

    /// <summary>The chosen enumerator name for this variant path, ignoring case.</summary>
    /// <param name="variantPath">The variant's path.</param>
    /// <param name="enumeratorName">The enumerator name as given, or null.</param>
    /// <returns>True when an alternative was chosen for the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="variantPath"/> is null.</exception>
    public bool TryGetAlternative(string variantPath, [NotNullWhen(true)] out string? enumeratorName) {
        Guard.NotNull(variantPath);

        return _alternatives.TryGetValue(variantPath, out enumeratorName);
    }

    /// <summary>The count for this array path, ignoring case.</summary>
    /// <param name="arrayPath">The array's path.</param>
    /// <param name="count">The count, or 0.</param>
    /// <returns>True when a count was given for the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arrayPath"/> is null.</exception>
    public bool TryGetCount(string arrayPath, out int count) {
        Guard.NotNull(arrayPath);

        return _counts.TryGetValue(arrayPath, out count);
    }

    /// <summary>Same alternatives and counts: keys compared ignoring case, enumerator names ordinally.</summary>
    /// <param name="other">The choices to compare with.</param>
    /// <returns>True when both hold the same entries.</returns>
    public bool Equals(WireChoices? other) {
        if (other is null) {
            return false;
        }

        if (ReferenceEquals(this, other)) {
            return true;
        }

        return _alternatives.Count == other._alternatives.Count &&
               _counts.Count == other._counts.Count &&
               _alternatives.All(pair => other._alternatives.TryGetValue(pair.Key, out var name) && string.Equals(name, pair.Value, StringComparison.Ordinal)) &&
               _counts.All(pair => other._counts.TryGetValue(pair.Key, out var count) && count == pair.Value);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as WireChoices);

    /// <inheritdoc/>
    public override int GetHashCode() {
        // Summed, so the order the entries were added in does not matter.
        var hash = 0;
        unchecked {
            foreach (var pair in _alternatives) {
                hash += (NameComparison.Comparer.GetHashCode(pair.Key) * 397) ^ StringComparer.Ordinal.GetHashCode(pair.Value);
            }

            foreach (var pair in _counts) {
                hash += (NameComparison.Comparer.GetHashCode(pair.Key) * 31) ^ pair.Value;
            }
        }

        return hash;
    }

    /// <summary>
    /// The canonical form: alternatives as <c>"PATH=Name"</c> and counts as <c>"PATH#n"</c>, sorted by
    /// key and joined by <c>";"</c>. Keys are upper-cased (invariant), so equal choices give equal
    /// text however their keys are spelt; enumerator names keep their spelling, as equality does. A
    /// <c>\</c>, <c>;</c>, <c>=</c> or <c>#</c> in a key or name is escaped with <c>\</c>, so different
    /// choices never give the same text. Stable, so it can serve as a cache key.
    /// </summary>
    public override string ToString() {
        var entries = _alternatives.Select(pair => (Key: CanonicalKey(pair.Key), IsCount: false, Value: Escaped(pair.Value)))
            .Concat(_counts.Select(pair => (Key: CanonicalKey(pair.Key), IsCount: true, Value: pair.Value.ToString(CultureInfo.InvariantCulture))))
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .ThenBy(entry => entry.IsCount)
            .Select(entry => entry.Key + (entry.IsCount ? "#" : "=") + entry.Value);
        return string.Join(";", entries);
    }

    /// <summary>A key as <see cref="ToString"/> writes it: upper-cased, as the ordinal ignoring-case comparer folds it, then escaped.</summary>
    private static string CanonicalKey(string key) => Escaped(key.ToUpperInvariant());

    /// <summary><paramref name="text"/> with each <c>\</c>, <c>;</c>, <c>=</c> and <c>#</c> preceded by <c>\</c>.</summary>
    private static string Escaped(string text) {
        if (text.IndexOfAny(Separators) < 0) {
            return text;
        }

        var escaped = new StringBuilder(text.Length + 4);
        foreach (var character in text) {
            if (Array.IndexOf(Separators, character) >= 0) {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    /// <summary>Sets the entry, so a later spelling of the key replaces the earlier one.</summary>
    private static void Replace<TValue>(Dictionary<string, TValue> entries, string key, TValue value) {
        entries.Remove(key);
        entries.Add(key, value);
    }
}
