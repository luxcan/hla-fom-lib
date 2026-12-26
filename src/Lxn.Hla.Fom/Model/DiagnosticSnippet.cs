using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// The source lines around one <see cref="FomDiagnostic"/>, with the offending span marked: what the
/// parser saw, so the diagnostic can be shown without opening the file. Data only; each application
/// formats it.
/// </summary>
/// <remarks>
/// The library fills one only for warnings and errors that have a place in one file: up to 2 lines
/// before the problem line, the problem line itself and up to 2 lines after, each cut to 160
/// characters with tabs kept. Merge, loader and completeness diagnostics have no single place in a
/// file and carry none.
/// </remarks>
public sealed class DiagnosticSnippet {
    /// <summary>Creates a snippet, for applications that store and rebuild diagnostics.</summary>
    /// <param name="firstLineNumber">The 1-based line number of the first entry of <paramref name="lines"/>.</param>
    /// <param name="lines">The source lines, in order; copied.</param>
    /// <param name="markLine">The 1-based line number the mark is on; one of the lines given.</param>
    /// <param name="markColumn">The 1-based column where the mark starts; at most one past the end of its line.</param>
    /// <param name="markLength">How many characters the mark covers; at least 1, and it may reach at most one past the end of its line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lines"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="lines"/> is empty or contains a null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="firstLineNumber"/> is less than 1, or the mark does not lie inside the lines.
    /// </exception>
    public DiagnosticSnippet(int firstLineNumber, IReadOnlyList<string> lines, int markLine, int markColumn, int markLength) {
        Guard.NotNull(lines);
        if (firstLineNumber < 1) {
            throw new ArgumentOutOfRangeException(nameof(firstLineNumber), firstLineNumber, "Line numbers start at 1.");
        }

        var copy = new List<string>(lines.Count);
        foreach (var line in lines) {
            if (line is null) {
                throw new ArgumentException("Snippet lines cannot contain null.", nameof(lines));
            }

            copy.Add(line);
        }

        if (copy.Count == 0) {
            throw new ArgumentException("A snippet needs at least one line.", nameof(lines));
        }

        if (markLine < firstLineNumber || markLine >= firstLineNumber + copy.Count) {
            throw new ArgumentOutOfRangeException(nameof(markLine), markLine, "The marked line is not one of the snippet's lines.");
        }

        var markedText = copy[markLine - firstLineNumber];
        if (markColumn < 1 || markColumn > markedText.Length + 1) {
            throw new ArgumentOutOfRangeException(nameof(markColumn), markColumn, "The mark does not start on its line.");
        }

        if (markLength < 1 || markColumn + markLength > markedText.Length + 2) {
            throw new ArgumentOutOfRangeException(nameof(markLength), markLength, "The mark does not fit on its line.");
        }

        FirstLineNumber = firstLineNumber;
        Lines = FomReadOnlyList<string>.Frozen(copy);
        MarkLine = markLine;
        MarkColumn = markColumn;
        MarkLength = markLength;
    }

    /// <summary>The 1-based line number of <c>Lines[0]</c>.</summary>
    public int FirstLineNumber { get; }

    /// <summary>The source lines, in order, each without its line break.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>The 1-based line number the mark is on.</summary>
    public int MarkLine { get; }

    /// <summary>The 1-based column where the mark starts.</summary>
    public int MarkColumn { get; }

    /// <summary>How many characters the mark covers (at least 1).</summary>
    public int MarkLength { get; }
}
