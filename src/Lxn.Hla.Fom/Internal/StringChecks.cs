using System.Diagnostics.CodeAnalysis;

namespace Lxn.Hla.Fom.Internal;

/// <summary>
/// <see cref="string.IsNullOrEmpty"/> and <see cref="string.IsNullOrWhiteSpace"/> with the
/// null-state annotations that netstandard2.0 lacks, so a checked string counts as non-null.
/// </summary>
internal static class StringChecks {
    public static bool IsNullOrEmpty([NotNullWhen(false)] string? value) => string.IsNullOrEmpty(value);

    public static bool IsNullOrWhiteSpace([NotNullWhen(false)] string? value) => string.IsNullOrWhiteSpace(value);
}
