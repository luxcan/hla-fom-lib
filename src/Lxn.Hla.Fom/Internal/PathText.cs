using System;
using System.IO;

namespace Lxn.Hla.Fom.Internal;

/// <summary>Path handling that must never throw while a message is being written.</summary>
internal static class PathText {
    /// <summary>
    /// The file name of <paramref name="path"/>, or the path itself when it is not a valid path:
    /// on .NET Framework <see cref="Path.GetFileName(string)"/> throws for characters such as <c>|</c>.
    /// </summary>
    public static string? FileNameOf(string? path) {
        try {
            return Path.GetFileName(path);
        } catch (ArgumentException) {
            return path;
        }
    }
}
