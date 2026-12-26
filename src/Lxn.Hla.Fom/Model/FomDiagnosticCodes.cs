using System;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// The code of every diagnostic the library raises. Applications read them as strings through
/// <see cref="FomDiagnostic.Code"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each range belongs to one <see cref="FomDiagnosticCategory"/>: FOM1xxx Reading, FOM2xxx IEEE 1516
/// XML content and FOM3xxx HLA 1.3 content (both Content), FOM4xxx Hla13Merge, FOM5xxx ModuleMerge,
/// FOM6xxx Loader, FOM7xxx Structure and FOM8xxx Completeness.
/// </para>
/// <para>Once released, a code is never renumbered or reused for another meaning.</para>
/// </remarks>
public static class FomDiagnosticCodes {
    // ---- FOM1xxx: reading, format, encoding (Reading) ---------------------------------------

    /// <summary>The file, or a folder on its path, does not exist (Error).</summary>
    public const string FileNotFound = "FOM1001";

    /// <summary>The file exists but this process has no permission to read it (Error).</summary>
    public const string FileAccessDenied = "FOM1002";

    /// <summary>Another program holds the file open without sharing it, so it could not be read; trying again may work (Error).</summary>
    public const string FileInUse = "FOM1003";

    /// <summary>The file is too large to load into memory (Error).</summary>
    public const string FileTooLarge = "FOM1004";

    /// <summary>No file path was given, or it was blank (Error).</summary>
    public const string NoFilePath = "FOM1005";

    /// <summary>The file or stream could not be read for another reason, such as an invalid path or a device error (Error).</summary>
    public const string FileUnreadable = "FOM1006";

    /// <summary>The loader could not tell which HLA standard a file follows (Error).</summary>
    public const string StandardNotDetected = "FOM1007";

    /// <summary>The standard could not be detected from the content, so the parser assumed one (Warning).</summary>
    public const string StandardAssumed = "FOM1008";

    /// <summary>An XML root named no known IEEE 1516 revision by its namespace or DTDversion, so one was assumed (Info).</summary>
    public const string NamespaceNotRecognised = "FOM1009";

    /// <summary>
    /// A file was neither UTF-8 nor marked, and was read as Latin-1 (Info): an HLA 1.3 file, or an XML file
    /// that declares no encoding.
    /// </summary>
    public const string EncodingFallback = "FOM1010";

    /// <summary>An XML declaration named an encoding the bytes are not in, and was ignored (Info).</summary>
    public const string EncodingDeclarationIgnored = "FOM1011";

    /// <summary>
    /// An XML declaration named an encoding this runtime cannot read: a Warning when the file was then read
    /// ignoring the declaration, an Error when it still could not be read.
    /// </summary>
    public const string EncodingNotSupported = "FOM1012";

    /// <summary>The file is not well-formed XML, or goes over a limit on entities or nesting, so nothing was read from it (Error).</summary>
    public const string MalformedXml = "FOM1013";

    /// <summary>
    /// The XML document has no root element (an empty file, or only a declaration, comments and
    /// whitespace), so nothing was read from it (Error).
    /// </summary>
    public const string XmlRootMissing = "FOM1014";

    /// <summary>An HLA 1.3 object model was read with one of its two known header lines (Info).</summary>
    public const string OmtHeaderRecognised = "FOM1015";

    /// <summary>An HLA 1.3 object model opens with neither known header line (Warning).</summary>
    public const string OmtHeaderMissing = "FOM1016";

    /// <summary>A parser failed unexpectedly on a file (Error).</summary>
    public const string ParserFailed = "FOM1017";

    // ---- FOM2xxx: IEEE 1516 XML content (Content) ---------------------------------------------

    /// <summary>The XML root element is not <c>objectModel</c> (Error).</summary>
    public const string XmlRootUnexpected = "FOM2001";

    /// <summary>An XML element is present but carries nothing; it was ignored (Warning).</summary>
    public const string XmlElementEmpty = "FOM2002";

    /// <summary>A named XML element has no name; a placeholder was used (Warning).</summary>
    public const string XmlElementUnnamed = "FOM2003";

    /// <summary>A datatype name is defined twice in one XML file, in one table or two; the first definition is kept (Warning).</summary>
    public const string XmlDataTypeRepeated = "FOM2004";

    /// <summary>An IEEE 1516 class tree is nested deeper than the parser follows; the classes below the limit were not read (Warning).</summary>
    public const string XmlNestingTooDeep = "FOM2005";

    /// <summary>
    /// A table the library does not read; its content was skipped: a Warning for a datatype table, an
    /// Info for any other table of the object model.
    /// </summary>
    public const string XmlTableSkipped = "FOM2006";

    // ---- FOM3xxx: HLA 1.3 content, FED and OMT (Content) --------------------------------------

    /// <summary>Unbalanced parentheses or an unterminated string in an S-expression (Warning).</summary>
    public const string MalformedSExpression = "FOM3001";

    /// <summary>A FED file does not begin with a <c>(FED …)</c> element (Error).</summary>
    public const string FedElementMissing = "FOM3002";

    /// <summary>A FED file declares no <c>(objects …)</c> or no <c>(interactions …)</c> block (Warning).</summary>
    public const string FedBlockMissing = "FOM3003";

    /// <summary>A FED header clause carries no value (Warning).</summary>
    public const string Hla13ValueMissing = "FOM3004";

