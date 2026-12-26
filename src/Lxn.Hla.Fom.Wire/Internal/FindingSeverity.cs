using System;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire.Internal;

/// <summary>
/// The severity each <see cref="WireFindingKind"/> has (docs/wire-design.md, "Findings and codes"): fixed
/// per kind, except WIRE2009, which is Info for a member whose datatype is NA or missing (<see cref="OfUnresolved"/>).
/// </summary>
internal static class FindingSeverity {
    /// <summary>The severity of WIRE2009 for a type unresolved for <paramref name="reason"/>.</summary>
    public static DiagnosticSeverity OfUnresolved(WireFindingKind reason) =>
        reason is WireFindingKind.NotApplicable or WireFindingKind.NoTypeInformation
            ? DiagnosticSeverity.Info
            : Of(WireFindingKind.UnresolvedType);

    /// <summary>The fixed severity of <paramref name="kind"/>; for WIRE2009, its usual one.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a kind Wire raises.</exception>
    public static DiagnosticSeverity Of(WireFindingKind kind) => kind switch {
        WireFindingKind.UndefinedDataType => DiagnosticSeverity.Error,
        WireFindingKind.UnsupportedEncoding => DiagnosticSeverity.Error,
        WireFindingKind.RecursiveType => DiagnosticSeverity.Error,
        WireFindingKind.UnsupportedConstruct => DiagnosticSeverity.Error,
        WireFindingKind.InvalidRepresentation => DiagnosticSeverity.Error,
        WireFindingKind.InvalidDiscriminant => DiagnosticSeverity.Error,
        WireFindingKind.InconsistentDefinition => DiagnosticSeverity.Warning,
        WireFindingKind.EnumeratorValuesUnknown => DiagnosticSeverity.Warning,
        WireFindingKind.ByteOrderNotStated => DiagnosticSeverity.Warning,
        WireFindingKind.NotApplicable => DiagnosticSeverity.Info,
        WireFindingKind.NoTypeInformation => DiagnosticSeverity.Info,
        WireFindingKind.TooShort => DiagnosticSeverity.Error,
        WireFindingKind.TrailingBytes => DiagnosticSeverity.Warning,
        WireFindingKind.NonZeroPadding => DiagnosticSeverity.Warning,
        WireFindingKind.CountExceedsRemaining => DiagnosticSeverity.Error,
        WireFindingKind.NegativeCount => DiagnosticSeverity.Error,
        WireFindingKind.CountOutsideCardinality => DiagnosticSeverity.Warning,
        WireFindingKind.PartialElement => DiagnosticSeverity.Error,
        WireFindingKind.PaddingAbsent => DiagnosticSeverity.Info,
        WireFindingKind.UnresolvedType => DiagnosticSeverity.Warning,
        WireFindingKind.LimitExceeded => DiagnosticSeverity.Warning,
        WireFindingKind.PayloadSizeMismatch => DiagnosticSeverity.Error,
        WireFindingKind.EnumValueNotInFom => DiagnosticSeverity.Warning,
        WireFindingKind.NoMatchingAlternative => DiagnosticSeverity.Error,
        WireFindingKind.InvalidString => DiagnosticSeverity.Warning,
        WireFindingKind.ByteOrderMarkPresent => DiagnosticSeverity.Warning,
        WireFindingKind.StringNotTerminated => DiagnosticSeverity.Warning,
        WireFindingKind.NoAlternativeDefined => DiagnosticSeverity.Info,
        WireFindingKind.PathSyntax => DiagnosticSeverity.Error,
        WireFindingKind.RootNameMismatch => DiagnosticSeverity.Error,
        WireFindingKind.UnknownField => DiagnosticSeverity.Error,
        WireFindingKind.NotIndexable => DiagnosticSeverity.Error,
        WireFindingKind.IndexOutOfRange => DiagnosticSeverity.Error,
        WireFindingKind.VariantChoiceRequired => DiagnosticSeverity.Error,
        WireFindingKind.UnknownAlternative => DiagnosticSeverity.Error,
        WireFindingKind.OffsetDependsOnData => DiagnosticSeverity.Error,
        WireFindingKind.CountRequired => DiagnosticSeverity.Error,
        WireFindingKind.UnresolvedPath => DiagnosticSeverity.Error,
        WireFindingKind.ValueOutOfRange => DiagnosticSeverity.Error,
        WireFindingKind.WrongValueKind => DiagnosticSeverity.Error,
        WireFindingKind.UnknownEnumerator => DiagnosticSeverity.Error,
        WireFindingKind.TextNotEncodable => DiagnosticSeverity.Error,
        WireFindingKind.WrongByteCount => DiagnosticSeverity.Error,
        WireFindingKind.ValueNotSet => DiagnosticSeverity.Info,
        WireFindingKind.TypeNotEncodable => DiagnosticSeverity.Error,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Wire never raises this kind."),
    };
}
