using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// One node of a parenthesised FED expression.
/// </summary>
/// <remarks>
/// A list such as <c>(class Tug (attribute Fuel reliable timestamp))</c> becomes a node with
/// <see cref="Head"/> = <c>class</c>, <see cref="Atoms"/> = <c>[Tug]</c> and one entry in
/// <see cref="Children"/>. The reader deliberately splits the members of a list into "atoms"
/// (bare or quoted tokens) and "children" (nested lists); the relative order between the two
/// groups is not preserved, because no FED construct depends on it.
/// </remarks>
internal sealed class SExpression {
    private readonly List<string> _atoms = new();
    private readonly List<SExpression> _children = new();

    internal SExpression(int line, int column) {
        Line = line;
        Column = column;
    }

    /// <summary>1-based line of the opening parenthesis, or of the token for a bare atom.</summary>
    public int Line { get; }

    /// <summary>1-based column of the opening parenthesis, or of the token for a bare atom.</summary>
    public int Column { get; }

    /// <summary>
    /// The first token of the list, i.e. the element keyword. Null for a bare atom that sits
    /// outside any list, for the empty list <c>()</c>, and for a list that opens with a nested list.
    /// </summary>
    public string? Head { get; private set; }

    /// <summary>True when this node is a bare token that appeared outside any list.</summary>
    /// <remarks>Such a node carries its text as the single entry of <see cref="Atoms"/>.</remarks>
    public bool IsAtom { get; private set; }

    /// <summary>The non-list tokens that follow <see cref="Head"/>, in source order and unquoted.</summary>
    public IReadOnlyList<string> Atoms => _atoms;

    /// <summary>The nested lists of this node, in source order.</summary>
    public IReadOnlyList<SExpression> Children => _children;

    /// <summary>The child lists whose head matches <paramref name="head"/>, compared ordinal-ignore-case.</summary>
    public IEnumerable<SExpression> ChildrenNamed(string head) {
        if (StringChecks.IsNullOrEmpty(head)) {
            yield break;
        }

        foreach (var child in _children) {
            if (child.Head is not null && string.Equals(child.Head, head, StringComparison.OrdinalIgnoreCase)) {
                yield return child;
            }
        }
    }

    /// <summary>True when this node's head matches <paramref name="head"/>, compared ordinal-ignore-case.</summary>
    public bool HasHead(string head) =>
        Head is not null && string.Equals(Head, head, StringComparison.OrdinalIgnoreCase);

    /// <summary>The atom at <paramref name="index"/>, or null when the list is shorter than that.</summary>
    public string? Atom(int index) => index >= 0 && index < _atoms.Count ? _atoms[index] : null;

    /// <summary>Appends a token, promoting the very first one of a list to <see cref="Head"/>.</summary>
    internal void AddToken(string token) {
        if (Head is null && _atoms.Count == 0 && _children.Count == 0) {
            Head = token;
        } else {
            _atoms.Add(token);
        }
    }

    /// <summary>Turns this node into a bare atom carrying <paramref name="token"/>.</summary>
    internal void MarkAsAtom(string token) {
        IsAtom = true;
        _atoms.Add(token);
    }

    internal void AddChild(SExpression child) => _children.Add(child);

    public override string ToString() {
        if (IsAtom) {
            return _atoms.Count > 0 ? _atoms[0] : "";
        }

        return $"({Head ?? ""} atoms={_atoms.Count} children={_children.Count}) @{Line}";
    }
}

/// <summary>A problem found while tokenising, reported instead of thrown.</summary>
/// <param name="Line">1-based line the problem was noticed on.</param>
/// <param name="Column">1-based column of the character the problem is about.</param>
/// <param name="Message">Human-readable description.</param>
internal readonly record struct SExpressionProblem(int Line, int Column, string Message) {
    /// <summary>The problem as the warning a parser reports for it.</summary>
    public FomDiagnostic ToDiagnostic() =>
        FomDiagnostic.Create(FomDiagnosticCodes.MalformedSExpression, DiagnosticSeverity.Warning, Message, Line, Column);

    public override string ToString() => $"line {Line}: {Message}";
}

