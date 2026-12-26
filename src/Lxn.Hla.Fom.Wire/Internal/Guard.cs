using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Lxn.Hla.Fom.Wire.Internal;

/// <summary>
/// Argument checks for programmer errors, which throw; content problems become findings instead.
/// <c>ArgumentNullException.ThrowIfNull</c> is not in netstandard2.0.
/// </summary>
internal static class Guard {
    /// <summary>Throws <see cref="ArgumentNullException"/> when <paramref name="value"/> is null.</summary>
    public static void NotNull([NotNull] object? value, [CallerArgumentExpression(nameof(value))] string? parameterName = null) {
        if (value is null) {
            throw new ArgumentNullException(parameterName);
        }
    }

    /// <summary>Throws <see cref="ArgumentOutOfRangeException"/> when <paramref name="value"/> is below zero.</summary>
    public static void NotNegative(int value, [CallerArgumentExpression(nameof(value))] string? parameterName = null) {
        if (value < 0) {
            throw new ArgumentOutOfRangeException(parameterName, value, "The value must not be negative.");
        }
    }

    /// <summary>
    /// Throws <see cref="ArgumentNullException"/> when <paramref name="buffer"/> is null, and
    /// <see cref="ArgumentOutOfRangeException"/> when <c>buffer[offset .. offset + count)</c> does not lie inside it.
    /// </summary>
    public static void WithinBuffer(byte[]? buffer, int offset, int count) {
        NotNull(buffer);
        if (offset < 0 || offset > buffer.Length) {
            throw new ArgumentOutOfRangeException(
                nameof(offset), offset, $"The offset must lie between 0 and the buffer length ({buffer.Length}).");
        }

        if (count < 0 || count > buffer.Length - offset) {
            throw new ArgumentOutOfRangeException(
                nameof(count), count, $"The count must lie between 0 and the octets after the offset ({buffer.Length - offset}).");
        }
    }
}
