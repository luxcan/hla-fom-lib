using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// Reads one FOM/FED file: sniffs the head of a file to work out which HLA standard it follows,
/// then hands it to the matching <see cref="IFomParser"/>. Nothing here throws for bad content — a
/// file that cannot be opened or understood comes back as a <see cref="FomDocument"/> carrying
/// <see cref="FomDiagnostic"/>s. Only invalid arguments, and a failing <see cref="TextReader"/>
/// handed to <see cref="Parse"/>, throw.
/// </summary>
internal static class FomFileParser {
    /// <summary>How much of a file is inspected when detecting the standard.</summary>
    private const int MaxHeadBytes = 8 * 1024;

    /// <summary>UTF-8 without a preamble that substitutes U+FFFD instead of throwing on bad bytes.</summary>
    private static readonly UTF8Encoding PermissiveUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    /// <summary>UTF-8 that throws on bad bytes; used only to test whether a file is valid UTF-8.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>ISO-8859-1, built into every .NET runtime: each byte becomes the character with the same code.</summary>
    private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

    // Not RegexOptions.Compiled: these patterns only probe a file's head once, and compiling them
    // costs more at first use (notably on .NET Framework) than it ever saves.
    private static readonly RegexOptions SniffOptions =
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Settings for reading the root start tag from a file's head; the DTD itself is not needed.</summary>
    private static readonly XmlReaderSettings RootScanSettings = new() { DtdProcessing = DtdProcessing.Ignore };

    /// <summary>Matches an XML comment, or one that the end of the head cuts off.</summary>
    private static readonly Regex XmlCommentRegex = new("<!--.*?(?:-->|$)", SniffOptions | RegexOptions.Singleline);

    /// <summary>Matches an <c>&lt;objectModel&gt;</c> start tag carrying any namespace prefix.</summary>
    private static readonly Regex ObjectModelTagRegex =
        new(@"<\s*(?:[A-Za-z_][\w.\-]*\s*:\s*)?objectModel\b", SniffOptions);

    /// <summary>Matches the opening <c>(FED</c> token of an HLA 1.3 FED file.</summary>
    private static readonly Regex FedOpeningRegex = new(@"^\s*\(\s*FED\b", SniffOptions);

    /// <summary>Matches the <c>(FEDversion ...)</c> clause, which only ever appears in FED files.</summary>
    private static readonly Regex FedVersionRegex = new(@"\(\s*FEDversion\b", SniffOptions);

    /// <summary>Matches the OMT DIF header, e.g. <c>(DIF HLA-OMT v1.3 (TYPE Single))</c>.</summary>
    private static readonly Regex OmtDifHeaderRegex = new(@"^\s*\(\s*DIF\s+HLA-OMT\b", SniffOptions);

    /// <summary>Matches the OMDT native header of a <c>.omd</c> file, e.g. <c>(OMDT v1.3)</c>.</summary>
    private static readonly Regex OmdtHeaderRegex = new(@"^\s*\(\s*OMDT\b", SniffOptions);

    /// <summary>Captures the <c>encoding</c> named by an XML declaration at the start of a document.</summary>
    private static readonly Regex XmlDeclaredEncodingRegex =
        new(@"^\s*<\?xml\b[^>]*?\bencoding\s*=\s*[""']([^""']*)[""']", SniffOptions);

    /// <summary>Matches the <c>(ObjectModel ...)</c> body element shared by both OMT headers.</summary>
    private static readonly Regex ObjectModelClauseRegex = new(@"\(\s*ObjectModel\b", SniffOptions);

    /// <summary>Matches clauses that only ever appear in an OMT object model, never in a FED.</summary>
    private static readonly Regex OmtBodyRegex = new(@"\(\s*(?:PSCapabilities|ComplexDataType)\b", SniffOptions);

    /// <summary>
    /// Namespace / schema-location fragments that identify a 1516 revision, most specific first.
    /// The first fragment found in the head of the document, comments left out, wins.
    /// </summary>
    private static readonly (string Token, FomStandard Standard)[] NamespaceTokens = {
        ("IEEE1516-DIF-2010", FomStandard.Ieee1516_2010),
        ("IEEE1516-2010", FomStandard.Ieee1516_2010),
        ("IEEE1516-DIF-2025", FomStandard.Ieee1516_2025),
        ("IEEE1516-2025", FomStandard.Ieee1516_2025),
        ("IEEE1516-DIF-2000", FomStandard.Ieee1516_2000),
        ("IEEE1516-2000", FomStandard.Ieee1516_2000),
    };

