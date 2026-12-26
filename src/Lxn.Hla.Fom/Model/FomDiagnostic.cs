using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// One issue found by a load, whatever stage found it: a file problem, a merge conflict or
/// mismatch, a missing datatype or a class cycle. Immutable.
/// </summary>
/// <remarks>
/// Every issue one load finds is in the same list, <see cref="FomDocument.Diagnostics"/>;
/// <see cref="Category"/> says which stage found it and <see cref="Code"/> what it is.
/// A diagnostic describes a problem in a FOM. An application's own errors (its storage, its
/// policies, its UI) belong in the application's own types, not here.
/// </remarks>
public sealed class FomDiagnostic {
    private static readonly IReadOnlyList<string> NoElements = FomReadOnlyList<string>.Frozen(new List<string>());

    /// <summary>
    /// Creates a diagnostic, so an application can rebuild one the library produced, for example after
    /// storing it, and add it back with <see cref="FomDocumentBuilder.AddDiagnostic"/>.
    /// </summary>
    /// <param name="severity">How serious the issue is.</param>
    /// <param name="category">Which stage found the issue.</param>
    /// <param name="message">What the issue is.</param>
    /// <param name="code">The stable code, e.g. <c>FOM1013</c>; null when the stored diagnostic had none.</param>
    /// <param name="line">The 1-based line of the offending clause or element, if known.</param>
    /// <param name="column">The 1-based column where the problem starts on that line, if known.</param>
    /// <param name="path">The location inside the document, if known.</param>
    /// <param name="sourceFile">The file the issue is in; null when it has no single file.</param>
    /// <param name="snippet">The source lines around the problem, if any.</param>
    /// <param name="subject">The element or datatype name the issue is about, if one.</param>
    /// <param name="relatedElements">The other elements involved; copied. Null means none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="relatedElements"/> contains a null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="severity"/> or <paramref name="category"/> is not a defined value, or
    /// <paramref name="line"/> or <paramref name="column"/> is less than 1.
    /// </exception>
    public FomDiagnostic(
        DiagnosticSeverity severity,
        FomDiagnosticCategory category,
        string message,
        string? code = null,
        int? line = null,
        int? column = null,
        string? path = null,
        string? sourceFile = null,
        DiagnosticSnippet? snippet = null,
        string? subject = null,
        IReadOnlyList<string>? relatedElements = null) {
        Guard.Defined(severity);
        Guard.Defined(category);
        Guard.NotNull(message);
        RequirePositive(line, nameof(line));
        RequirePositive(column, nameof(column));

        Severity = severity;
        Category = category;
        Message = message;
        Code = code;
        Line = line;
        Column = column;
        Path = path;
        SourceFile = sourceFile;
        Snippet = snippet;
        Subject = subject;
        RelatedElements = CopyElements(relatedElements)
                          ?? throw new ArgumentException("Related elements cannot contain null.", nameof(relatedElements));
    }

    /// <summary>A copy of <paramref name="source"/>; the related elements are shared, being immutable.</summary>
    private FomDiagnostic(FomDiagnostic source, string? sourceFile, DiagnosticSnippet? snippet) {
        Severity = source.Severity;
        Category = source.Category;
        Message = source.Message;
        Code = source.Code;
        Line = source.Line;
        Column = source.Column;
        Path = source.Path;
        SourceFile = sourceFile;
        Snippet = snippet;
        Subject = source.Subject;
        RelatedElements = source.RelatedElements;
    }

    /// <summary>How serious the issue is.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Which stage of the load found the issue.</summary>
    public FomDiagnosticCategory Category { get; }

    /// <summary>What the issue is. It names no file; see <see cref="SourceFile"/>.</summary>
    public string Message { get; }

    /// <summary>
    /// The stable code, e.g. <c>FOM1013</c>. Set on every diagnostic the library raises; null only on
    /// diagnostics an application makes.
    /// </summary>
    public string? Code { get; }

