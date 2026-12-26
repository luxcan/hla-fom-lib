using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;

namespace Lxn.Hla.Fom;

/// <summary>
/// Loads a FOM the way most applications need it: parse the files, merge them, check completeness.
/// Also lists the file formats it reads and detects a file's standard, for file pickers.
/// </summary>
/// <remarks>
/// <para>Accepted inputs:</para>
/// <list type="bullet">
/// <item>HLA 1.3: one <c>.fed</c>; one <c>.omt</c>/<c>.omd</c> object model on its own (class names
/// are then rooted at its topmost class, with no <c>ObjectRoot.</c> and no MOM); or one of each,
/// which are merged with the FED as the spine.</item>
/// <item>IEEE 1516: one FDD, or several FOM modules in dependency order, which are merged.</item>
/// </list>
/// <para>
/// Problems in the files — unreadable, malformed, unsupported, mixed standards — are reported as
/// error diagnostics, never thrown. An application that wants an exception throws its own when
/// <see cref="FomLoadResult.HasErrors"/> is true. IEEE 1516 modules are always merged leniently:
/// a conflict between modules is a warning, and the earlier module's definition is kept.
/// </para>
/// <para>
/// Every issue one load finds is in one list, <see cref="FomLoadResult.Diagnostics"/>, in a fixed
/// order: each file's own (Reading, Content), in input order, each placed in its file through
/// <see cref="FomDiagnostic.SourceFile"/>; then the merge's (Hla13Merge or ModuleMerge); then the
/// loader's (Loader); then the datatypes an IEEE 1516 document uses but defines nowhere
/// (Completeness, most used first); then the class links sealing dropped (Structure).
/// </para>
/// </remarks>
public static class FomLoader {
    private static readonly IReadOnlyList<FomFileFormat> Formats = Array.AsReadOnly(new FomFileFormat[] {
        new(FomStandard.Hla13, ".fed"),
        new(FomStandard.Hla13, ".omt", ".omd"),
        new(FomStandard.Ieee1516_2000, ".xml", ".fdd"),
        new(FomStandard.Ieee1516_2010, ".xml", ".fdd"),
        new(FomStandard.Ieee1516_2025, ".xml", ".fdd"),
    });

    /// <summary>
    /// Every file format <see cref="Load(string[])"/> reads, in a fixed order: HLA 1.3 <c>.fed</c>;
    /// HLA 1.3 <c>.omt</c>/<c>.omd</c>; then IEEE 1516-2000, 1516-2010 and 1516-2025, each
    /// <c>.xml</c>/<c>.fdd</c>. For building file-dialog filters and checking an extension before loading.
    /// </summary>
    public static IReadOnlyList<FomFileFormat> SupportedFormats => Formats;

    /// <summary>
    /// Works out which standard a file follows by reading at most its first 8 KB. Never throws on
    /// the file: a blank, invalid, missing, locked or unreadable path, and content that follows no
    /// known standard, all give <see cref="FomStandard.Unknown"/>.
    /// </summary>
    /// <param name="filePath">The file to inspect.</param>
    /// <exception cref="ArgumentNullException"><paramref name="filePath"/> is null.</exception>
    /// <remarks>
    /// The content decides; the extension is consulted only when the content is ambiguous. HLA 1.3
    /// FED and OMT files both give <see cref="FomStandard.Hla13"/>. When comments fill the 8 KB before an
    /// XML root element, only the extension is left to judge by, and <see cref="Load(string[])"/>, which
    /// reads the whole file, may find another IEEE 1516 revision.
    /// </remarks>
    public static FomStandard DetectStandard(string filePath) {
        Guard.NotNull(filePath);
        return FomFileParser.DetectStandard(filePath);
    }