    /// <summary>
    /// Works out which standard <paramref name="filePath"/> follows by reading at most the first
    /// 8 KB of it. A missing, locked or unreadable file yields <see cref="FomStandard.Unknown"/>
    /// rather than an exception.
    /// </summary>
    internal static FomStandard DetectStandard(string filePath) {
        if (StringChecks.IsNullOrWhiteSpace(filePath)) {
            return FomStandard.Unknown;
        }

        var extension = GetExtension(filePath);

        return TryReadHead(filePath, out var head)
            ? DetectStandardFromContent(head, extension)
            : FomStandard.Unknown;
    }

    /// <summary>
    /// Works out which standard a document follows from the first few kilobytes of its text.
    /// XML evidence (namespace URI, schema location or DTD version) always beats the file extension;
    /// <paramref name="fileExtension"/> is only consulted when the content is ambiguous.
    /// </summary>
    /// <param name="headText">Head of the document; may be truncated mid-element.</param>
    /// <param name="fileExtension">Extension with or without the leading dot, if known.</param>
    internal static FomStandard DetectStandardFromContent(string headText, string? fileExtension = null) {
        var head = headText ?? "";
        var extension = NormalizeExtension(fileExtension);

        if (LooksLikeXml(head)) {
            // Before the tokens, which match anywhere in the head, such as in the purpose.
            var rootStandard = StandardOfRoot(head);
            if (rootStandard != FomStandard.Unknown) {
                return rootStandard;
            }

            var markup = XmlCommentRegex.Replace(head, "");
            foreach (var (token, standard) in NamespaceTokens) {
                if (markup.Contains(token, StringComparison.OrdinalIgnoreCase)) {
                    return standard;
                }
            }

            // An OMT DIF document with no usable namespace: 1516-2010 is by far the most
            // common flavour behind a bare .xml/.fdd file, so assume that and let the parser
            // report anything that does not fit.
            return extension is ".xml" or ".fdd" ? FomStandard.Ieee1516_2010 : FomStandard.Unknown;
        }

        // Both HLA 1.3 dialects report the same standard; DetectHla13Dialect tells them apart.
        if (LooksLikeOmt(head) || LooksLikeFed(head) || extension is ".fed" or ".omt" or ".omd") {
            return FomStandard.Hla13;
        }

        return FomStandard.Unknown;
    }

    /// <summary>
    /// Detects the standard of <paramref name="filePath"/> and parses it with the matching parser.
    /// IO failures and undetectable formats are reported through
    /// <see cref="FomDocument.Diagnostics"/>; this method does not throw.
    /// </summary>
    /// <remarks>
    /// The file is read once. XML is decoded by the XML reader, so a byte-order mark or the XML
    /// declaration's <c>encoding</c> decides the text encoding. When the XML reader refuses a file
    /// without a byte-order mark because of its encoding, the file is read once more ignoring the
    /// declaration, as UTF-8 when the bytes are valid UTF-8 and as ISO-8859-1 (Latin-1) otherwise,
    /// with a diagnostic (see <see cref="XmlDecodingFallback"/>). HLA 1.3
    /// files are decoded from a byte-order mark when there is one, else as UTF-8 when the bytes are
    /// valid UTF-8, else as ISO-8859-1 (Latin-1), which is reported with an
    /// <see cref="DiagnosticSeverity.Info"/> diagnostic.
    /// </remarks>
    internal static FomDocument ParseFile(string filePath) => ParseFile(filePath, out _);

    /// <summary>
    /// <see cref="ParseFile(string)"/>, also saying whether the file was read as an HLA 1.3 OMT
    /// object model (<c>.omt</c>/<c>.omd</c>) rather than a FED.
    /// </summary>
    internal static FomDocument ParseFile(string filePath, out bool isHla13ObjectModel) {
        isHla13ObjectModel = false;
        if (StringChecks.IsNullOrWhiteSpace(filePath)) {
            return CreateFailureDocument(FomStandard.Unknown, null, FileReadFailure.NoPath());
        }

        var fullPath = ToAbsolutePath(filePath);

        if (!TryReadAllBytes(fullPath, out var bytes, out var readFailure)) {
            return CreateFailureDocument(FomStandard.Unknown, fullPath, readFailure);
        }

        return ParseBytes(bytes, fullPath, out isHla13ObjectModel);
    }