    /// <summary>The 1-based line of the offending clause or element itself, if known.</summary>
    public int? Line { get; }

    /// <summary>The 1-based column where the problem starts on <see cref="Line"/>, if known.</summary>
    public int? Column { get; }

    /// <summary>The location inside the document, e.g. <c>objects/objectClass[Aircraft]</c>.</summary>
    public string? Path { get; }

    /// <summary>
    /// The file the issue is in; null when it has no single file, as for module conflicts, mixed
    /// revisions, missing datatypes and loader-wide issues.
    /// </summary>
    public string? SourceFile { get; }

    /// <summary>
    /// The source lines around the problem, with the offending span marked. The library fills it for
    /// warnings and errors that have a place in a file; it is null otherwise.
    /// </summary>
    public DiagnosticSnippet? Snippet { get; }

    /// <summary>
    /// The element or datatype name the issue is about: the datatype for a completeness issue, the
    /// element's qualified name for a merge conflict or mismatch. Null when it is about no one element.
    /// </summary>
    public string? Subject { get; }

    /// <summary>
    /// The other elements involved; empty when none, never null. For a completeness issue the
    /// qualified names of every element using the datatype, for a module merge issue the modules
    /// involved, for an HLA 1.3 pair mismatch the file the element is missing from.
    /// </summary>
    public IReadOnlyList<string> RelatedElements { get; }

    /// <summary>A one-line description such as <c>rpr.xml(12,5): Error FOM1013: …</c>, for debugging only.</summary>
    public override string ToString() {
        var text = new StringBuilder();
        var fileName = PathText.FileNameOf(SourceFile);
        if (!StringChecks.IsNullOrEmpty(fileName)) {
            text.Append(fileName);
        }

        if (Line.HasValue) {
            text.Append('(').Append(Line.Value.ToString(CultureInfo.InvariantCulture));
            if (Column.HasValue) {
                text.Append(',').Append(Column.Value.ToString(CultureInfo.InvariantCulture));
            }

            text.Append(')');
        }

        if (text.Length > 0) {
            text.Append(": ");
        }

        text.Append(Severity);
        if (Code is not null) {
            text.Append(' ').Append(Code);
        }

        return text.Append(": ").Append(Message).ToString();
    }

    /// <summary>A library diagnostic: its category is the one <paramref name="code"/>'s range implies.</summary>
    internal static FomDiagnostic Create(
        string code,
        DiagnosticSeverity severity,
        string message,
        int? line = null,
        int? column = null,
        string? path = null,
        string? sourceFile = null,
        string? subject = null,
        IReadOnlyList<string>? relatedElements = null) =>
        new(severity, FomDiagnosticCodes.CategoryOf(code), message, code, line, column, path, sourceFile,
            snippet: null, subject, relatedElements);

    /// <summary>This diagnostic placed in <paramref name="sourceFile"/>.</summary>
    internal FomDiagnostic WithSourceFile(string? sourceFile) => new(this, sourceFile, Snippet);

    /// <summary>This diagnostic with <paramref name="snippet"/> as its source excerpt.</summary>
    internal FomDiagnostic WithSnippet(DiagnosticSnippet snippet) => new(this, SourceFile, snippet);

    private static void RequirePositive(int? value, string parameterName) {
        if (value < 1) {
            throw new ArgumentOutOfRangeException(parameterName, value, "Lines and columns start at 1.");
        }
    }

    /// <summary>A frozen copy of <paramref name="elements"/>, or null when one of them is null.</summary>
    private static IReadOnlyList<string>? CopyElements(IReadOnlyList<string>? elements) {
        if (elements is null || elements.Count == 0) {
            return NoElements;
        }

        var copy = new List<string>(elements.Count);
        foreach (var element in elements) {
            if (element is null) {
                return null;
            }

            copy.Add(element);
        }

        return FomReadOnlyList<string>.Frozen(copy);
    }
}