    /// <summary>Loads the given files as one FOM.</summary>
    /// <param name="filePaths">The files, in dependency order for IEEE 1516 modules.</param>
    /// <exception cref="ArgumentNullException"><paramref name="filePaths"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="filePaths"/> is empty or contains a null.</exception>
    public static FomLoadResult Load(params string[] filePaths) {
        Guard.NotNull(filePaths);
        return Load((IReadOnlyList<string>)filePaths);
    }

    /// <inheritdoc cref="Load(string[])"/>
    public static FomLoadResult Load(IReadOnlyList<string> filePaths) {
        Guard.NotNull(filePaths);
        if (filePaths.Count == 0) {
            throw new ArgumentException("At least one file is required.", nameof(filePaths));
        }

        if (filePaths.Any(path => path is null)) {
            throw new ArgumentException("File paths cannot contain null.", nameof(filePaths));
        }

        return Load(filePaths.Select(ParsedFile.Read).ToList());
    }

    /// <summary>
    /// Loads one FOM file whose bytes come from a stream rather than from disk, for example text an
    /// application generated or a file held in memory. It is read exactly as a file is: the same
    /// detection, decoding, completeness check and diagnostics.
    /// </summary>
    /// <param name="stream">The file's bytes, read from its current position to the end. It is not closed.</param>
    /// <param name="sourceName">
    /// Stands in for the file's path: it becomes <see cref="FomDocument.SourcePath"/> and each
    /// diagnostic's <see cref="FomDiagnostic.SourceFile"/>, and its extension (for example <c>.fed</c>
    /// or <c>.omt</c>) is consulted when the content alone does not say which format it is.
    /// </param>
    /// <remarks>
    /// One stream is one file: an HLA 1.3 FED/OMT pair or several IEEE 1516 modules need the path
    /// overloads. A stream that fails while being read gives an error diagnostic (FOM1006), as an
    /// unreadable file does.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="sourceName"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or <paramref name="sourceName"/> is empty or white space.</exception>
    public static FomLoadResult Load(Stream stream, string sourceName) {
        Guard.NotNull(stream);
        Guard.NotNull(sourceName);
        if (!stream.CanRead) {
            throw new ArgumentException("The stream cannot be read.", nameof(stream));
        }

        if (StringChecks.IsNullOrWhiteSpace(sourceName)) {
            throw new ArgumentException("A source name is required.", nameof(sourceName));
        }

        return Load(new List<ParsedFile> { ParsedFile.FromStream(stream, sourceName) });
    }

    /// <summary>Composes parsed files into one result: one standard, then the HLA 1.3 pair rules or the module merge.</summary>
    private static FomLoadResult Load(List<ParsedFile> files) {
        if (files.Any(file => file.Document.Standard == FomStandard.Unknown)) {
            return FailUndetected(files);
        }

        var hla13 = files.Where(file => file.Document.Standard == FomStandard.Hla13).ToList();
        if (hla13.Count == files.Count) {
            return LoadHla13(hla13);
        }

        if (hla13.Count == 0) {
            return LoadIeee1516(files.Select(file => file.Document).ToList());
        }

        return Fail(files, LoaderError(FomDiagnosticCodes.StandardsMixed, "HLA 1.3 and IEEE 1516 files cannot be loaded together."));
    }

    private static FomLoadResult LoadHla13(List<ParsedFile> files) {
        var feds = files.Where(file => !file.IsHla13ObjectModel).ToList();
        var objectModels = files.Where(file => file.IsHla13ObjectModel).ToList();

        if (feds.Count > 1 || objectModels.Count > 1) {
            return Fail(files, LoaderError(FomDiagnosticCodes.Hla13FileMix, "HLA 1.3 takes one .fed, one .omt, or one of each."));
        }

        if (feds.Count == 1 && objectModels.Count == 1) {
            return Finish(Hla13FomMerger.Merge(feds[0].Document, objectModels[0].Document, objectModelFirst: files[0].IsHla13ObjectModel));
        }

        return Finish(files[0].Document);
    }