    /// <summary>
    /// <see cref="ParseFile(string, out bool)"/> for a document read from a stream instead of a file.
    /// <paramref name="sourceName"/> stands in for the file path: it is the document's
    /// <see cref="FomDocument.SourcePath"/>, and its extension is consulted when the content is ambiguous.
    /// A stream that fails while being read gives an error diagnostic; this method does not throw on it.
    /// </summary>
    internal static FomDocument ParseStream(Stream stream, string sourceName, out bool isHla13ObjectModel) {
        isHla13ObjectModel = false;
        byte[] bytes;
        try {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            bytes = copy.ToArray();
        } catch (Exception ex) {
            // Any stream can be handed in, so any exception can come out of reading it, such as
            // InvalidDataException from a corrupt compressed one.
            return CreateFailureDocument(FomStandard.Unknown, sourceName, FileReadFailure.From(ex, sourceName));
        }

        return ParseBytes(bytes, sourceName, out isHla13ObjectModel);
    }

    /// <summary>Detects the standard of a document's bytes and parses them; <paramref name="sourcePath"/> names where they came from.</summary>
    private static FomDocument ParseBytes(byte[] bytes, string sourcePath, out bool isHla13ObjectModel) {
        var headLength = Math.Min(bytes.Length, MaxHeadBytes);
        var headEncoding = ChooseTextEncoding(bytes, headLength, isTruncated: headLength < bytes.Length);
        var head = headEncoding.Decode(bytes, headLength);
        var extension = GetExtension(sourcePath);
        var standard = DetectStandardFromContent(head, extension);

        // FED and OMT are both HLA 1.3, so the standard alone can no longer pick the parser.
        var dialect = DetectHla13Dialect(head, extension);

        // XML is decoded by the XML reader, so only other content needs the whole file checked for UTF-8.
        var encoding = IsXmlStandard(standard) || headLength == bytes.Length
            ? headEncoding
            : ChooseTextEncoding(bytes, bytes.Length, isTruncated: false);

        string? text = null;
        string DecodedText() => text ??= encoding.Decode(bytes, bytes.Length);
        FomDocument ParseContent(IFomParser parser) => parser is Ieee1516XmlParser xmlParser
            ? xmlParser.Parse(new MemoryStream(bytes, writable: false), sourcePath, XmlFallback(bytes, headLength, head, encoding))
            : parser.Parse(new StringReader(DecodedText()), sourcePath);

        var document = ParseDetected(standard, dialect, sourcePath, ParseContent);
        document.SourcePath = sourcePath;

        if (document.Standard == FomStandard.Hla13 && encoding.IsLatin1Fallback) {
            // After the fallback warning, which ParseDetected puts first when detection failed.
            document.Diagnostics.Insert(standard == FomStandard.Unknown ? 1 : 0, FomDiagnostic.Create(
                FomDiagnosticCodes.EncodingFallback,
                DiagnosticSeverity.Info,
                "The file is not valid UTF-8 and has no byte-order mark; it was read as ISO-8859-1 (Latin-1)."));
        }

        SourceSnippets.Attach(document, DecodedText);

        isHla13ObjectModel = document.Standard == FomStandard.Hla13 && dialect == Hla13Dialect.Omt;
        return document;
    }

    /// <summary>
    /// Parses an already-opened document as <paramref name="standard"/>. Passing
    /// <see cref="FomStandard.Unknown"/> runs the same content detection as
    /// <see cref="ParseFile(string)"/>, using the extension of <paramref name="sourcePath"/> when
    /// the content is ambiguous, and only when nothing is detected falls back on trying XML and
    /// HLA 1.3 in turn. Content detected as a standard goes to that standard's parser alone, so
    /// a broken file comes back with that parser's diagnostics (for example broken FED text gives
    /// an <see cref="FomStandard.Hla13"/> document with FED errors) rather than trying the others.
    /// Passing <see cref="FomStandard.Hla13"/> picks the FED or OMT parser from the content.
    /// </summary>
    /// <remarks>
    /// The whole of <paramref name="reader"/> is read before any parser runs. Content problems,
    /// any other exception <paramref name="reader"/> raises, and an exception thrown by a parser
    /// are reported through <see cref="FomDocument.Diagnostics"/>. Only the input failures listed
    /// below propagate, whatever <paramref name="standard"/> is.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined <see cref="FomStandard"/> value.</exception>
    /// <exception cref="IOException">Reading <paramref name="reader"/> failed.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="reader"/> was disposed.</exception>
    /// <exception cref="DecoderFallbackException"><paramref name="reader"/> could not decode its input.</exception>
    internal static FomDocument Parse(TextReader reader, FomStandard standard, string? sourcePath = null) {
        Guard.NotNull(reader);
        Guard.Defined(standard);

        var path = sourcePath is null ? null : ToAbsolutePath(sourcePath);

        if (!TryReadToEnd(reader, out var text, out var readError)) {
            return CreateFailureDocument(standard, path, FomDiagnosticCodes.FileUnreadable, readError);
        }

        var head = Head(text);
        var extension = path is null ? "" : GetExtension(path);
        var detected = standard == FomStandard.Unknown ? DetectStandardFromContent(head, extension) : standard;
        var dialect = DetectHla13Dialect(head, extension);

        var document = ParseDetected(detected, dialect, path, parser => parser.Parse(new StringReader(text), path));
        SourceSnippets.Attach(document, () => text);
        return document;
    }

