using System;
using System.IO;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// How files and readers are turned into documents: each file is read and decoded once, text
/// encodings are chosen per format, text parsing detects content like file parsing does, and
/// argument and I/O failures follow one rule across the parsers.
/// </summary>
/// <remarks>
/// The <c>locks-*</c> files under <c>TestData/FileReading</c> hold the same small harbour-lock
/// model saved in different encodings; its barge class is spelled with an accented letter so a
/// wrong decoder shows up in the class name.
/// </remarks>
public sealed class FileReadingTests {
    private const string Folder = "FileReading";
    private const string BargeClass = "P\u00e9niche";
    private const string LockAttribute = "\u00c9cluse";
    private const string Latin1Note = "ISO-8859-1";
    private const string UndeterminedWarning = "Could not determine the HLA standard";

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

    private const string HarbourFdd = """
        <?xml version="1.0" encoding="UTF-8"?>
        <objectModel xmlns="http://standards.ieee.org/IEEE1516-2010">
          <modelIdentification>
            <name>HarbourLocks</name>
            <type>FOM</type>
            <version>1.0</version>
          </modelIdentification>
          <objects>
            <objectClass>
              <name>HLAobjectRoot</name>
              <objectClass>
                <name>Barge</name>
                <sharing>PublishSubscribe</sharing>
              </objectClass>
            </objectClass>
          </objects>
        </objectModel>
        """;

    private const string HarbourFed = """
        (FED
          (Federation HarbourLocks)
          (FEDversion v1.3)
          (objects
            (class ObjectRoot
              (attribute privilegeToDelete reliable timestamp)
              (class Barge
                (attribute Draught reliable receive)))))
        """;

    private const string HarbourOmt = """
        (DIF HLA-OMT v1.3 (TYPE Single))
        (ObjectModel
          (Name "HarbourLocks")
          (Type FOM)
          (Class
            (ID 1)
            (Name "ObjectRoot")
            (PSCapabilities N))
          (Class
            (ID 2)
            (Name "Barge")
            (PSCapabilities PS)
            (SuperClass 1)))
        """;

    // ------------------------------------------------------------ read once, decode once

    /// <summary>Was detected as XML from the head, then decoded as UTF-8 and failed.</summary>
    [Fact]
    public void ParseFile_Utf16XmlWithoutBom_ReadsTheModel() {
        var document = Parse("locks-utf16-nobom.xml");

        Assert.Equal(FomStandard.Ieee1516_2010, document.Standard);
        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
    }

    [Fact]
    public void DetectStandard_Utf16XmlWithoutBom_IsIeee2010() {
        Assert.Equal(FomStandard.Ieee1516_2010, FomLoader.DetectStandard(TestFiles.Path(Folder, "locks-utf16-nobom.xml")));
    }

