using System;
using System.Runtime.CompilerServices;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Argument checks; <c>ArgumentNullException.ThrowIfNull</c> is not in netstandard2.0.</summary>
internal static class Guard {
    /// <summary>Throws <see cref="ArgumentNullException"/> when <paramref name="value"/> is null.</summary>
    public static void NotNull(object? value, [CallerArgumentExpression(nameof(value))] string? parameterName = null) {
        if (value is null) {
            throw new ArgumentNullException(parameterName);
        }
    }

    /// <summary>Throws <see cref="ArgumentOutOfRangeException"/> when <paramref name="value"/> is not a named member of its enum.</summary>
    public static void Defined<TEnum>(TEnum value, [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where TEnum : struct, Enum {
        if (!Enum.IsDefined(typeof(TEnum), value)) {
            throw new ArgumentOutOfRangeException(parameterName, value, $"{value} is not a defined {typeof(TEnum).Name} value.");
        }
    }
}