    /// <summary>Lower-cases an extension and gives it a leading dot; returns "" when there is none.</summary>
    internal static string NormalizeExtension(string? extension) {
        if (StringChecks.IsNullOrWhiteSpace(extension)) {
            return "";
        }

        var trimmed = extension.Trim();
        if (trimmed.StartsWith("*", StringComparison.Ordinal)) {
            trimmed = trimmed[1..];
        }

        if (trimmed.Length == 0) {
            return "";
        }

        if (!trimmed.StartsWith(".", StringComparison.Ordinal)) {
            trimmed = "." + trimmed;
        }

        return trimmed.ToLowerInvariant();
    }

    // ---------------------------------------------------------------- dispatch

    /// <summary>Which of the two parenthesised HLA 1.3 grammars a document is written in.</summary>
    /// <remarks>
    /// Both report <see cref="FomStandard.Hla13"/>, so detection has to carry this alongside the
    /// standard to reach the right parser.
    /// </remarks>
    private enum Hla13Dialect {
        /// <summary>Federation Execution Data, <c>(FED …)</c> in a <c>.fed</c> file.</summary>
        Fed = 0,

        /// <summary>An OMT object model, <c>(ObjectModel …)</c> in a <c>.omt</c> or <c>.omd</c> file.</summary>
        Omt,
    }

    /// <summary>
    /// Parses content whose standard has already been detected, handling the Unknown fallback path.
    /// <paramref name="parseContent"/> runs a parser over a fresh view of the content.
    /// </summary>
    private static FomDocument ParseDetected(
        FomStandard standard, Hla13Dialect dialect, string? sourcePath, Func<IFomParser, FomDocument> parseContent) {
        if (standard != FomStandard.Unknown) {
            var known = RunParser(CreateParser(standard, dialect), parseContent, sourcePath);
            known.SourcePath ??= sourcePath;
            return known;
        }

        // Best effort: XML is the stricter grammar of the two, so a FED file reliably fails it.
        var attempted = FomStandard.Ieee1516_2010;
        var document = RunParser(CreateParser(attempted, dialect), parseContent, sourcePath);

        if (!HasContent(document)) {
            var hla13 = RunParser(CreateParser(FomStandard.Hla13, dialect), parseContent, sourcePath);
            if (HasContent(hla13)) {
                attempted = FomStandard.Hla13;
                document = hla13;
            }
        }

        document.SourcePath ??= sourcePath;

        var label = document.Standard == FomStandard.Unknown
            ? DescribeStandard(attempted)
            : DescribeStandard(document.Standard);
        document.Diagnostics.Insert(0, FomDiagnostic.Create(
            FomDiagnosticCodes.StandardAssumed,
            DiagnosticSeverity.Warning,
            $"Could not determine the HLA standard from the file; parsed as {label}."));

        return document;
    }

    private static IFomParser CreateParser(FomStandard standard, Hla13Dialect dialect) => standard switch {
        FomStandard.Hla13 when dialect == Hla13Dialect.Omt => new OmtDifParser(),
        FomStandard.Hla13 => new FedParser(),
        FomStandard.Ieee1516_2000 => new Ieee1516XmlParser(FomStandard.Ieee1516_2000),
        FomStandard.Ieee1516_2025 => new Ieee1516XmlParser(FomStandard.Ieee1516_2025),
        _ => new Ieee1516XmlParser(FomStandard.Ieee1516_2010),
    };

    /// <summary>
    /// Runs a parser, turning a parser that misbehaves badly enough to throw into an
    /// error document so one broken file can never take the application down. A failure of the
    /// input itself is not the parser's doing and propagates (see <see cref="IFomParser.Parse"/>).
    /// </summary>
    private static FomDocument RunParser(IFomParser parser, Func<IFomParser, FomDocument> parseContent, string? sourcePath) {
        try {
            return parseContent(parser)
                   ?? CreateFailureDocument(parser.Standard, sourcePath, FomDiagnosticCodes.ParserFailed, "The parser returned no document.");
        } catch (Exception ex) when (!IsInputFailure(ex)) {
            return CreateFailureDocument(parser.Standard, sourcePath, FomDiagnosticCodes.ParserFailed, $"Unhandled error while parsing: {ex.Message}");
        }
    }