    private static FomLoadResult LoadIeee1516(List<FomDocument> modules) {
        if (modules.Count == 1) {
            return Finish(modules[0]);
        }

        // The merger adds its own conflict and mixed-revision warnings; the loader only composes.
        return Finish(FomModuleMerger.Merge(modules));
    }

    /// <summary>
    /// A result that is only diagnostics: every file's, then the loader's own errors. The parsed
    /// documents are left as they are; nothing was merged.
    /// </summary>
    private static FomLoadResult Fail(List<ParsedFile> files, params FomDiagnostic[] errors) {
        var document = new FomDocument();
        document.Diagnostics.AddRange(files.SelectMany(file => file.Document.Diagnostics));
        document.Diagnostics.AddRange(errors);
        return Finish(document);
    }

    /// <summary>
    /// A result that is only diagnostics, when a file's standard could not be told: every file's,
    /// in input order, each readable file whose standard is unknown followed by its own Reading
    /// error. Nothing was merged. A single file keeps its path as the document's
    /// <see cref="FomDocument.SourcePath"/>, as a successful load does; several files leave it null.
    /// </summary>
    private static FomLoadResult FailUndetected(List<ParsedFile> files) {
        var document = new FomDocument { SourcePath = files.Count == 1 ? files[0].Document.SourcePath : null };
        foreach (var file in files) {
            document.Diagnostics.AddRange(file.Document.Diagnostics);
            if (file.Document.Standard == FomStandard.Unknown && !file.Document.HasErrors) {
                document.Diagnostics.Add(FomDiagnostic.Create(
                    FomDiagnosticCodes.StandardNotDetected,
                    DiagnosticSeverity.Error,
                    "Could not tell which HLA standard the file follows.",
                    sourceFile: file.Document.SourcePath));
            }
        }

        return Finish(document);
    }

    /// <summary>An error about how the files were combined, which belongs to no one file.</summary>
    private static FomDiagnostic LoaderError(string code, string message) =>
        FomDiagnostic.Create(code, DiagnosticSeverity.Error, message);

    /// <summary>
    /// Adds the completeness check's findings to the document the load publishes, then seals it,
    /// which adds any class link it has to drop after them.
    /// </summary>
    private static FomLoadResult Finish(FomDocument document) {
        document.Diagnostics.AddRange(FomCompleteness.Check(document));
        document.Seal();
        return new FomLoadResult(document);
    }

    /// <summary>One file as parsed, and which HLA 1.3 dialect it was read as.</summary>
    private sealed class ParsedFile {
        private ParsedFile(FomDocument document, bool isHla13ObjectModel) {
            Document = document;
            IsHla13ObjectModel = isHla13ObjectModel;
        }

        public FomDocument Document { get; }

        public bool IsHla13ObjectModel { get; }

        /// <summary>Parses one file and places each of its diagnostics in it.</summary>
        public static ParsedFile Read(string path) {
            var document = FomFileParser.ParseFile(path, out var isHla13ObjectModel);
            PlaceDiagnostics(document, document.SourcePath ?? (StringChecks.IsNullOrWhiteSpace(path) ? null : path));
            return new ParsedFile(document, isHla13ObjectModel);
        }

        /// <summary>Parses one stream as a file named <paramref name="sourceName"/> and places each of its diagnostics in it.</summary>
        public static ParsedFile FromStream(Stream stream, string sourceName) {
            var document = FomFileParser.ParseStream(stream, sourceName, out var isHla13ObjectModel);
            PlaceDiagnostics(document, sourceName);
            return new ParsedFile(document, isHla13ObjectModel);
        }

        /// <summary>Sets <see cref="FomDiagnostic.SourceFile"/> on each diagnostic the parse raised; null for a blank path.</summary>
        private static void PlaceDiagnostics(FomDocument document, string? sourceFile) {
            var diagnostics = document.Diagnostics;
            for (var i = 0; i < diagnostics.Count; i++) {
                diagnostics.Replace(i, diagnostics[i].WithSourceFile(sourceFile));
            }
        }
    }
}