/// <summary>The outcome of reading one parenthesised document: what was understood, and what was not.</summary>
internal sealed class SExpressionDocument {
    internal SExpressionDocument(IReadOnlyList<SExpression> expressions, IReadOnlyList<SExpressionProblem> problems) {
        Expressions = expressions;
        Problems = problems;
    }

    /// <summary>Top-level expressions, in source order. A well-formed FED file has exactly one.</summary>
    public IReadOnlyList<SExpression> Expressions { get; }

    /// <summary>Tokenising problems (stray or missing parentheses, unterminated strings).</summary>
    public IReadOnlyList<SExpressionProblem> Problems { get; }
}

/// <summary>
/// A small, forgiving reader for the parenthesised syntax used by HLA 1.3 <c>.fed</c> files.
/// </summary>
/// <remarks>
/// <para>
/// Tokens are bare atoms delimited by whitespace, parentheses, <c>;</c> and <c>"</c>, or
/// double-quoted strings which may contain spaces and parentheses and are unquoted by the reader.
/// Inside a quoted string <c>\"</c> stands for a quote and <c>\\</c> for a backslash; any other
/// backslash is kept as written.
/// </para>
/// <para>
/// Some tools never escaped anything, so a value such as a folder path may end in a single
/// backslash right before its closing quote, e.g. <c>"logs\daily\"</c>. To read those files as
/// their authors meant, <c>\"</c> is taken as an escaped quote only when another quote follows later
/// on the same line; otherwise the backslash is kept and the quote closes the string. The price is
/// that such an unescaped value still runs on when another quoted value follows on its line, and
/// that a multi-line value whose line ends in an escaped quote is closed there instead.
/// </para>
/// <para>
/// A <c>;</c> outside a quoted string starts a comment that runs to the end of the line —
/// real FED files use <c>;;</c>, but a single <c>;</c> is accepted too.
/// </para>
/// <para>
/// The reader never throws on malformed content: unbalanced or missing parentheses and
/// unterminated strings are reported through <see cref="SExpressionDocument.Problems"/> while
/// everything that could be understood is still returned.
/// </para>
/// </remarks>
internal static class SExpressionReader {
    /// <summary>Reads <paramref name="reader"/> to the end and tokenises it.</summary>
    /// <param name="reader">Source of the document. Only a null value is an exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    public static SExpressionDocument Parse(TextReader reader) {
        Guard.NotNull(reader);
        return ParseText(reader.ReadToEnd() ?? string.Empty);
    }

    /// <summary>Tokenises text that is already in memory.</summary>
    public static SExpressionDocument ParseText(string? text) => ParseText(text, firstLine: 1, firstColumn: 1);

    /// <summary>
    /// Tokenises a piece of a larger text, numbering lines and columns as they are in that text.
    /// </summary>
    /// <param name="text">The piece to read.</param>
    /// <param name="firstLine">The 1-based line the piece starts on.</param>
    /// <param name="firstColumn">The 1-based column the piece starts at on its first line.</param>
    public static SExpressionDocument ParseText(string? text, int firstLine, int firstColumn) {
        var source = text ?? string.Empty;
        var top = new List<SExpression>();
        var problems = new List<SExpressionProblem>();
        var open = new Stack<SExpression>();

        var line = firstLine;
        var i = 0;

        // Index of the first character of the current line, so a column is i - lineStart + 1. On
        // the first line it is shifted back, so the piece's first character gets firstColumn.
        var lineStart = 1 - firstColumn;

        while (i < source.Length) {
            var c = source[i];

            // Line breaks: LF, CRLF and lone CR all advance the line counter exactly once.
            if (c == '\n') {
                line++;
                i++;
                lineStart = i;
                continue;
            }

            if (c == '\r') {
                i++;
                if (i < source.Length && source[i] == '\n') {
                    i++;
                }

                line++;
                lineStart = i;
                continue;
            }

            if (char.IsWhiteSpace(c)) {
                i++;
                continue;
            }

            if (c == ';') {
                while (i < source.Length && source[i] != '\n' && source[i] != '\r') {
                    i++;
                }

                continue;
            }

            if (c == '(') {
                open.Push(new SExpression(line, i - lineStart + 1));
                i++;
                continue;
            }

            if (c == ')') {
                var column = i - lineStart + 1;
                i++;
                if (open.Count == 0) {
                    problems.Add(new SExpressionProblem(line, column, "Unmatched ')' with no open list; ignored."));
                    continue;
                }

                var closed = open.Pop();
                if (open.Count == 0) {
                    top.Add(closed);
                } else {
                    open.Peek().AddChild(closed);
                }

                continue;
            }

            if (c == '"') {
                var startLine = line;
                var startColumn = i - lineStart + 1;
                i++;
                var value = new StringBuilder();
                var terminated = false;

                while (i < source.Length) {
                    var q = source[i];
                    if (IsEscape(source, i, source.Length)) {
                        value.Append(source[i + 1]);
                        i += 2;
                        continue;
                    }

                    if (q == '"') {
                        i++;
                        terminated = true;
                        break;
                    }

                    if (q == '\n') {
                        line++;
                        value.Append('\n');
                        i++;
                        lineStart = i;
                        continue;
                    }

                    if (q == '\r') {
                        i++;
                        if (i < source.Length && source[i] == '\n') {
                            i++;
                        }

                        line++;
                        lineStart = i;
                        value.Append('\n');
                        continue;
                    }

                    value.Append(q);
                    i++;
                }

                if (!terminated) {
                    problems.Add(new SExpressionProblem(startLine, startColumn, "Unterminated quoted string; read to end of file."));
                }

                Emit(open, top, value.ToString(), startLine, startColumn);
                continue;
            }

            // Bare atom.
            var start = i;
            while (i < source.Length && !IsDelimiter(source[i])) {
                i++;
            }

            Emit(open, top, source[start..i], line, start - lineStart + 1);
        }

        // Premature end of file: close every list that is still open, keeping its content.
        while (open.Count > 0) {
            var unclosed = open.Pop();
            problems.Add(new SExpressionProblem(
                unclosed.Line,
                unclosed.Column,
                $"List '({unclosed.Head ?? ""}' opened here was never closed; closed at end of file."));

            if (open.Count == 0) {
                top.Add(unclosed);
            } else {
                open.Peek().AddChild(unclosed);
            }
        }

        return new SExpressionDocument(top, problems);
    }

    /// <summary>Adds a completed token to the innermost open list, or as a bare atom at top level.</summary>
    private static void Emit(Stack<SExpression> open, List<SExpression> top, string token, int line, int column) {
        if (open.Count > 0) {
            open.Peek().AddToken(token);
            return;
        }

        var atom = new SExpression(line, column);
        atom.MarkAsAtom(token);
        top.Add(atom);
    }

    /// <summary>
    /// True when <c>text[index]</c> starts one of the two escapes a quoted string understands,
    /// <c>\"</c> or <c>\\</c>, whose second character lies before <paramref name="limit"/>.
    /// A <c>\"</c> counts only when another quote follows later on the same line; otherwise the
    /// backslash is an ordinary character and the quote closes the string. Any other backslash is
    /// an ordinary character.
    /// </summary>
    internal static bool IsEscape(string text, int index, int limit) {
        if (text[index] != '\\' || index + 1 >= limit) {
            return false;
        }

        return text[index + 1] switch {
            '\\' => true,
            '"' => QuoteFollowsOnSameLine(text, index + 2, limit),
            _ => false,
        };
    }

    /// <summary>True when a <c>"</c> occurs at or after <paramref name="from"/> before the next line break.</summary>
    private static bool QuoteFollowsOnSameLine(string text, int from, int limit) {
        for (var i = from; i < limit; i++) {
            switch (text[i]) {
                case '"':
                    return true;
                case '\r':
                case '\n':
                    return false;
            }
        }

        return false;
    }

    /// <summary>Characters that end a bare atom.</summary>
    private static bool IsDelimiter(char c) =>
        c is '(' or ')' or ';' or '"' || char.IsWhiteSpace(c);
}