    /// <summary>
    /// Reads the whole of <paramref name="reader"/>. An input failure (see <see cref="IsInputFailure"/>)
    /// propagates; any other exception the reader raises is returned as <paramref name="error"/>.
    /// </summary>
    private static bool TryReadToEnd(TextReader reader, out string text, out string error) {
        try {
            text = reader.ReadToEnd();
            error = "";
            return true;
        } catch (Exception ex) when (!IsInputFailure(ex)) {
            text = "";
            error = $"Could not read the document: {ex.Message}";
            return false;
        }
    }

    /// <summary>The exceptions a <see cref="TextReader"/> raises when its input, not the content, fails.</summary>
    private static bool IsInputFailure(Exception ex) =>
        ex is IOException or ObjectDisposedException or DecoderFallbackException;

    /// <summary>True when a parse produced something worth keeping, as opposed to an empty shell.</summary>
    private static bool HasContent(FomDocument document) =>
        document.ObjectClasses.Count > 0
        || document.InteractionClasses.Count > 0
        || !document.DataTypes.IsEmpty
        || document.Dimensions.Count > 0
        || document.RoutingSpaces.Count > 0
        || document.Transportations.Count > 0
        || document.Synchronizations.Count > 0
        || document.UpdateRates.Count > 0
        || document.Switches.Count > 0
        || document.Tags.Count > 0
        || document.Notes.Count > 0
        || !StringChecks.IsNullOrWhiteSpace(document.Identification.Name);

    private static bool IsXmlStandard(FomStandard standard) =>
        standard is FomStandard.Ieee1516_2000 or FomStandard.Ieee1516_2010 or FomStandard.Ieee1516_2025;

    private static FomDocument CreateFailureDocument(FomStandard standard, string? sourcePath, string code, string message) =>
        CreateFailureDocument(standard, sourcePath, FomDiagnostic.Create(code, DiagnosticSeverity.Error, message));

    private static FomDocument CreateFailureDocument(FomStandard standard, string? sourcePath, FomDiagnostic error) {
        var document = new FomDocument { Standard = standard, SourcePath = sourcePath };
        document.Diagnostics.Add(error);
        return document;
    }

    /// <summary>Human label for a standard, for diagnostic messages.</summary>
    private static string DescribeStandard(FomStandard standard) => standard switch {
        FomStandard.Hla13 => "HLA 1.3",
        FomStandard.Ieee1516_2000 => "IEEE 1516-2000",
        FomStandard.Ieee1516_2010 => "IEEE 1516-2010 (Evolved)",
        FomStandard.Ieee1516_2025 => "IEEE 1516-2025",
        _ => "Unknown",
    };

    // ---------------------------------------------------------------- sniffing

    /// <summary>
    /// The standard the root element of the XML in <paramref name="head"/> names, by its namespace or
    /// its <c>DTDversion</c> (see <see cref="Ieee1516XmlParser.IsDtd1516_2000"/>), as the parser decides
    /// it. Unknown when it names none, or when the head ends inside the root's start tag or is malformed
    /// before the end of it.
    /// </summary>
    private static FomStandard StandardOfRoot(string head) {
        // A BOM survives decoding when the text was handed to us without BOM stripping.
        using var reader = XmlReader.Create(new StringReader(head.TrimStart('\uFEFF')), RootScanSettings);
        try {
            if (reader.MoveToContent() != XmlNodeType.Element) {
                return FomStandard.Unknown;
            }

            var namespaceUri = reader.NamespaceURI;
            var standard = Ieee1516XmlParser.StandardOfNamespace(namespaceUri);
            while (standard == FomStandard.Unknown && reader.MoveToNextAttribute()) {
                if (reader.LocalName.Equals(Ieee1516XmlParser.DtdVersionAttribute, StringComparison.OrdinalIgnoreCase)
                    && Ieee1516XmlParser.IsDtd1516_2000(namespaceUri, reader.Value)) {
                    standard = FomStandard.Ieee1516_2000;
                }
            }

            return standard;
        } catch (XmlException) {
            // The parser reports malformed XML; here it only means there is no evidence.
            return FomStandard.Unknown;
        }
    }

