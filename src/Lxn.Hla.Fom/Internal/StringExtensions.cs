using System;

namespace Lxn.Hla.Fom.Internal;

/// <summary>String overloads that exist in modern .NET but not in netstandard2.0.</summary>
internal static class StringExtensions {
    public static bool Contains(this string text, string value, StringComparison comparison) =>
        text.IndexOf(value, comparison) >= 0;

    public static bool EndsWith(this string text, char value) =>
        text.Length > 0 && text[text.Length - 1] == value;
}
