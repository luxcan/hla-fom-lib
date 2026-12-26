using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// One load, one diagnostics list: every issue from every stage is a <see cref="FomDiagnostic"/> with
/// a stable code, the category its code range implies, and its place (file, line, column, snippet)
/// or the elements involved.
/// </summary>
public sealed class DiagnosticsTests : IDisposable {
    private static readonly Regex CodeFormat = new("^FOM[1-8][0-9]{3}$", RegexOptions.CultureInvariant);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-diagnostics-" + Guid.NewGuid().ToString("N"));

    public DiagnosticsTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Every file under TestData, as a path relative to it.</summary>
    public static TheoryData<string> TestDataFiles() {
        var root = Path.Combine(AppContext.BaseDirectory, "TestData");
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal)) {
            data.Add(path.Substring(root.Length + 1));
        }

        return data;
    }

    /// <summary>File sets that exercise the merges and the loader's own checks.</summary>
    public static TheoryData<string[]> TestDataFileSets() => new() {
        new[] { "Loader/harbour.fed", "Loader/harbour.omt" },
        new[] { "Hla13Merge/harbour.fed", "Hla13Merge/harbour-drifted.omt" },
        new[] { "Loader/harbour.fed", "Loader/harbour.fed" },
        new[] { "Loader/harbour.fed", "Loader/harbour-base.xml" },
        new[] { "Loader/harbour-base.xml", "Loader/harbour-callsign-ascii.xml", "Loader/harbour-tugs.xml" },
        new[] { "Loader/harbour-pilots-2000.xml", "Loader/harbour-base.xml" },
        new[] { "Merging/harbour-tides.xml", "Merging/harbour-tides-feet.xml" },
        new[] { "Loader/harbour-base.xml", "Loader/not-a-fom.txt" },
    };

    // ---- codes and categories ------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(TestDataFiles))]
    public void EveryDiagnosticOfAFileHasACodeAndTheCategoryItsRangeImplies(string relativePath) {
        var result = FomLoader.Load(TestData(relativePath));

        AssertLibraryDiagnostics(result);
    }

    [Theory]
    [MemberData(nameof(TestDataFileSets))]
    public void EveryDiagnosticOfAFileSetHasACodeAndTheCategoryItsRangeImplies(string[] relativePaths) {
        var result = FomLoader.Load(relativePaths.Select(TestData).ToArray());

        AssertLibraryDiagnostics(result);
    }

    [Fact]
    public void EveryCodeIsUniqueAndInItsRange() {
        var codes = typeof(FomDiagnostic).Assembly
            .GetType("Lxn.Hla.Fom.Model.FomDiagnosticCodes", throwOnError: true)!
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        Assert.True(codes.Count >= 12, "Expected at least the twelve named codes.");
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, code => Assert.Matches(CodeFormat, code));
        Assert.All(codes, code => FomDiagnosticCodes.CategoryOf(code));
    }

    [Theory]
    [InlineData("FOM1001", FomDiagnosticCategory.Reading)]
    [InlineData("FOM2001", FomDiagnosticCategory.Content)]
    [InlineData("FOM3001", FomDiagnosticCategory.Content)]
    [InlineData("FOM4001", FomDiagnosticCategory.Hla13Merge)]
    [InlineData("FOM5001", FomDiagnosticCategory.ModuleMerge)]
    [InlineData("FOM6001", FomDiagnosticCategory.Loader)]
    [InlineData("FOM7002", FomDiagnosticCategory.Structure)]
    [InlineData("FOM8001", FomDiagnosticCategory.Completeness)]
    public void TheCodeRangeDecidesTheCategory(string code, FomDiagnosticCategory category) =>
        Assert.Equal(category, FomDiagnosticCodes.CategoryOf(code));

    [Theory]
    [InlineData("FOM9001")]
    [InlineData("FOM0001")]
    [InlineData("FOM100")]
    [InlineData("XYZ1001")]
    public void ACodeOutsideTheRangesHasNoCategory(string code) =>
        Assert.Throws<ArgumentException>(() => FomDiagnosticCodes.CategoryOf(code));

    [Fact]
    public void TheNamedCodesKeepTheirDocumentedValues() {
        Assert.Equal("FOM1001", FomDiagnosticCodes.FileNotFound);
        Assert.Equal("FOM1006", FomDiagnosticCodes.FileUnreadable);
        Assert.Equal("FOM1007", FomDiagnosticCodes.StandardNotDetected);
        Assert.Equal("FOM1010", FomDiagnosticCodes.EncodingFallback);
        Assert.Equal("FOM1013", FomDiagnosticCodes.MalformedXml);
        Assert.Equal("FOM1014", FomDiagnosticCodes.XmlRootMissing);
        Assert.Equal("FOM3001", FomDiagnosticCodes.MalformedSExpression);
        Assert.Equal("FOM4001", FomDiagnosticCodes.PairMismatch);
        Assert.Equal("FOM5001", FomDiagnosticCodes.ModuleMergeConflict);
        Assert.Equal("FOM5002", FomDiagnosticCodes.MixedRevisions);
        Assert.Equal("FOM6001", FomDiagnosticCodes.StandardsMixed);
        Assert.Equal("FOM6002", FomDiagnosticCodes.Hla13FileMix);
        Assert.Equal("FOM7002", FomDiagnosticCodes.ClassCycle);
        Assert.Equal("FOM8001", FomDiagnosticCodes.DataTypeNotDefined);
    }

    [Fact]
    public void TheCategoriesKeepTheirStoredValues() {
        Assert.Equal(
            new[] { "Reading", "Content", "Hla13Merge", "ModuleMerge", "Loader", "Structure", "Completeness" },
            Enum.GetNames(typeof(FomDiagnosticCategory)));
        Assert.Equal(
            new[] { 0, 1, 2, 3, 4, 5, 6 },
            Enum.GetValues(typeof(FomDiagnosticCategory)).Cast<FomDiagnosticCategory>().Select(category => (int)category));
    }

    // ---- one list per load ---------------------------------------------------------------------

    [Fact]
    public void AMultiFileLoadKeepsMessagesUnprefixedAndPlacesThemInTheirFiles() {
        var fed = Write("harbour.fed", File.ReadAllText(TestData("Loader/harbour.fed")).Replace("(FEDversion v1.3)", "(FEDversion)"));
        var omt = TestData("Loader/harbour.omt");

        var result = FomLoader.Load(fed, omt);

        var fromFiles = result.Diagnostics.Where(d => d.Category is FomDiagnosticCategory.Reading or FomDiagnosticCategory.Content).ToList();
        Assert.Contains(fromFiles, d => d.SourceFile == fed);
        Assert.Contains(fromFiles, d => d.SourceFile == omt);
        Assert.All(fromFiles, d => Assert.True(d.SourceFile == fed || d.SourceFile == omt));
        Assert.All(result.Diagnostics, d => Assert.False(
            d.Message.StartsWith("harbour.fed: ", StringComparison.Ordinal) || d.Message.StartsWith("harbour.omt: ", StringComparison.Ordinal),
            d.Message));
    }

    [Fact]
    public void AnHla13PairLoadListsEachFilesDiagnosticsInInputOrderThenTheMerges() {
        var fed = Write("harbour.fed", File.ReadAllText(TestData("Loader/harbour.fed")).Replace("(FEDversion v1.3)", "(FEDversion)"));
        var omt = TestData("Loader/harbour.omt");

        foreach (var order in new[] { new[] { omt, fed }, new[] { fed, omt } }) {
            var result = FomLoader.Load(order);

            var fromFiles = result.Diagnostics.TakeWhile(d => StageOf(d.Category) == 0).ToList();
            Assert.Contains(fromFiles, d => d.SourceFile == fed && d.Code == FomDiagnosticCodes.Hla13ValueMissing);
            Assert.Contains(fromFiles, d => d.SourceFile == omt && d.Code == FomDiagnosticCodes.OmtHeaderRecognised);
            Assert.Equal(fromFiles.OrderBy(d => Array.IndexOf(order, d.SourceFile)).ToList(), fromFiles);

            var fromMerge = result.Diagnostics.Skip(fromFiles.Count).ToList();
            Assert.Equal(FomDiagnosticCodes.PairMerged, fromMerge[0].Code);
            Assert.All(fromMerge, d => Assert.Equal(FomDiagnosticCategory.Hla13Merge, d.Category));
        }
    }

    [Fact]
    public void AModuleSetWithAConflictAndAMissingDatatypeGivesOneListInStageOrder() {
        var withWarning = Write("harbour-base-empty-identification.xml", File.ReadAllText(TestData("Loader/harbour-base.xml"))
            .Replace("<modelIdentification>", "<modelIdentification/><ignored>")
            .Replace("</modelIdentification>", "</ignored>"));
        var ascii = TestData("Loader/harbour-callsign-ascii.xml");
        var tugs = TestData("Loader/harbour-tugs.xml");

        var result = FomLoader.Load(withWarning, ascii, tugs);

        var diagnostics = result.Document.Diagnostics;
        var fileWarning = Assert.Single(diagnostics, d => d.Code == FomDiagnosticCodes.XmlElementEmpty);
        var conflict = Assert.Single(diagnostics, d => d.Category == FomDiagnosticCategory.ModuleMerge);
        var missing = Assert.Single(diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);

        Assert.Equal(withWarning, fileWarning.SourceFile);

        Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
        Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, conflict.Code);
        Assert.Equal("HLAobjectRoot.Vessel.CallSign", conflict.Subject);
        Assert.Equal(new[] { withWarning, ascii }, conflict.RelatedElements);
        Assert.Null(conflict.SourceFile);

        Assert.Equal(DiagnosticSeverity.Warning, missing.Severity);
        Assert.Equal(FomDiagnosticCodes.DataTypeNotDefined, missing.Code);
        Assert.Equal("BollardPullTonnes", missing.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.Vessel.Tug.BollardPull" }, missing.RelatedElements);

        Assert.True(diagnostics.IndexOf(fileWarning) < diagnostics.IndexOf(conflict));
        Assert.True(diagnostics.IndexOf(conflict) < diagnostics.IndexOf(missing));
        Assert.Equal(diagnostics.OrderBy(d => StageOf(d.Category)).ToList(), diagnostics);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void MissingDatatypesAreCompletenessWarningsThatLeaveHasErrorsFalse() {
        var result = FomLoader.Load(TestData("Loader/harbour-cranes.xml"));

        var missing = Assert.Single(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
        Assert.Equal(DiagnosticSeverity.Warning, missing.Severity);
        Assert.Equal("Metres", missing.Subject);
        Assert.False(result.HasErrors);
    }

    [Theory]
    [InlineData("Loader/harbour.fed")]
    [InlineData("Loader/harbour.omt")]
    [InlineData("Hla13Merge/harbour-drifted.omt")]
    public void AnHla13LoadHasNoCompletenessDiagnostics(string relativePath) =>
        Assert.DoesNotContain(FomLoader.Load(TestData(relativePath)).Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);

    [Fact]
    public void AnHla13PairLoadHasNoCompletenessDiagnostics() =>
        Assert.DoesNotContain(
            FomLoader.Load(TestData("Hla13Merge/harbour.fed"), TestData("Hla13Merge/harbour-drifted.omt")).Diagnostics,
            d => d.Category == FomDiagnosticCategory.Completeness);

    [Theory]
    [MemberData(nameof(TestDataFileSets))]
    public void EveryModuleConflictOfALoadIsAWarningFom5001(string[] relativePaths) {
        var result = FomLoader.Load(relativePaths.Select(TestData).ToArray());

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.StrictMergeViolation);
        Assert.All(
            result.Diagnostics.Where(d => d.Category == FomDiagnosticCategory.ModuleMerge && d.Code != FomDiagnosticCodes.MixedRevisions),
            d => {
                Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, d.Code);
                Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
            });
    }

    [Fact]
    public void LoaderErrorsBelongToNoFile() {
        var result = FomLoader.Load(TestData("Loader/harbour.fed"), TestData("Loader/harbour-base.xml"));

        var error = Assert.Single(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Loader);
        Assert.Equal(FomDiagnosticCodes.StandardsMixed, error.Code);
        Assert.Null(error.SourceFile);
        Assert.Null(error.Snippet);
        Assert.Same(error, result.Diagnostics[result.Diagnostics.Count - 1]);
    }

    [Fact]
    public void AFileFollowingNoStandardIsReportedInThatFile() {
        var path = TestData("Loader/not-a-fom.txt");

        var result = FomLoader.Load(path);

        var assumed = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.StandardAssumed);
        Assert.Equal(DiagnosticSeverity.Warning, assumed.Severity);
        Assert.Equal(FomDiagnosticCategory.Reading, assumed.Category);
        Assert.True(result.HasErrors);
        Assert.All(result.Diagnostics, d => Assert.Equal(path, d.SourceFile));
    }

    // ---- places and snippets -------------------------------------------------------------------

    [Fact]
    public void AnOmtPointerWarningIsPlacedAtThePointerClauseNotTheClass() {
        var path = TestData("Omt/dangling-super.omt");

        var result = FomLoader.Load(path);

        // The class opens on line 8; its (SuperClass 7) clause is on line 12.
        var dangling = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtParentNotFound);
        Assert.Equal(12, dangling.Line);
        Assert.Equal(5, dangling.Column);
        Assert.Equal(path, dangling.SourceFile);

        var snippet = dangling.Snippet!;
        Assert.Equal(10, snippet.FirstLineNumber);
        Assert.Equal(5, snippet.Lines.Count);
        Assert.Equal("    (SuperClass 7))", snippet.Lines[2]);
        Assert.Equal(12, snippet.MarkLine);
        Assert.Equal(5, snippet.MarkColumn);
        Assert.Equal("(SuperClass".Length, snippet.MarkLength);

        // (Interaction (ID 1) … (SuperInteraction 1)) points at itself, on line 17.
        var self = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtParentIsSelf);
        Assert.Equal(17, self.Line);
        Assert.Equal(5, self.Column);
    }

    [Fact]
    public void AnOmtWarningRaisedInRecoveryModeIsPlacedInTheFile() {
        var path = Write("broken-header.omt", string.Join("\r\n",
            "(DIF HLA-OMT v1.3 (TYPE Single))",
            "(ObjectModel",
            "  (Name \"Broken)",
            "  (Class",
            "    (ID 1)",
            "    (Name \"Vessel\")",
            "    (PSCapabilities PS))",
            "  (Class",
            "    (ID 2)",
            "    (Name \"Tug\")",
            "    (PSCapabilities PS)",
            "      (SuperClass 9))",
            "  (Class (ID 3) (Name \"Barge\") (PSCapabilities PS) (SuperClass 8)))"));

        var result = FomLoader.Load(path);

        // The unterminated (Name "Broken) forces recovery: each (Class …) block is read on its own.
        Assert.Contains(result.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtRecoveryUsed);
        var dangling = result.Diagnostics.Where(d => d.Code == FomDiagnosticCodes.OmtParentNotFound).ToList();
        Assert.Equal(2, dangling.Count);

        // A clause on a later line of its block: the block's own line numbering is the file's.
        Assert.Equal(12, dangling[0].Line);
        Assert.Equal(7, dangling[0].Column);
        Assert.Equal(path, dangling[0].SourceFile);
        var snippet = dangling[0].Snippet!;
        Assert.Equal(12, snippet.MarkLine);
        Assert.Equal(7, snippet.MarkColumn);
        Assert.Equal("      (SuperClass 9))", snippet.Lines[snippet.MarkLine - snippet.FirstLineNumber]);

        // A clause on the block's first line: its column counts from the start of the file's line.
        const string bargeLine = "  (Class (ID 3) (Name \"Barge\") (PSCapabilities PS) (SuperClass 8)))";
        var bargeColumn = bargeLine.IndexOf("(SuperClass", StringComparison.Ordinal) + 1;
        Assert.Equal(13, dangling[1].Line);
        Assert.Equal(bargeColumn, dangling[1].Column);
        Assert.Equal(13, dangling[1].Snippet!.MarkLine);
        Assert.Equal(bargeColumn, dangling[1].Snippet!.MarkColumn);
    }

    [Fact]
    public void AFedWarningIsPlacedAtTheOffendingClauseWithItsColumn() {
        var path = Write("short.fed", string.Join("\n",
            "(FED",
            "  (Federation Harbour)",
            "  (FEDversion v1.3)",
            "  (objects",
            "    (class ObjectRoot",
            "      (attribute privilegeToDelete reliable timestamp)",
            "      (class Vessel",
            "        (attribute Draught reliable))))",
            "  (interactions",
            "    (class InteractionRoot reliable timestamp)))"));

        var result = FomLoader.Load(path);

        var warning = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.Hla13TokenCount);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(FomDiagnosticCategory.Content, warning.Category);
        Assert.Equal(8, warning.Line);
        Assert.Equal(9, warning.Column);
        var snippet = warning.Snippet!;
        Assert.Equal(6, snippet.FirstLineNumber);
        Assert.Equal(5, snippet.Lines.Count);
        Assert.Equal("        (attribute Draught reliable))))", snippet.Lines[snippet.MarkLine - snippet.FirstLineNumber]);
        Assert.Equal("(attribute".Length, snippet.MarkLength);
    }

    [Fact]
    public void MalformedXmlIsAReadingErrorWithItsLineColumnAndSnippet() {
        var path = Write("broken.xml", string.Join("\r\n",
            "<?xml version=\"1.0\"?>",
            "<objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\">",
            "  <objects>",
            "    <objectClass>",
            "  </objects>",
            "</objectModel>"));

        var result = FomLoader.Load(path);

        var error = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.MalformedXml);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCategory.Reading, error.Category);
        Assert.Equal(5, error.Line);
        Assert.NotNull(error.Column);
        Assert.Equal(path, error.SourceFile);
        var snippet = error.Snippet!;
        Assert.Equal(3, snippet.FirstLineNumber);
        Assert.Equal(new[] { "  <objects>", "    <objectClass>", "  </objects>", "</objectModel>" }, snippet.Lines);
        Assert.Equal(5, snippet.MarkLine);
    }

    [Fact]
    public void AnXmlWarningIsPlacedAtTheOpeningAngleBracketOfItsElement() {
        var path = Write("empty-identification.xml", string.Join("\n",
            "<?xml version=\"1.0\"?>",
            "<objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\">",
            "   <modelIdentification/>",
            "</objectModel>"));

        var warning = Assert.Single(FomLoader.Load(path).Diagnostics, d => d.Code == FomDiagnosticCodes.XmlElementEmpty);

        Assert.Equal(3, warning.Line);
        Assert.Equal(4, warning.Column);
        Assert.Equal(1, warning.Snippet!.FirstLineNumber);
        Assert.Equal("<modelIdentification".Length, warning.Snippet.MarkLength);
    }

    [Fact]
    public void InfoDiagnosticsCarryNoSnippet() {
        var result = FomLoader.Load(TestData("Loader/harbour.omt"));

        var info = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.OmtHeaderRecognised);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Equal(1, info.Line);
        Assert.Null(info.Snippet);
    }

    [Fact]
    public void SnippetLinesAreCutTo160CharactersAndAMarkBeyondTheCutGetsNone() {
        var longValue = new string('x', 300);
        var path = Write("long.fed", string.Join("\n",
            "(FED",
            "  (Federation Harbour)",
            "  (objects",
            "    (class ObjectRoot (attribute Draught reliable) (attribute Beam reliable) " + longValue + "))",
            "  (interactions",
            "    (class InteractionRoot reliable timestamp)",
            "    " + longValue + " (class Late)))"));

        var result = FomLoader.Load(path);

        var shortAttribute = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.Hla13TokenCount && d.Message.IndexOf("Draught", StringComparison.Ordinal) >= 0);
        var snippet = shortAttribute.Snippet!;
        Assert.All(snippet.Lines, line => Assert.True(line.Length <= 160));
        Assert.Equal(160, snippet.Lines[snippet.MarkLine - snippet.FirstLineNumber].Length);

        var late = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.Hla13TokenCount && d.Message.IndexOf("Late", StringComparison.Ordinal) >= 0);
        Assert.True(late.Column > 160);
        Assert.Null(late.Snippet);
    }

    [Fact]
    public void MergeAndCompletenessDiagnosticsCarryNoSnippetOrLine() {
        var result = FomLoader.Load(
            TestData("Loader/harbour-base.xml"), TestData("Loader/harbour-callsign-ascii.xml"), TestData("Loader/harbour-tugs.xml"));

        Assert.All(
            result.Diagnostics.Where(d => d.Category is FomDiagnosticCategory.ModuleMerge or FomDiagnosticCategory.Completeness),
            d => {
                Assert.Null(d.Snippet);
                Assert.Null(d.Line);
                Assert.Null(d.SourceFile);
            });
    }

    // ---- FomDiagnostic -------------------------------------------------------------------------

    [Fact]
    public void TheConstructorKeepsEveryValueAndCopiesTheRelatedElements() {
        var related = new List<string> { "a.xml", "b.xml" };
        var snippet = new DiagnosticSnippet(3, new[] { "x", "yy" }, 4, 1, 2);

        var diagnostic = new FomDiagnostic(
            DiagnosticSeverity.Warning,
            FomDiagnosticCategory.ModuleMerge,
            "message",
            code: "APP01",
            line: 4,
            column: 1,
            path: "objects",
            sourceFile: "a.xml",
            snippet: snippet,
            subject: "HLAobjectRoot.Vessel",
            relatedElements: related);
        related.Add("c.xml");

        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(FomDiagnosticCategory.ModuleMerge, diagnostic.Category);
        Assert.Equal("message", diagnostic.Message);
        Assert.Equal("APP01", diagnostic.Code);
        Assert.Equal(4, diagnostic.Line);
        Assert.Equal(1, diagnostic.Column);
        Assert.Equal("objects", diagnostic.Path);
        Assert.Equal("a.xml", diagnostic.SourceFile);
        Assert.Same(snippet, diagnostic.Snippet);
        Assert.Equal("HLAobjectRoot.Vessel", diagnostic.Subject);
        Assert.Equal(new[] { "a.xml", "b.xml" }, diagnostic.RelatedElements);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)diagnostic.RelatedElements).Add("d.xml"));
    }

    [Fact]
    public void TheConstructorDefaultsToNoPlaceAndNoRelatedElements() {
        var diagnostic = new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, "note");

        Assert.Null(diagnostic.Code);
        Assert.Null(diagnostic.Line);
        Assert.Null(diagnostic.Column);
        Assert.Null(diagnostic.Path);
        Assert.Null(diagnostic.SourceFile);
        Assert.Null(diagnostic.Snippet);
        Assert.Null(diagnostic.Subject);
        Assert.Empty(diagnostic.RelatedElements);
    }

    [Fact]
    public void TheConstructorRejectsInvalidArguments() {
        Assert.Equal("message", Assert.Throws<ArgumentNullException>(
            () => new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, null!)).ParamName);
        Assert.Equal("severity", Assert.Throws<ArgumentOutOfRangeException>(
            () => new FomDiagnostic((DiagnosticSeverity)7, FomDiagnosticCategory.Reading, "m")).ParamName);
        Assert.Equal("category", Assert.Throws<ArgumentOutOfRangeException>(
            () => new FomDiagnostic(DiagnosticSeverity.Info, (FomDiagnosticCategory)7, "m")).ParamName);
        Assert.Equal("line", Assert.Throws<ArgumentOutOfRangeException>(
            () => new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, "m", line: 0)).ParamName);
        Assert.Equal("column", Assert.Throws<ArgumentOutOfRangeException>(
            () => new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, "m", column: -1)).ParamName);
        Assert.Equal("relatedElements", Assert.Throws<ArgumentException>(
            () => new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, "m", relatedElements: new[] { "a", null! })).ParamName);
    }

    [Fact]
    public void ToStringNamesTheFilePlaceSeverityAndCode() {
        var placed = new FomDiagnostic(
            DiagnosticSeverity.Error, FomDiagnosticCategory.Content, "Bad.", "FOM2001", line: 12, column: 5,
            sourceFile: Path.Combine("modules", "rpr.xml"));
        var bare = new FomDiagnostic(DiagnosticSeverity.Warning, FomDiagnosticCategory.Loader, "Mixed.");

        Assert.Equal("rpr.xml(12,5): Error FOM2001: Bad.", placed.ToString());
        Assert.Equal("Warning: Mixed.", bare.ToString());
    }

    // ---- DiagnosticSnippet ---------------------------------------------------------------------

    [Fact]
    public void ASnippetCopiesItsLines() {
        var lines = new List<string> { "first", "second" };

        var snippet = new DiagnosticSnippet(10, lines, 11, 3, 4);
        lines[0] = "changed";

        Assert.Equal(new[] { "first", "second" }, snippet.Lines);
        Assert.Equal(10, snippet.FirstLineNumber);
        Assert.Equal(11, snippet.MarkLine);
        Assert.Equal(3, snippet.MarkColumn);
        Assert.Equal(4, snippet.MarkLength);
    }

    [Fact]
    public void ASnippetMayMarkThePositionJustPastTheEndOfItsLine() =>
        Assert.Equal(6, new DiagnosticSnippet(1, new[] { "short" }, 1, 6, 1).MarkColumn);

    [Fact]
    public void ASnippetRejectsAMarkOutsideItsLines() {
        var lines = new[] { "abc", "defg" };

        Assert.Throws<ArgumentNullException>(() => new DiagnosticSnippet(1, null!, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => new DiagnosticSnippet(1, Array.Empty<string>(), 1, 1, 1));
        Assert.Throws<ArgumentException>(() => new DiagnosticSnippet(1, new[] { "a", null! }, 1, 1, 1));
        Assert.Equal("firstLineNumber", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(0, lines, 1, 1, 1)).ParamName);
        Assert.Equal("markLine", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 4, 1, 1)).ParamName);
        Assert.Equal("markLine", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 7, 1, 1)).ParamName);
        Assert.Equal("markColumn", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 5, 0, 1)).ParamName);
        Assert.Equal("markColumn", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 5, 5, 1)).ParamName);
        Assert.Equal("markLength", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 5, 1, 0)).ParamName);
        Assert.Equal("markLength", Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticSnippet(5, lines, 6, 2, 5)).ParamName);
    }

    // ---- helpers -------------------------------------------------------------------------------

    private static void AssertLibraryDiagnostics(FomLoadResult result) {
        Assert.All(result.Diagnostics, d => {
            Assert.NotNull(d.Code);
            Assert.Matches(CodeFormat, d.Code);
            Assert.Equal(FomDiagnosticCodes.CategoryOf(d.Code!), d.Category);
            if (d.Snippet is not null) {
                Assert.NotEqual(DiagnosticSeverity.Info, d.Severity);
                Assert.Equal(d.Line, d.Snippet.MarkLine);
            }
        });
        Assert.Equal(result.Diagnostics.OrderBy(d => StageOf(d.Category)).ToList(), result.Diagnostics);
    }

    /// <summary>The position of a category's stage in the one list.</summary>
    private static int StageOf(FomDiagnosticCategory category) => category switch {
        FomDiagnosticCategory.Reading or FomDiagnosticCategory.Content => 0,
        FomDiagnosticCategory.Hla13Merge or FomDiagnosticCategory.ModuleMerge => 1,
        FomDiagnosticCategory.Loader => 2,
        FomDiagnosticCategory.Completeness => 3,
        _ => 4,
    };

    private static string TestData(string relativePath) =>
        TestFiles.Path(relativePath.Split('/', '\\'));

    private string Write(string fileName, string content) {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, content);
        return path;
    }
}
