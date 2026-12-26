using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// How to read an XML file a second time when the XML reader refuses its bytes as declared, and the
/// note that says so. Only built for files without a byte-order mark, whose encoding the XML reader
/// takes from the declaration alone.
/// </summary>
/// <remarks>
/// Three cases are retried, each once, ignoring the declaration:
/// <list type="bullet">
/// <item>the declaration names an encoding this runtime cannot read (FOM1012, Warning);</item>
/// <item>the declaration names UTF-16 or UTF-32 and the bytes are not (FOM1011, Info);</item>
/// <item>the bytes are not valid UTF-8 and the declaration names no encoding (FOM1010, Info) or names one the
/// bytes are not in (FOM1011, Info); the file is then read as ISO-8859-1 (Latin-1), which maps every byte to a
/// character.</item>
/// </list>
/// Anything else is a genuine XML error and is not retried.
/// </remarks>
internal sealed class XmlDecodingFallback {
    private readonly Func<(Encoding Encoding, bool IsLatin1)> _wholeFileEncoding;
    private readonly string? _declaredEncoding;
    private readonly bool _declaresUnicodeTheBytesLack;

    /// <param name="wholeFileEncoding">
    /// The encoding the whole file's bytes are in: UTF-8 when they are valid UTF-8, else Latin-1. Only called
    /// when a retry is needed, because checking the whole file costs a pass over it.
    /// </param>
    /// <param name="declaredEncoding">The encoding named by the XML declaration, or null when there is none.</param>
    /// <param name="declaresUnicodeTheBytesLack">True when the declaration names UTF-16 or UTF-32 over bytes that are not.</param>
    public XmlDecodingFallback(
        Func<(Encoding Encoding, bool IsLatin1)> wholeFileEncoding, string? declaredEncoding, bool declaresUnicodeTheBytesLack) {
        Guard.NotNull(wholeFileEncoding);
        _wholeFileEncoding = wholeFileEncoding;
        _declaredEncoding = declaredEncoding;
        _declaresUnicodeTheBytesLack = declaresUnicodeTheBytesLack;
    }

    /// <summary>
    /// Decides whether the XML reader's refusal is one to retry, and if so with which encoding and note.
    /// </summary>
    /// <param name="declaredEncodingUnsupported">True when the XML reader refused the declared encoding itself.</param>
    /// <param name="encoding">The encoding to read the file with, ignoring its declaration.</param>
    /// <param name="note">The diagnostic that says the declaration was ignored and how the file was read.</param>
    /// <returns>False when the refusal is a genuine XML error.</returns>
    public bool TryChooseRetry(
        bool declaredEncodingUnsupported, [NotNullWhen(true)] out Encoding? encoding, [NotNullWhen(true)] out FomDiagnostic? note) {
        if (declaredEncodingUnsupported) {
            encoding = _wholeFileEncoding().Encoding;
            note = FomDiagnostic.Create(FomDiagnosticCodes.EncodingNotSupported, DiagnosticSeverity.Warning,
                $"The XML declaration names an encoding this system cannot read ('{_declaredEncoding}'); " +
                $"the declaration was ignored and the file read as {encoding.WebName}.");
            return true;
        }

        if (_declaresUnicodeTheBytesLack) {
            encoding = _wholeFileEncoding().Encoding;
            note = DeclarationIgnored(encoding);
            return true;
        }

        var wholeFile = _wholeFileEncoding();
        if (wholeFile.IsLatin1) {
            encoding = wholeFile.Encoding;
            note = _declaredEncoding is null
                ? FomDiagnostic.Create(FomDiagnosticCodes.EncodingFallback, DiagnosticSeverity.Info,
                    "The file is not valid UTF-8, has no byte-order mark and declares no encoding; " +
                    "it was read as ISO-8859-1 (Latin-1).")
                : DeclarationIgnored(encoding);
            return true;
        }

        encoding = null;
        note = null;
        return false;
    }

    private static FomDiagnostic DeclarationIgnored(Encoding encoding) =>
        FomDiagnostic.Create(FomDiagnosticCodes.EncodingDeclarationIgnored, DiagnosticSeverity.Info,
            "The encoding named in the XML declaration does not match the file's bytes; " +
            $"the declaration was ignored and the file read as {encoding.WebName}.");
}
