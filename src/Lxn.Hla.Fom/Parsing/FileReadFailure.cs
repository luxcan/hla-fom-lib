using System;
using System.IO;
using System.Security;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// Why a FOM file could not be read, as a diagnostic code and a plain message that names the file.
/// The system's own text, which may be in the machine's language, is added only where it helps.
/// </summary>
internal static class FileReadFailure {
    /// <summary>The Windows error for a file another process holds open without sharing it.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>The Windows error for a file region another process has locked.</summary>
    private const int LockViolation = unchecked((int)0x80070021);

    /// <summary>True for the exceptions reading a file or a stream can raise because of the file, not the caller.</summary>
    public static bool IsFileFailure(Exception ex) =>
        ex is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException
            or SecurityException
            or ObjectDisposedException
            or OutOfMemoryException;

    /// <summary>The diagnostic for a missing or blank path.</summary>
    public static FomDiagnostic NoPath() =>
        FomDiagnostic.Create(FomDiagnosticCodes.NoFilePath, DiagnosticSeverity.Error, "No file path was given.");

    /// <summary>The diagnostic for a file too large to read into memory.</summary>
    public static FomDiagnostic TooLarge(string path) =>
        Error(FomDiagnosticCodes.FileTooLarge, $"'{NameOf(path)}' is too large to load{Where(path)}.");

    /// <summary>The diagnostic for <paramref name="ex"/>, raised while reading <paramref name="path"/>.</summary>
    /// <param name="ex">An exception for which <see cref="IsFileFailure"/> is true, or any other one a stream raised.</param>
    /// <param name="path">The file, or the name standing in for it.</param>
    public static FomDiagnostic From(Exception ex, string path) {
        var name = NameOf(path);
        return ex switch {
            FileNotFoundException or DirectoryNotFoundException => Error(FomDiagnosticCodes.FileNotFound,
                $"The file '{name}' does not exist: {path}"),
            UnauthorizedAccessException or SecurityException => Error(FomDiagnosticCodes.FileAccessDenied,
                $"No permission to read '{name}'{Where(path)}."),
            IOException io when io.HResult is SharingViolation or LockViolation => Error(FomDiagnosticCodes.FileInUse,
                $"'{name}' is open in another program and could not be read{Where(path)}."),
            OutOfMemoryException => TooLarge(path),
            ArgumentException or NotSupportedException => Error(FomDiagnosticCodes.FileUnreadable,
                $"'{path}' is not a valid file path."),
            _ => Error(FomDiagnosticCodes.FileUnreadable,
                $"'{name}' could not be read{Where(path)}: {ex.Message}"),
        };
    }

    private static FomDiagnostic Error(string code, string message) =>
        FomDiagnostic.Create(code, DiagnosticSeverity.Error, message);

    /// <summary>" (full path)" after a file name, or nothing when the path is just the name (as for a stream).</summary>
    private static string Where(string path) => NameOf(path) == path ? "" : $" ({path})";

    /// <summary>The file name of <paramref name="path"/>, or the path itself when it has none or is not a valid path.</summary>
    private static string NameOf(string path) {
        try {
            var name = Path.GetFileName(path);
            return string.IsNullOrEmpty(name) ? path : name;
        } catch (ArgumentException) {
            return path;
        }
    }
}