    /// <summary>
    /// True when the head opens as XML: an XML declaration, or an <c>&lt;objectModel&gt;</c>
    /// root reached past any leading whitespace, comments, processing instructions or DOCTYPE.
    /// </summary>
    private static bool LooksLikeXml(string head) {
        if (head.Length == 0) {
            return false;
        }

        var i = 0;
        // A BOM survives decoding when the text was handed to us without BOM stripping.
        if (head[0] == '\uFEFF') {
            i = 1;
        }

        while (i < head.Length) {
            while (i < head.Length && char.IsWhiteSpace(head[i])) {
                i++;
            }

            if (i >= head.Length || head[i] != '<') {
                break;
            }

            if (Matches(head, i, "<?xml") && (i + 5 >= head.Length || !char.IsLetterOrDigit(head[i + 5]))) {
                return true;
            }

            if (Matches(head, i, "<?")) {
                i = SkipTo(head, i + 2, "?>");
                continue;
            }

            if (Matches(head, i, "<!--")) {
                i = SkipTo(head, i + 4, "-->");
                continue;
            }

            if (Matches(head, i, "<![CDATA[")) {
                i = SkipTo(head, i + 9, "]]>");
                continue;
            }

            if (Matches(head, i, "<!")) {
                i = SkipDeclaration(head, i + 2);
                continue;
            }

            // First real element: accept it only when its local name is objectModel.
            return string.Equals(ReadLocalName(head, i + 1), "objectModel", StringComparison.OrdinalIgnoreCase);
        }

        // Truncated or oddly framed head: fall back on a plain search for the root tag.
        return ObjectModelTagRegex.IsMatch(head);
    }

    /// <summary>True when the head, with FED <c>;</c> comments removed, opens as an HLA 1.3 FED file.</summary>
    private static bool LooksLikeFed(string head) {
        var stripped = StripFedComments(head);
        return FedOpeningRegex.IsMatch(stripped) || FedVersionRegex.IsMatch(stripped);
    }

    /// <summary>
    /// True when the head is an HLA 1.3 OMT object model: either of the two header lines, or an
    /// <c>(ObjectModel …)</c> body carrying a clause no FED can express.
    /// </summary>
    private static bool LooksLikeOmt(string head) {
        // A byte-order mark is not whitespace to the regex engine, so it would defeat the anchors.
        var stripped = StripFedComments(head).TrimStart('\uFEFF');

        if (OmtDifHeaderRegex.IsMatch(stripped) || OmdtHeaderRegex.IsMatch(stripped)) {
            return true;
        }

        return ObjectModelClauseRegex.IsMatch(stripped) && OmtBodyRegex.IsMatch(stripped);
    }

    /// <summary>
    /// Decides which parenthesised HLA 1.3 grammar a document uses. OMT is tested first because
    /// both grammars are parenthesised and only the FED markers are unambiguous the other way;
    /// a file that shows neither falls back on its extension, and then on FED.
    /// </summary>
    private static Hla13Dialect DetectHla13Dialect(string head, string? fileExtension) {
        if (LooksLikeOmt(head)) {
            return Hla13Dialect.Omt;
        }

        if (LooksLikeFed(head)) {
            return Hla13Dialect.Fed;
        }

        return NormalizeExtension(fileExtension) is ".omt" or ".omd" ? Hla13Dialect.Omt : Hla13Dialect.Fed;
    }

    /// <summary>The leading portion of a document that detection inspects.</summary>
    private static string Head(string text) =>
        text.Length <= MaxHeadBytes ? text : text[..MaxHeadBytes];

    /// <summary>The extension of a path, or "" when the path has none or cannot be parsed.</summary>
    private static string GetExtension(string path) {
        try {
            return Path.GetExtension(path);
        } catch (ArgumentException) {
            return "";
        }
    }

