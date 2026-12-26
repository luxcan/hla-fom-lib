using System;

namespace Lxn.Hla.Fom.Wire.Internal;

/// <summary>
/// How Wire compares FOM names, keywords and field paths: ordinally, ignoring case, as
/// <c>FomDocument.TryResolveDataType</c> does. Never culture-sensitive.
/// </summary>
internal static class NameComparison {
    /// <summary>The comparer for dictionaries and sets keyed by a name or a path.</summary>
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>True when both names are equal ignoring case, or both are null.</summary>
    public static bool AreEqual(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when <paramref name="text"/>, trimmed, equals <paramref name="keyword"/> ignoring case;
    /// for example an <c>Encoding</c> of " hlaFixedRecord " is the <c>HLAfixedRecord</c> keyword. False for null.
    /// </summary>
    public static bool IsKeyword(string? text, string keyword) =>
        text is not null && string.Equals(text.Trim(), keyword, StringComparison.OrdinalIgnoreCase);
}
