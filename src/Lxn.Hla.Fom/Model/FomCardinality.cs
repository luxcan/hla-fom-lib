using System;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>A parsed cardinality: how many elements a value holds. <see cref="Text"/> keeps the raw text.</summary>
/// <remarks>
/// Parsing never throws: text it cannot read gives <see cref="FomCardinalityKind.Unrecognized"/>
/// with the text kept. Two cardinalities are equal when their kind, text (ordinal) and bounds are.
/// </remarks>
public readonly struct FomCardinality : IEquatable<FomCardinality> {
    private const string Dynamic = "Dynamic";
    private const string RangeSeparator = "..";

    private FomCardinality(FomCardinalityKind kind, string? text, int? minimum, int? maximum) {
        Kind = kind;
        Text = text;
        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>The shape of the text.</summary>
    public FomCardinalityKind Kind { get; }

    /// <summary>The raw text exactly as written, or null when there was none.</summary>
    public string? Text { get; }

    /// <summary>
    /// The least element count: the lower bound of a <see cref="FomCardinalityKind.Range"/>, or the
    /// count of a <see cref="FomCardinalityKind.Fixed"/> cardinality. Null for the other kinds.
    /// </summary>
    public int? Minimum { get; }

    /// <summary>
    /// The greatest element count: the upper bound of a <see cref="FomCardinalityKind.Range"/> (null
    /// when the range is open, such as <c>1+</c>), or the count of a
    /// <see cref="FomCardinalityKind.Fixed"/> cardinality. Null for the other kinds.
    /// </summary>
    public int? Maximum { get; }

    /// <summary>Reads a cardinality. Never throws.</summary>
    /// <param name="text">The raw text, or null.</param>
    /// <returns>
    /// <see cref="FomCardinalityKind.Unspecified"/> for null or blank text;
    /// <see cref="FomCardinalityKind.Fixed"/> for a count such as <c>3</c>;
    /// <see cref="FomCardinalityKind.Dynamic"/> for <c>Dynamic</c> (any case);
    /// <see cref="FomCardinalityKind.Range"/> for <c>[1..10]</c>, or for <c>n+</c> with no upper bound;
    /// <see cref="FomCardinalityKind.Unrecognized"/> for anything else, including a multi-dimensional
    /// cardinality and a range whose lower bound exceeds its upper bound. Counts are non-negative
    /// decimal numbers; white space around the whole text and around range bounds is ignored.
    /// <see cref="Text"/> is always <paramref name="text"/> unchanged.
    /// </returns>
    public static FomCardinality Parse(string? text) {
        if (StringChecks.IsNullOrWhiteSpace(text)) {
            return new FomCardinality(FomCardinalityKind.Unspecified, text, null, null);
        }

        var trimmed = text.Trim();
        if (string.Equals(trimmed, Dynamic, StringComparison.OrdinalIgnoreCase)) {
            return new FomCardinality(FomCardinalityKind.Dynamic, text, null, null);
        }

        if (TypedValueParsers.TryParseCount(trimmed, out var count)) {
            return new FomCardinality(FomCardinalityKind.Fixed, text, count, count);
        }

        if (trimmed.EndsWith('+') && TypedValueParsers.TryParseCount(trimmed.Substring(0, trimmed.Length - 1), out var lowerBound)) {
            return new FomCardinality(FomCardinalityKind.Range, text, lowerBound, null);
        }

        if (TryParseBoundedRange(trimmed, out var minimum, out var maximum)) {
            return new FomCardinality(FomCardinalityKind.Range, text, minimum, maximum);
        }

        return new FomCardinality(FomCardinalityKind.Unrecognized, text, null, null);
    }

    /// <summary>True when the two cardinalities are equal; see <see cref="Equals(FomCardinality)"/>.</summary>
    public static bool operator ==(FomCardinality left, FomCardinality right) => left.Equals(right);

    /// <summary>True when the two cardinalities differ; see <see cref="Equals(FomCardinality)"/>.</summary>
    public static bool operator !=(FomCardinality left, FomCardinality right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(FomCardinality other) =>
        Kind == other.Kind &&
        string.Equals(Text, other.Text, StringComparison.Ordinal) &&
        Minimum == other.Minimum &&
        Maximum == other.Maximum;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FomCardinality other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() {
        unchecked {
            var hash = (int)Kind;
            hash = (hash * 397) ^ (Text is null ? 0 : StringComparer.Ordinal.GetHashCode(Text));
            hash = (hash * 397) ^ Minimum.GetHashCode();
            return (hash * 397) ^ Maximum.GetHashCode();
        }
    }

    /// <summary>The raw text, or an empty string when there was none.</summary>
    public override string ToString() => Text ?? string.Empty;

    /// <summary>Reads <c>[min..max]</c>, both bounds counts and <c>min &lt;= max</c>, with exactly one separator.</summary>
    private static bool TryParseBoundedRange(string trimmed, out int minimum, out int maximum) {
        minimum = 0;
        maximum = 0;
        if (trimmed.Length < 2 || trimmed[0] != '[' || !trimmed.EndsWith(']')) {
            return false;
        }

        var inner = trimmed.Substring(1, trimmed.Length - 2);
        var separator = inner.IndexOf(RangeSeparator, StringComparison.Ordinal);
        if (separator < 0 || inner.IndexOf(RangeSeparator, separator + RangeSeparator.Length, StringComparison.Ordinal) >= 0) {
            return false;
        }

        return TypedValueParsers.TryParseCount(inner.Substring(0, separator).Trim(), out minimum)
            && TypedValueParsers.TryParseCount(inner.Substring(separator + RangeSeparator.Length).Trim(), out maximum)
            && minimum <= maximum;
    }
}
