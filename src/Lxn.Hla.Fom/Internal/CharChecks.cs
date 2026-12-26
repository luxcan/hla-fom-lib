namespace Lxn.Hla.Fom.Internal;

/// <summary>Character checks that exist in modern .NET but not in netstandard2.0.</summary>
internal static class CharChecks {
    /// <summary>True for '0'–'9' only; unlike <see cref="char.IsDigit(char)"/>, no other Unicode digits.</summary>
    public static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';
}