    /// <summary>An HLA 1.3 element declares no name (Warning).</summary>
    public const string Hla13ElementUnnamed = "FOM3005";

    /// <summary>A FED attribute or interaction class has too few or too many tokens (Warning).</summary>
    public const string Hla13TokenCount = "FOM3006";

    /// <summary>An HLA 1.3 class tree is nested deeper than the parser follows (Warning).</summary>
    public const string Hla13NestingTooDeep = "FOM3007";

    /// <summary>An element the HLA 1.3 grammar does not define (Info).</summary>
    public const string Hla13ElementUnrecognised = "FOM3008";

    /// <summary>An OMT file could not be read as a whole and was recovered block by block (Warning).</summary>
    public const string OmtRecoveryUsed = "FOM3009";

    /// <summary>An OMT value is missing its closing quote (Warning).</summary>
    public const string OmtUnterminatedString = "FOM3010";

    /// <summary>No block could be recovered from an OMT file (Error).</summary>
    public const string OmtNothingRecovered = "FOM3011";

    /// <summary>How many blocks recovery read from an OMT file (Info).</summary>
    public const string OmtBlocksRecovered = "FOM3012";

    /// <summary>Two OMT classes or interactions declare the same ID (Warning).</summary>
    public const string OmtDuplicateId = "FOM3013";

    /// <summary>An OMT parent pointer names the element itself (Warning).</summary>
    public const string OmtParentIsSelf = "FOM3014";

    /// <summary>An OMT parent pointer names no declared element (Warning).</summary>
    public const string OmtParentNotFound = "FOM3015";

    /// <summary>An OMT class or interaction declares no ID, so nothing can inherit from it (Warning).</summary>
    public const string OmtIdMissing = "FOM3016";

    /// <summary>OMT parent pointers form a cycle (Warning).</summary>
    public const string OmtParentCycle = "FOM3017";

    /// <summary>An OMT parent pointer gives a name instead of an ID and was resolved by name (Warning).</summary>
    public const string OmtParentByName = "FOM3018";

    /// <summary>An OMT names the FED it was written for, which the model has no place for (Info).</summary>
    public const string OmtFedNameNoted = "FOM3019";

    // ---- FOM4xxx: FED+OMT merge (Hla13Merge) ---------------------------------------------------

    /// <summary>An element one file of an HLA 1.3 pair declares and the other does not (Warning).</summary>
    public const string PairMismatch = "FOM4001";

    /// <summary>What the merge of an HLA 1.3 pair took from the OMT (Info).</summary>
    public const string PairMerged = "FOM4002";

    /// <summary>
    /// A class the two files of an HLA 1.3 pair place under different parents, paired by its own name alone, so
    /// what it took from the OMT is a guess (Warning; Info in the management object model).
    /// </summary>
    public const string PairMatchedByName = "FOM4003";

    // ---- FOM5xxx: module merge (ModuleMerge) ---------------------------------------------------

    /// <summary>
    /// A later module defines an element differently from an earlier one, or gives a note label
    /// different text (Warning).
    /// </summary>
    public const string ModuleMergeConflict = "FOM5001";

    /// <summary>The modules follow different IEEE 1516 revisions (Warning).</summary>
    public const string MixedRevisions = "FOM5002";

    /// <summary>
    /// A class breaks the IEEE 1516 module-merge rule under the internal strict merge (Error).
    /// No load raises it: the loader always merges leniently until strict merging is settled.
    /// </summary>
    public const string StrictMergeViolation = "FOM5003";

    // ---- FOM6xxx: loader composition (Loader) --------------------------------------------------

    /// <summary>HLA 1.3 and IEEE 1516 files were loaded together (Error).</summary>
    public const string StandardsMixed = "FOM6001";

    /// <summary>The HLA 1.3 files are not one FED, one OMT or one of each (Error).</summary>
    public const string Hla13FileMix = "FOM6002";

    // ---- FOM7xxx: seal and builder invariants (Structure) -------------------------------------

    /// <summary>A class listed in a second place in its tree; the second listing was dropped (Error).</summary>
    public const string ClassListedTwice = "FOM7001";

    /// <summary>A class listed below its own descendant; the link was dropped (Error).</summary>
    public const string ClassCycle = "FOM7002";

    // ---- FOM8xxx: completeness (Completeness) --------------------------------------------------

    /// <summary>A datatype used but defined nowhere (Warning).</summary>
    public const string DataTypeNotDefined = "FOM8001";

    /// <summary>The category the range of <paramref name="code"/> belongs to.</summary>
    /// <param name="code">A library diagnostic code.</param>
    /// <returns>The category of the code's range.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a <c>FOMnxxx</c> code of a known range.</exception>
    internal static FomDiagnosticCategory CategoryOf(string code) {
        if (code is null || code.Length != 7 || !code.StartsWith("FOM", StringComparison.Ordinal)) {
            throw new ArgumentException($"'{code}' is not a library diagnostic code.", nameof(code));
        }

        return code[3] switch {
            '1' => FomDiagnosticCategory.Reading,
            '2' or '3' => FomDiagnosticCategory.Content,
            '4' => FomDiagnosticCategory.Hla13Merge,
            '5' => FomDiagnosticCategory.ModuleMerge,
            '6' => FomDiagnosticCategory.Loader,
            '7' => FomDiagnosticCategory.Structure,
            '8' => FomDiagnosticCategory.Completeness,
            _ => throw new ArgumentException($"'{code}' is not in a known code range.", nameof(code)),
        };
    }
}