    /// <summary>Removes <c>;</c>-to-end-of-line comments, leaving quoted strings intact.</summary>
    private static string StripFedComments(string text) {
        if (text.IndexOf(';') < 0) {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++) {
            var c = text[i];

            if (inQuotes && SExpressionReader.IsEscape(text, i, text.Length)) {
                // An escaped quote or backslash, as the parser reads it: it does not end the string.
                builder.Append(c).Append(text[++i]);
                continue;
            }

            if (c == '"') {
                inQuotes = !inQuotes;
                builder.Append(c);
                continue;
            }

            if (c == ';' && !inQuotes) {
                while (i < text.Length && text[i] != '\n' && text[i] != '\r') {
                    i++;
                }

                if (i < text.Length) {
                    builder.Append(text[i]);   // keep the line break so line structure survives
                }

                continue;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>Reads the element name at <paramref name="start"/>, dropping any namespace prefix.</summary>
    private static string ReadLocalName(string text, int start) {
        var i = start;
        while (i < text.Length && char.IsWhiteSpace(text[i])) {
            i++;
        }

        var begin = i;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '-' or '.' or ':')) {
            i++;
        }

        var name = text[begin..i];
        var colon = name.LastIndexOf(':');
        return colon >= 0 ? name[(colon + 1)..] : name;
    }

    /// <summary>Skips a <c>&lt;!...&gt;</c> declaration, including a DOCTYPE internal subset.</summary>
    private static int SkipDeclaration(string text, int start) {
        for (var i = start; i < text.Length; i++) {
            if (text[i] == '[') {
                var close = text.IndexOf(']', i + 1);
                if (close < 0) {
                    return text.Length;
                }

                i = close;
                continue;
            }

            if (text[i] == '>') {
                return i + 1;
            }
        }

        return text.Length;
    }

    /// <summary>Returns the index just past <paramref name="terminator"/>, or the end of the text.</summary>
    private static int SkipTo(string text, int start, string terminator) {
        var index = text.IndexOf(terminator, Math.Min(start, text.Length), StringComparison.Ordinal);
        return index < 0 ? text.Length : index + terminator.Length;
    }

    /// <summary>True when <paramref name="token"/> appears in full at <paramref name="index"/>.</summary>
    private static bool Matches(string text, int index, string token) =>
        index >= 0
        && index + token.Length <= text.Length
        && string.Compare(text, index, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) == 0;

    // ---------------------------------------------------------------- file access

    /// <summary>Reads up to <see cref="MaxHeadBytes"/> bytes and decodes them for detection.</summary>
    private static bool TryReadHead(string path, out string headText) {
        headText = "";

        try {
            using var stream = OpenRead(path, 4096);

            var buffer = new byte[MaxHeadBytes];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) {
                total += read;
            }

            var isTruncated = total == buffer.Length && stream.Length > total;
            headText = ChooseTextEncoding(buffer, total, isTruncated).Decode(buffer, total);
            return true;
        } catch (Exception ex) when (FileReadFailure.IsFileFailure(ex)) {
            return false;
        }
    }

