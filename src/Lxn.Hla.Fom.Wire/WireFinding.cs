using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// One finding from the model, the decoder, path resolution or the builder. Immutable, so any
/// number of threads may read it at once.
/// </summary>
/// <remarks>Wire creates every finding; there is no public constructor in 0.1.</remarks>
public sealed class WireFinding {
    private WireFinding(
        WireFindingKind kind,
        DiagnosticSeverity severity,
        int? offset,
        int? length,
        string fieldPath,
        string? typeName,
        string message,
        string? expected,
        string? actual,
        IReadOnlyList<string>? choices) {
        Kind = kind;
        Code = "WIRE" + ((int)kind).ToString("D4", CultureInfo.InvariantCulture);
        Severity = severity;
        Offset = offset;
        Length = length;
        FieldPath = fieldPath;
        TypeName = typeName;
        Message = message;
        Expected = expected;
        Actual = actual;
        // Copied, so no list a caller or Wire holds can change the finding.
        Choices = choices is null || choices.Count == 0 ? Array.Empty<string>() : new ReadOnlyCollection<string>(choices.ToArray());
    }

    /// <summary>What the finding is.</summary>
    public WireFindingKind Kind { get; }

    /// <summary><c>"WIRE"</c> and the kind's value in four digits, for example <c>"WIRE1001"</c>. Stable.</summary>
    public string Code { get; }

    /// <summary>Fixed per kind, except WIRE2009, which is Info for a member whose datatype is NA or missing.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Where in the value; null for model and path findings.</summary>
    public int? Offset { get; }

    /// <summary>How many octets; null when <see cref="Offset"/> is null.</summary>
    public int? Length { get; }

    /// <summary>
    /// The path concerned: <c>""</c> for the whole value or type, the path reached so far for a
    /// path error, a field within the type for a model finding. Never null.
    /// </summary>
    public string FieldPath { get; }

    /// <summary>The datatype at that location, or the type a model finding is about.</summary>
    public string? TypeName { get; }

    /// <summary>Display text (invariant culture) of what was expected; no wording contract.</summary>
    public string? Expected { get; }

    /// <summary>Display text of what was found; no wording contract.</summary>
    public string? Actual { get; }

    /// <summary>
    /// For a missing or unknown variant choice (WIRE4006, WIRE4007), the enumerator names that select an
    /// alternative (for an integer discriminant, the values the alternatives claim); empty otherwise.
    /// Never null, and a copy no caller can change.
    /// </summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>A readable sentence; no wording contract.</summary>
    public string Message { get; }

    /// <summary>For example <c>"WIRE1001 Error Spatial: ..."</c>. For logs, with no wording contract.</summary>
    public override string ToString() {
        var text = new StringBuilder(Code).Append(' ').Append(Severity);
        if (Offset is { } offset) {
            text.Append(" @").Append(offset.ToString(CultureInfo.InvariantCulture))
                .Append('+').Append((Length ?? 0).ToString(CultureInfo.InvariantCulture));
        }

        var subject = FieldPath.Length > 0 ? FieldPath : TypeName;
        if (!string.IsNullOrEmpty(subject)) {
            text.Append(' ').Append(subject);
        }

        return text.Append(": ").Append(Message).ToString();
    }

    /// <summary>
    /// A model finding (WIRE1xxx) about the datatype <paramref name="typeName"/>, or about its field
    /// <paramref name="fieldPath"/> when given: no offset, length or choices.
    /// </summary>
    internal static WireFinding ForModel(WireFindingKind kind, string typeName, string message, string fieldPath = "") =>
        new(kind, FindingSeverity.Of(kind), null, null, fieldPath, typeName, message, null, null, null);

    /// <summary>
    /// A path finding (WIRE4xxx) at <paramref name="fieldPath"/>, the path reached so far, about the
    /// type <paramref name="typeName"/> found there: no offset or length.
    /// </summary>
    internal static WireFinding ForPath(
        WireFindingKind kind,
        string fieldPath,
        string? typeName,
        string message,
        string? expected = null,
        string? actual = null,
        IReadOnlyList<string>? choices = null) =>
        new(kind, FindingSeverity.Of(kind), null, null, fieldPath, typeName, message, expected, actual, choices);

    /// <summary>
    /// A builder finding (WIRE5xxx, or a WIRE4xxx raised while laying a value out) at
    /// <paramref name="fieldPath"/>, about the type <paramref name="typeName"/> found there; with the
    /// <paramref name="length"/> octets written at <paramref name="offset"/> when the value has been laid out.
    /// </summary>
    internal static WireFinding ForBuilder(
        WireFindingKind kind,
        string fieldPath,
        string? typeName,
        string message,
        string? expected = null,
        string? actual = null,
        int? offset = null,
        int? length = null) =>
        new(kind, FindingSeverity.Of(kind), offset, offset is null ? null : length, fieldPath, typeName, message, expected, actual, null);

    /// <summary>
    /// A decode finding (WIRE2xxx, WIRE3xxx) about the <paramref name="length"/> octets at
    /// <paramref name="offset"/> from the start of the decoded range, at <paramref name="fieldPath"/>,
    /// whose type is <paramref name="typeName"/>; the kind's severity unless <paramref name="severity"/> is given.
    /// </summary>
    internal static WireFinding ForDecode(
        WireFindingKind kind,
        int offset,
        int length,
        string fieldPath,
        string typeName,
        string message,
        string? expected,
        string? actual,
        DiagnosticSeverity? severity = null) =>
        new(kind, severity ?? FindingSeverity.Of(kind), offset, length, fieldPath, typeName, message, expected, actual, null);
}
