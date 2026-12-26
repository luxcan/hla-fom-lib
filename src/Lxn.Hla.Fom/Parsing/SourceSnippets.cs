using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>Copies the source lines around a parse diagnostic into its <see cref="DiagnosticSnippet"/>.</summary>
internal static class SourceSnippets {
    /// <summary>How many lines are kept before and after the problem line.</summary>
    private const int ContextLines = 2;

    /// <summary>The longest a snippet line may be; longer lines are cut.</summary>
    private const int MaxLineLength = 160;

    /// <summary>
    /// Gives every warning and error of <paramref name="document"/> that has a line, and no snippet
    /// yet, the source lines around it. Info diagnostics get none.
    /// </summary>
    /// <param name="document">The parsed document, not yet sealed.</param>
    /// <param name="readText">Gives the text the document was parsed from; called only when a diagnostic needs it.</param>
    public static void Attach(FomDocument document, Func<string> readText) {
        var diagnostics = document.Diagnostics;
        IReadOnlyList<string>? lines = null;

        for (var i = 0; i < diagnostics.Count; i++) {
            var diagnostic = diagnostics[i];
            if (diagnostic.Severity == DiagnosticSeverity.Info || diagnostic.Line is not { } line || diagnostic.Snippet is not null) {
                continue;
            }

            lines ??= SplitLines(readText());
            var snippet = Create(lines, line, diagnostic.Column);
            if (snippet is not null) {
                diagnostics.Replace(i, diagnostic.WithSnippet(snippet));
            }
        }
    }

    /// <summary>
    /// The snippet around <paramref name="line"/>, marking the token that starts at
    /// <paramref name="column"/>, or at the first non-blank character when the column is not known.
    /// Null when the line is not in the text, or the mark starts beyond the cut-off.
    /// </summary>
    public static DiagnosticSnippet? Create(IReadOnlyList<string> lines, int line, int? column) {
        if (line < 1 || line > lines.Count) {
            return null;
        }

        var problem = lines[line - 1];
        var markColumn = Math.Min(column ?? FirstNonBlankColumn(problem), problem.Length + 1);
        if (markColumn > MaxLineLength) {
            return null;
        }

        var first = Math.Max(1, line - ContextLines);
        var last = Math.Min(lines.Count, line + ContextLines);
        var kept = new List<string>(last - first + 1);
        for (var number = first; number <= last; number++) {
            kept.Add(Cut(lines[number - 1]));
        }

        var shown = kept[line - first];
        var markLength = Math.Min(TokenLength(problem, markColumn), shown.Length + 2 - markColumn);
        return new DiagnosticSnippet(first, kept, line, markColumn, Math.Max(1, markLength));
    }

    /// <summary>
    /// Splits text into lines the way XML and the S-expression reader count them: CR LF, a lone CR
    /// and a lone LF each end one line.
    /// </summary>
    public static IReadOnlyList<string> SplitLines(string text) {
        var lines = new List<string>();
        var start = 0;
        var i = 0;
        while (i < text.Length) {
            var c = text[i];
            if (c != '\r' && c != '\n') {
                i++;
                continue;
            }

            lines.Add(text[start..i]);
            i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
            start = i;
        }

        lines.Add(text[start..]);
        return lines;
    }

    private static string Cut(string line) => line.Length <= MaxLineLength ? line : line[..MaxLineLength];

    private static int FirstNonBlankColumn(string line) {
        for (var i = 0; i < line.Length; i++) {
            if (!char.IsWhiteSpace(line[i])) {
                return i + 1;
            }
        }

        return 1;
    }

    /// <summary>
    /// How long the token at <paramref name="column"/> is: its first character (with the <c>/</c>
    /// of a closing tag), then every following character up to white space or markup
    /// (<c>&lt; &gt; / ( ) "</c>), so <c>(attribute</c> or <c>&lt;objectClass</c> is marked. At least 1.
    /// </summary>
    private static int TokenLength(string line, int column) {
        var start = column - 1;
        if (start >= line.Length) {
            return 1;
        }

        var end = start + 1;
        if (line[start] == '<' && end < line.Length && line[end] == '/') {
            end++;
        }

        while (end < line.Length && !char.IsWhiteSpace(line[end]) && line[end] is not ('<' or '>' or '/' or '(' or ')' or '"')) {
            end++;
        }

        return end - start;
    }
}