    /// <summary>Reads a whole file into memory, so it is opened once and decoded once.</summary>
    private static bool TryReadAllBytes(string path, out byte[] bytes, [NotNullWhen(false)] out FomDiagnostic? failure) {
        bytes = Array.Empty<byte>();
        failure = null;

        try {
            using var stream = OpenRead(path, 8192);
            if (stream.Length > int.MaxValue) {
                failure = FileReadFailure.TooLarge(path);
                return false;
            }

            // Sized from the length so the bytes are copied once. A file that shrinks while being read is
            // trimmed; bytes appended after it was opened are deliberately not read (it is taken as opened).
            var buffer = new byte[stream.Length];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) {
                total += read;
            }

            if (total < buffer.Length) {
                Array.Resize(ref buffer, total);
            }

            bytes = buffer;
            return true;
        } catch (Exception ex) when (FileReadFailure.IsFileFailure(ex)) {
            failure = FileReadFailure.From(ex, path);
            return false;
        }
    }

    private static FileStream OpenRead(string path, int bufferSize) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize, FileOptions.SequentialScan);

    /// <summary>The text encoding chosen for a file's bytes, and how many leading bytes are its byte-order mark.</summary>
    private readonly struct TextEncodingChoice {
        public TextEncodingChoice(Encoding encoding, int preambleLength, bool isLatin1Fallback = false) {
            Encoding = encoding;
            PreambleLength = preambleLength;
            IsLatin1Fallback = isLatin1Fallback;
        }

        public Encoding Encoding { get; }

        public int PreambleLength { get; }

        /// <summary>True when the bytes were neither marked nor valid UTF-8, so Latin-1 was assumed.</summary>
        public bool IsLatin1Fallback { get; }

        /// <summary>Decodes the first <paramref name="count"/> bytes, skipping the byte-order mark.</summary>
        public string Decode(byte[] bytes, int count) =>
            count <= PreambleLength ? "" : Encoding.GetString(bytes, PreambleLength, count - PreambleLength);
    }

    /// <summary>
    /// Chooses how to decode <paramref name="count"/> bytes: a UTF-8/UTF-16/UTF-32 BOM wins; ASCII
    /// saved as BOM-less UTF-16 is recognised from its interleaved NULs; otherwise valid UTF-8 is
    /// read as UTF-8 and anything else as ISO-8859-1, which maps every byte to a character.
    /// Unicode encodings substitute U+FFFD for bad sequences rather than throwing.
    /// </summary>
    /// <param name="buffer">The bytes, from the start of the file.</param>
    /// <param name="count">How many of <paramref name="buffer"/> to consider.</param>
    /// <param name="isTruncated">
    /// True when the bytes are only the head of a longer file, so a UTF-8 sequence cut off at the
    /// end is not evidence against UTF-8.
    /// </param>
    private static TextEncodingChoice ChooseTextEncoding(byte[] buffer, int count, bool isTruncated) {
        if (count >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF) {
            return new TextEncodingChoice(PermissiveUtf8, 3);
        }

        if (count >= 4 && buffer[0] == 0xFF && buffer[1] == 0xFE && buffer[2] == 0x00 && buffer[3] == 0x00) {
            return new TextEncodingChoice(new UTF32Encoding(bigEndian: false, byteOrderMark: false, throwOnInvalidCharacters: false), 4);
        }

        if (count >= 4 && buffer[0] == 0x00 && buffer[1] == 0x00 && buffer[2] == 0xFE && buffer[3] == 0xFF) {
            return new TextEncodingChoice(new UTF32Encoding(bigEndian: true, byteOrderMark: false, throwOnInvalidCharacters: false), 4);
        }

        if (count >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE) {
            return new TextEncodingChoice(new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false), 2);
        }

        if (count >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF) {
            return new TextEncodingChoice(new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false), 2);
        }

        // No BOM: ASCII text saved as UTF-16 leaves every second byte zero.
        if (count >= 4 && buffer[0] != 0x00 && buffer[1] == 0x00 && buffer[2] != 0x00 && buffer[3] == 0x00) {
            return new TextEncodingChoice(new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false), 0);
        }

        if (count >= 4 && buffer[0] == 0x00 && buffer[1] != 0x00 && buffer[2] == 0x00 && buffer[3] != 0x00) {
            return new TextEncodingChoice(new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false), 0);
        }

        return IsValidUtf8(buffer, isTruncated ? WithoutIncompleteUtf8Tail(buffer, count) : count)
            ? new TextEncodingChoice(PermissiveUtf8, 0)
            : new TextEncodingChoice(Latin1, 0, isLatin1Fallback: true);
    }

    /// <summary>
    /// The count with a UTF-8 sequence that the end of the bytes cuts short (at most 3 bytes) left
    /// off; anything else, valid or not, is left for <see cref="IsValidUtf8"/> to judge.
    /// </summary>
    private static int WithoutIncompleteUtf8Tail(byte[] buffer, int count) {
        for (var back = 1; back <= Math.Min(3, count); back++) {
            var b = buffer[count - back];
            if ((b & 0xC0) == 0x80) {
                continue;   // continuation byte: keep looking for the lead byte
            }

            var sequenceLength = b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : b >= 0xC0 ? 2 : 1;
            return sequenceLength > back ? count - back : count;
        }

        return count;
    }

    /// <summary>
    /// How to retry an XML file the XML reader refuses as declared, or null when the file starts with a
    /// byte-order mark or is UTF-16/UTF-32, whose encoding the XML reader does not take from the declaration.
    /// For XML the encoding was chosen from the head only, so the retry checks the whole file, only when it
    /// is needed, so that Latin-1 bytes past the head are not decoded as UTF-8.
    /// </summary>
    private static XmlDecodingFallback? XmlFallback(byte[] bytes, int headLength, string head, TextEncodingChoice headEncoding) {
        if (headEncoding.PreambleLength > 0 || headEncoding.Encoding is UnicodeEncoding or UTF32Encoding) {
            return null;
        }

        (Encoding, bool) WholeFileEncoding() {
            var wholeFile = headLength < bytes.Length ? ChooseTextEncoding(bytes, bytes.Length, isTruncated: false) : headEncoding;
            return (wholeFile.Encoding, wholeFile.IsLatin1Fallback);
        }

        var declared = DeclaredXmlEncoding(head);
        return new XmlDecodingFallback(WholeFileEncoding, declared, declared is not null && IsUnicodeEncodingName(declared));
    }

    /// <summary>The encoding named by the XML declaration at the start of <paramref name="head"/>, or null.</summary>
    private static string? DeclaredXmlEncoding(string head) {
        var match = XmlDeclaredEncodingRegex.Match(head);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    /// <summary>
    /// True when <paramref name="name"/> names a UTF-16 or UTF-32 encoding. Over bytes that are not, as in
    /// UTF-8 text written through a .NET string writer, the XML reader refuses the file although the text
    /// itself may be fine.
    /// </summary>
    private static bool IsUnicodeEncodingName(string name) =>
        name.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("utf-32", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("ucs-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("iso-10646-ucs", StringComparison.OrdinalIgnoreCase)
        || name.Equals("unicode", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the bytes decode as UTF-8 without a single invalid sequence.</summary>
    private static bool IsValidUtf8(byte[] buffer, int count) {
        try {
            StrictUtf8.GetCharCount(buffer, 0, count);
            return true;
        } catch (DecoderFallbackException) {
            return false;
        }
    }

    /// <summary>Best-effort absolute path; an unusable path is handed back unchanged.</summary>
    private static string ToAbsolutePath(string path) {
        try {
            return Path.GetFullPath(path);
        } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException) {
            return path;
        }
    }
}