    [Fact]
    public void ParseFile_Utf16FedWithoutBom_ReadsTheModel() {
        var document = Parse("locks-utf16-nobom.fed");

        AssertLocksFed(document);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(Latin1Note));
    }

    [Fact]
    public void ParseFile_Utf16FedWithBom_ReadsTheModel() {
        AssertLocksFed(Parse("locks-utf16-bom.fed"));
    }

    [Fact]
    public void ParseFile_EmptyFedFile_ReportsWithoutThrowing() {
        var document = Parse("empty.fed");

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.Empty(document.ObjectClasses);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(Latin1Note));
    }

    [Fact]
    public void ParseFile_MissingFile_ReportsAnErrorWithoutAPath() {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", Folder, "missing-locks.fed");

        var document = FomFileParser.ParseFile(path);

        Assert.Equal(FomStandard.Unknown, document.Standard);
        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.FileNotFound, error.Code);
        Assert.Contains("'missing-locks.fed' does not exist", error.Message);
        Assert.Null(error.Path);
    }

    // ------------------------------------------------------------ HLA 1.3 text encoding

    [Fact]
    public void ParseFile_Latin1Fed_KeepsAccentsAndSaysLatin1WasAssumed() {
        var document = Parse("locks-latin1.fed");

        AssertLocksFed(document);
        var note = Assert.Single(document.Diagnostics, d => d.Message.Contains(Latin1Note));
        Assert.Equal(DiagnosticSeverity.Info, note.Severity);
        Assert.Null(note.Path);
    }

    [Fact]
    public void ParseFile_Latin1Omt_KeepsAccentsAndSaysLatin1WasAssumed() {
        var document = Parse("locks-latin1.omt");

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        Assert.Contains(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Info && d.Message.Contains(Latin1Note));
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.IndexOf('\uFFFD') >= 0);
    }

    [Fact]
    public void ParseFile_Utf8Fed_IsReadAsUtf8WithoutALatin1Note() {
        var document = Parse("locks-utf8.fed");

        AssertLocksFed(document);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(Latin1Note));
    }

    // ------------------------------------------------------------ XML encoding

    [Fact]
    public void ParseFile_XmlDeclaringLatin1_KeepsAccents() {
        var document = Parse("locks-latin1.xml");

        Assert.Equal(FomStandard.Ieee1516_2010, document.Standard);
        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        Assert.Contains("\u00e9cluse", document.Identification.Description);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(Latin1Note));
    }

    /// <summary>A declared encoding the runtime lacks is ignored with a warning; the bytes are read as UTF-8.</summary>
    [Fact]
    public void ParseFile_XmlDeclaringAnUnsupportedEncoding_IsReadIgnoringTheDeclarationWithAWarning() {
        var document = Parse("locks-unsupported-encoding.xml");

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == "Peniche");
        var warning = Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingNotSupported);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(FomDiagnosticCategory.Reading, warning.Category);
        Assert.Contains("x-harbour-unknown", warning.Message);
        Assert.Contains("utf-8", warning.Message);
    }

    /// <summary>When the file still cannot be read ignoring its declaration, the warning is followed by the error.</summary>
    [Fact]
    public void ParseFile_MalformedXmlDeclaringAnUnsupportedEncoding_ReportsTheWarningThenTheError() {
        var text = LocksFdd("x-harbour-unknown").Replace("</objectModel>", "");

        var document = ParseBytes("locks.xml", Utf8.GetBytes(text));

        Assert.Empty(document.ObjectClasses);
        Assert.Collection(
            document.Diagnostics,
            d => Assert.Equal((FomDiagnosticCodes.EncodingNotSupported, DiagnosticSeverity.Warning), (d.Code, d.Severity)),
            d => Assert.Equal((FomDiagnosticCodes.MalformedXml, DiagnosticSeverity.Error), (d.Code, d.Severity)));
    }

    /// <summary>XML that is not valid UTF-8 and declares no encoding is read as Latin-1, with a note.</summary>
    [Fact]
    public void ParseFile_XmlWithUndeclaredLatin1Bytes_IsReadAsLatin1WithANote() {
        var document = Parse("locks-undeclared-latin1.xml");

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        var note = Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingFallback);
        Assert.Equal(DiagnosticSeverity.Info, note.Severity);
        Assert.Contains(Latin1Note, note.Message);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.IndexOf('\uFFFD') >= 0);
    }

    /// <summary>Latin-1 bytes under a UTF-8 declaration: the declaration is ignored and the bytes read as Latin-1.</summary>
    [Fact]
    public void ParseFile_XmlDeclaringUtf8OverLatin1Bytes_IgnoresTheDeclaration() {
        var document = ParseBytes("locks.xml", Latin1.GetBytes(LocksFdd("UTF-8")));

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        var note = Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingDeclarationIgnored);
        Assert.Equal(DiagnosticSeverity.Info, note.Severity);
        Assert.Contains("iso-8859-1", note.Message);
    }

    /// <summary>Malformed Latin-1 XML: read as Latin-1, then reported malformed, the note first.</summary>
    [Fact]
    public void ParseFile_MalformedXmlWithUndeclaredLatin1Bytes_ReportsTheNoteThenTheError() {
        var text = LocksFdd("UTF-8").Replace(" encoding=\"UTF-8\"", "").Replace("</objectModel>", "");

        var document = ParseBytes("locks.xml", Latin1.GetBytes(text));

        Assert.Empty(document.ObjectClasses);
        Assert.Collection(
            document.Diagnostics,
            d => Assert.Equal(FomDiagnosticCodes.EncodingFallback, d.Code),
            d => Assert.Equal((FomDiagnosticCodes.MalformedXml, DiagnosticSeverity.Error), (d.Code, d.Severity)));
    }

    /// <summary>Malformed XML that is valid UTF-8 is a plain error: nothing is retried.</summary>
    [Fact]
    public void ParseFile_MalformedUtf8Xml_IsNotRetried() {
        var text = LocksFdd("UTF-8").Replace("</objectModel>", "");

        var document = ParseBytes("locks.xml", Utf8.GetBytes(text));

        var only = Assert.Single(document.Diagnostics);
        Assert.Equal(FomDiagnosticCodes.MalformedXml, only.Code);
    }

    /// <summary>
    /// An XML file with no element at all (empty, blank, or only a declaration and comments) is
    /// reported as having no root element, not as malformed XML.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   \n\n")]
    [InlineData("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- The harbour model was never written. -->\n")]
    [InlineData("<?xml version=\"1.0\"?><?harbour-tool version=\"2\"?>")]
    public void ParseFile_XmlWithNoElement_ReportsTheMissingRoot(string text) {
        var document = ParseBytes("locks.xml", Utf8.GetBytes(text));

        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.XmlRootMissing, error.Code);
        Assert.Equal(FomDiagnosticCategory.Reading, error.Category);
        Assert.True(document.IsEmpty);
    }

    /// <summary>Text that is not XML at all stays malformed XML: it has content, just no markup.</summary>
    [Fact]
    public void ParseFile_PlainTextAsXml_IsMalformedXml() {
        var document = ParseBytes("locks.xml", Utf8.GetBytes("The lock keeper's notes for Tuesday."));

        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.MalformedXml, error.Code);
    }

    /// <summary>Broken markup before any element is malformed XML, not a missing root.</summary>
    [Fact]
    public void ParseFile_BrokenDeclaration_IsMalformedXml() {
        var document = ParseBytes("locks.xml", Utf8.GetBytes("<?xml version="));

        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.MalformedXml, error.Code);
    }

    /// <summary>Text handed over through a reader gets the same missing-root report as a file.</summary>
    [Fact]
    public void Parse_TextReaderWithNoElement_ReportsTheMissingRoot() {
        var document = new Ieee1516XmlParser().Parse(
            new StringReader("<?xml version=\"1.0\"?>\n<!-- empty -->"), "locks.xml");

        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.XmlRootMissing, error.Code);
        Assert.Equal("locks.xml", document.SourcePath);
    }

    // ------------------------------------------------------------ Parse(TextReader, standard)

    [Fact]
    public void Parse_UnknownStandard_ValidFdd_IsDetectedWithoutAWarning() {
        var document = FomFileParser.Parse(new StringReader(HarbourFdd), FomStandard.Unknown);

        Assert.Equal(FomStandard.Ieee1516_2010, document.Standard);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(UndeterminedWarning));
        Assert.DoesNotContain(document.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
    }

    [Fact]
    public void Parse_UnknownStandard_FedText_IsDetectedWithoutAWarning() {
        var document = FomFileParser.Parse(new StringReader(HarbourFed), FomStandard.Unknown);

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.Equal("FED", document.Identification.Type);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(UndeterminedWarning));
    }

    [Fact]
    public void Parse_UnknownStandard_UsesTheSourcePathExtensionWhenContentIsAmbiguous() {
        const string bareFed = "(objects (class ObjectRoot (class Barge)))";

        var document = FomFileParser.Parse(new StringReader(bareFed), FomStandard.Unknown, "locks.fed");

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(UndeterminedWarning));
    }

    [Fact]
    public void Parse_UnknownStandard_UndetectableText_StillFallsBackWithAWarning() {
        var document = FomFileParser.Parse(new StringReader("harbour lock schedule, not a FOM"), FomStandard.Unknown);

        var first = document.Diagnostics[0];
        Assert.Equal(DiagnosticSeverity.Warning, first.Severity);
        Assert.Contains(UndeterminedWarning, first.Message);
    }

    [Fact]
    public void Parse_Hla13_OmtText_UsesTheOmtParser() {
        var document = FomFileParser.Parse(new StringReader(HarbourOmt), FomStandard.Hla13);

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.NotEqual("FED", document.Identification.Type);
        Assert.Contains(document.Diagnostics, d => d.Message.Contains("DIF HLA-OMT"));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == "Barge");
        Assert.False(document.HasErrors, Describe(document));
    }

    [Fact]
    public void Parse_Hla13_FedText_UsesTheFedParser() {
        var document = FomFileParser.Parse(new StringReader(HarbourFed), FomStandard.Hla13);

        Assert.Equal("FED", document.Identification.Type);
        Assert.Contains(document.AllObjectClasses(), c => c.Name == "Barge");
        Assert.False(document.HasErrors, Describe(document));
    }

    [Fact]
    public void Parse_Ieee2010_KeepsTheGivenSourcePath() {
        var path = Path.Combine(AppContext.BaseDirectory, "locks.xml");

        var document = FomFileParser.Parse(new StringReader(HarbourFdd), FomStandard.Ieee1516_2010, path);

        Assert.Equal(path, document.SourcePath);
        Assert.Contains(document.AllObjectClasses(), c => c.Name == "Barge");
    }

    // ------------------------------------------------------------ FomDiagnostic.Path

    [Fact]
    public void XmlParser_MalformedXml_DiagnosticPathIsNotTheFilePath() {
        const string sourcePath = "locks.xml";

        var document = new Ieee1516XmlParser().Parse(new StringReader("<objectModel><objects>"), sourcePath);

        Assert.Equal(sourcePath, document.SourcePath);
        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Null(error.Path);
        Assert.NotNull(error.Line);
    }

    [Fact]
    public void XmlParser_EmptyDocument_DiagnosticPathIsNotTheFilePath() {
        const string sourcePath = "locks.xml";

        var document = new Ieee1516XmlParser().Parse(new StringReader(""), sourcePath);

        Assert.True(document.HasErrors);
        Assert.All(document.Diagnostics, d => Assert.NotEqual(sourcePath, d.Path));
    }

    [Fact]
    public void XmlParser_WrongRootElement_PathIsTheElementNotTheFile() {
        const string sourcePath = "locks.xml";

        var document = new Ieee1516XmlParser().Parse(new StringReader("<harbour><objects/></harbour>"), sourcePath);

        var error = Assert.Single(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal("harbour", error.Path);
    }

    // ------------------------------------------------------------ argument validation

    [Fact]
    public void Parse_UndefinedStandard_Throws() {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => FomFileParser.Parse(new StringReader(HarbourFdd), (FomStandard)99));

        Assert.Equal("standard", ex.ParamName);
    }

    [Fact]
    public void Parse_NullReader_Throws() {
        Assert.Throws<ArgumentNullException>(() => FomFileParser.Parse(null!, FomStandard.Unknown));
    }

    [Theory]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void XmlParser_Ieee1516Standard_IsAccepted(FomStandard standard) {
        Assert.Equal(standard, new Ieee1516XmlParser(standard).Standard);
    }

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Hla13)]
    [InlineData((FomStandard)99)]
    public void XmlParser_NonIeee1516Standard_Throws(FomStandard standard) {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new Ieee1516XmlParser(standard));

        Assert.Equal("standard", ex.ParamName);
    }

    // ------------------------------------------------------------ input I/O failures

    [Theory]
    [InlineData(nameof(Ieee1516XmlParser))]
    [InlineData(nameof(FedParser))]
    [InlineData(nameof(OmtDifParser))]
    public void Parser_FailingReader_Propagates(string parserName) {
        var parser = CreateParser(parserName);

        Assert.Throws<IOException>(() => parser.Parse(new FailingReader()));
    }

    [Theory]
    [InlineData(nameof(Ieee1516XmlParser))]
    [InlineData(nameof(FedParser))]
    [InlineData(nameof(OmtDifParser))]
    public void Parser_DisposedReader_Propagates(string parserName) {
        var parser = CreateParser(parserName);

        Assert.Throws<ObjectDisposedException>(() => parser.Parse(DisposedReader()));
    }

    /// <summary>The parsers are internal, so theories name them and build them here.</summary>
    private static IFomParser CreateParser(string parserName) => parserName switch {
        nameof(Ieee1516XmlParser) => new Ieee1516XmlParser(),
        nameof(FedParser) => new FedParser(),
        nameof(OmtDifParser) => new OmtDifParser(),
        _ => throw new ArgumentOutOfRangeException(nameof(parserName), parserName, "Unknown parser."),
    };

    [Fact]
    public void XmlParser_UndecodableReader_Propagates() {
        Assert.Throws<DecoderFallbackException>(() => new Ieee1516XmlParser().Parse(StrictUtf8ReaderOverLatin1Bytes()));
    }

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Hla13)]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void Parse_FailingReader_Propagates(FomStandard standard) {
        Assert.Throws<IOException>(() => FomFileParser.Parse(new FailingReader(), standard));
    }

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Ieee1516_2010)]
    public void Parse_DisposedReader_Propagates(FomStandard standard) {
        Assert.Throws<ObjectDisposedException>(() => FomFileParser.Parse(DisposedReader(), standard));
    }

    [Fact]
    public void Parse_UndecodableReader_Propagates() {
        Assert.Throws<DecoderFallbackException>(
            () => FomFileParser.Parse(StrictUtf8ReaderOverLatin1Bytes(), FomStandard.Unknown));
    }

    [Fact]
    public void Parse_MalformedContent_DoesNotThrow() {
        var document = FomFileParser.Parse(new StringReader("<objectModel><objects>"), FomStandard.Ieee1516_2010);

        Assert.True(document.HasErrors);
    }

    // ------------------------------------------------------------ declared vs actual encoding

    /// <summary>What a .NET string writer produces: UTF-8 bytes under a utf-16 declaration.</summary>
    [Fact]
    public void ParseFile_Utf8XmlDeclaringUtf16_IsReadWithAnInfo() {
        var document = ParseBytes("locks.xml", Utf8.GetBytes(LocksFdd("utf-16")));

        Assert.Equal(FomStandard.Ieee1516_2010, document.Standard);
        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        var note = Assert.Single(document.Diagnostics, d => d.Message.Contains("XML declaration"));
        Assert.Equal(DiagnosticSeverity.Info, note.Severity);
        Assert.Contains("utf-8", note.Message);
    }

    [Fact]
    public void ParseFile_Latin1XmlDeclaringUtf16WithAccentsPastTheHead_KeepsTheAccents() {
        // An ASCII head longer than the 8 KB detection window, so only the whole file shows it is Latin-1.
        var padding = "<!--" + new string('x', 9000) + "-->";
        var text = LocksFdd("utf-16").Replace("<objects>", padding + "<objects>");

        var document = ParseBytes("locks.xml", Latin1.GetBytes(text));

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
    }

    [Fact]
    public void ParseFile_MalformedUtf8XmlDeclaringUtf16_ReportsTheMarkupError() {
        var document = ParseBytes("locks.xml", Utf8.GetBytes(LocksFdd("utf-16").Replace("</objects>", "")));

        Assert.Contains(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Error && d.Code == FomDiagnosticCodes.MalformedXml);
        Assert.Contains(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Info && d.Message.Contains("XML declaration"));
    }

    /// <summary>
    /// The windows-1252 code page is up to the runtime: .NET Framework has it; .NET reads it only once the
    /// application registers CodePagesEncodingProvider, and otherwise falls back to Latin-1 with a warning.
    /// </summary>
    [Fact]
    public void ParseFile_XmlDeclaringWindows1252_IsReadOnEveryPlatform() {
        var document = ParseBytes("locks.xml", Latin1.GetBytes(LocksFdd("windows-1252")));

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
#if NETFRAMEWORK
        Assert.DoesNotContain(document.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingNotSupported);
#else
        var warning = Assert.Single(document.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingNotSupported);
        Assert.Contains("iso-8859-1", warning.Message);
#endif
    }

    // ------------------------------------------------------------ detection head

    /// <summary>
    /// A character cut in two at the 8 KB head boundary must not make the head look like
    /// Latin-1; here that would mangle the accents when the declaration is ignored.
    /// </summary>
    [Fact]
    public void ParseFile_Utf8CharacterCutByTheHead_IsStillReadAsUtf8() {
        const string start = "<?xml version=\"1.0\" encoding=\"utf-16\"?>\n<!-- ";
        var padding = new string('~', 8191 - Utf8.GetByteCount(start));
        var text = LocksFdd("utf-16").Replace("?>", "?>\n<!-- " + padding + "\u00e9 -->");
        var bytes = Utf8.GetBytes(text);
        Assert.Equal(0xC3, bytes[8191]);   // the head ends on the lead byte of the cut character

        var document = ParseBytes("locks.xml", bytes);

        Assert.False(document.HasErrors, Describe(document));
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
    }

    [Fact]
    public void ParseFile_FedWithLatin1PastTheHead_IsReadAsLatin1() {
        var text = "(FED\n" + string.Concat(Enumerable.Repeat("; harbour log line\n", 600))
            + "(Federation Locks) (FEDversion v1.3)\n(objects (class ObjectRoot (class " + BargeClass + ")))\n)\n";

        var document = ParseBytes("locks.fed", Latin1.GetBytes(text));

        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        Assert.Contains(document.Diagnostics, d => d.Severity == DiagnosticSeverity.Info && d.Message.Contains(Latin1Note));
    }

    // ------------------------------------------------------------ fallback diagnostics

    [Fact]
    public void ParseFile_UnrecognisableLatin1Fed_WarnsFirstThenNotesLatin1() {
        var bytes = Latin1.GetBytes("(objects (class ObjectRoot (class " + BargeClass + ")))\n");

        var document = ParseBytes("locks.txt", bytes);

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.Contains(document.AllObjectClasses(), c => c.Name == BargeClass);
        Assert.Equal(DiagnosticSeverity.Warning, document.Diagnostics[0].Severity);
        Assert.Contains(UndeterminedWarning, document.Diagnostics[0].Message);
        Assert.Equal(DiagnosticSeverity.Info, document.Diagnostics[1].Severity);
        Assert.Contains(Latin1Note, document.Diagnostics[1].Message);
    }

    /// <summary>Detected content goes to its own parser only; there is no XML-first retry.</summary>
    [Fact]
    public void Parse_UnknownStandard_BrokenFedText_ReturnsTheFedDocument() {
        // Detected from the FEDversion clause, but missing the (FED ...) wrapper the FED parser requires.
        const string brokenFed = "(Federation HarbourLocks) (FEDversion v1.3) (objects (class ObjectRoot (class Barge";

        var document = FomFileParser.Parse(new StringReader(brokenFed), FomStandard.Unknown);

        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.Equal("FED", document.Identification.Type);
        Assert.True(document.HasErrors);
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains(UndeterminedWarning));
        Assert.DoesNotContain(document.Diagnostics, d => d.Message.Contains("read as XML"));
    }

    // ------------------------------------------------------------ one reader rule for every standard

    [Theory]
    [InlineData(FomStandard.Unknown)]
    [InlineData(FomStandard.Hla13)]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void Parse_ReaderFailingOtherwise_GivesAnErrorDocumentForEveryStandard(FomStandard standard) {
        var document = FomFileParser.Parse(new UnsupportedReader(), standard, "locks.fed");

        Assert.Equal(standard, document.Standard);
        var error = Assert.Single(document.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("Could not read the document", error.Message);
        Assert.Equal(Path.GetFullPath("locks.fed"), document.SourcePath);
    }

    // ------------------------------------------------------------ helpers

    private static FomDocument Parse(string fileName) => FomFileParser.ParseFile(TestFiles.Path(Folder, fileName));

    /// <summary>The harbour FDD under another declared encoding, with the accented barge class.</summary>
    private static string LocksFdd(string declaredEncoding) => HarbourFdd
        .Replace("encoding=\"UTF-8\"", $"encoding=\"{declaredEncoding}\"")
        .Replace("<name>Barge</name>", $"<name>{BargeClass}</name>");

    /// <summary>Writes <paramref name="bytes"/> to a fresh temporary file and parses it.</summary>
    private static FomDocument ParseBytes(string fileName, byte[] bytes) {
        var directory = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-file-reading-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            var path = Path.Combine(directory, fileName);
            File.WriteAllBytes(path, bytes);
            return FomFileParser.ParseFile(path);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void AssertLocksFed(FomDocument document) {
        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.False(document.HasErrors, Describe(document));
        var barge = Assert.Single(document.AllObjectClasses(), c => c.Name == BargeClass);
        Assert.Contains(barge.Attributes, a => a.Name == LockAttribute);
    }

    private static string Describe(FomDocument document) =>
        string.Join(Environment.NewLine, document.Diagnostics.Select(d => d.ToString()));

    private static StringReader DisposedReader() {
        var reader = new StringReader(HarbourFdd);
        reader.Dispose();
        return reader;
    }

    private static StreamReader StrictUtf8ReaderOverLatin1Bytes() {
        var bytes = Encoding.GetEncoding(28591).GetBytes("<objectModel><name>" + BargeClass + "</name></objectModel>");
        return new StreamReader(new MemoryStream(bytes), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
    }

    /// <summary>A reader whose underlying input fails on every read.</summary>
    private sealed class FailingReader : TextReader {
        public override int Peek() => throw Failure();

        public override int Read() => throw Failure();

        public override int Read(char[] buffer, int index, int count) => throw Failure();

        public override string ReadToEnd() => throw Failure();

        private static IOException Failure() => new("The harbour log could not be read.");
    }

    /// <summary>A reader that fails with something other than an input failure.</summary>
    private sealed class UnsupportedReader : TextReader {
        public override int Peek() => throw Failure();

        public override int Read() => throw Failure();

        public override int Read(char[] buffer, int index, int count) => throw Failure();

        public override string ReadToEnd() => throw Failure();

        private static NotSupportedException Failure() => new("The harbour log cannot be read this way.");
    }
}
