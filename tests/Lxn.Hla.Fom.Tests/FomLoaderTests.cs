using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// One call that loads a FOM the way applications need it: parse, merge, check completeness, and
/// report problems in the files as diagnostics rather than exceptions.
/// </summary>
/// <remarks>
/// The files under <c>TestData/Loader</c> describe one small harbour: an HLA 1.3 FED and OMT pair,
/// and three IEEE 1516-2010 modules. <c>harbour-cranes.xml</c> uses a datatype only the base module
/// defines; <c>harbour-tugs.xml</c> uses one that no module defines.
/// </remarks>
public sealed class FomLoaderTests {
    private const string Folder = "Loader";

    // ------------------------------------------------------------------ HLA 1.3

    [Fact]
    public void Load_StandaloneOmt_RootsNamesAtItsTopmostClassWithoutObjectRootOrMom() {
        var result = FomLoader.Load(TestFile("harbour.omt"));

        Assert.False(result.HasErrors);
        Assert.Equal(FomStandard.Hla13, result.Document.Standard);
        Assert.Equal(new[] { "Vessel", "Crane" }, result.Document.ObjectClasses.Select(c => c.QualifiedName));
        Assert.Equal(
            new[] { "Vessel", "Vessel.Tug", "Crane" },
            result.Document.AllObjectClasses().Select(c => c.QualifiedName));
        Assert.Equal("BerthRequest", Assert.Single(result.Document.InteractionClasses).QualifiedName);
        Assert.DoesNotContain(result.Document.AllObjectClasses(), c => c.Name == "ObjectRoot" || c.Name == "Manager");
        Assert.Equal("float", FindAttribute(result.Document, "Vessel", "Draught").DataType);
    }

    [Fact]
    public void Load_FedAlone_KeepsTheFedTreeUntyped() {
        var result = FomLoader.Load(TestFile("harbour.fed"));

        Assert.False(result.HasErrors);
        Assert.Equal(FomStandard.Hla13, result.Document.Standard);
        Assert.Equal("ObjectRoot", Assert.Single(result.Document.ObjectClasses).Name);
        Assert.Contains(result.Document.AllObjectClasses(), c => c.QualifiedName == "ObjectRoot.Vessel.Tug");
        Assert.All(result.Document.AllObjectClasses().SelectMany(c => c.Attributes), a => Assert.Null(a.DataType));
    }

    [Fact]
    public void Load_FedAndOmt_MergesTheOmtMeaningOntoTheFedStructure() {
        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour.omt"));

        Assert.False(result.HasErrors);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        var report = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.PairMerged);
        Assert.StartsWith("Merged the HLA 1.3 pair", report.Message, StringComparison.Ordinal);
        Assert.Contains("4 attribute(s)", report.Message, StringComparison.Ordinal);
        Assert.Contains("2 parameter(s)", report.Message, StringComparison.Ordinal);
        Assert.Equal("float", FindAttribute(result.Document, "ObjectRoot.Vessel", "Draught").DataType);
        Assert.Equal("long", FindAttribute(result.Document, "ObjectRoot.Crane", "LiftCapacity").DataType);
    }

    [Fact]
    public void Load_OmtBeforeFed_StillUsesTheFedAsTheSpine() {
        var result = FomLoader.Load(TestFile("harbour.omt"), TestFile("harbour.fed"));

        Assert.False(result.HasErrors);
        Assert.Equal("ObjectRoot", Assert.Single(result.Document.ObjectClasses).Name);
        Assert.Equal("float", FindAttribute(result.Document, "ObjectRoot.Vessel.Tug", "BollardPull").DataType);
    }

    [Fact]
    public void Load_TwoFedFiles_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour.fed"));

        Assert.True(result.HasErrors);
        Assert.Contains(Errors(result), message => message.IndexOf("one .fed", StringComparison.Ordinal) >= 0);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_TwoOmtFiles_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(TestFile("harbour.omt"), TestFile("harbour.omt"));

        Assert.True(result.HasErrors);
        Assert.Contains(Errors(result), message => message.IndexOf("one .omt", StringComparison.Ordinal) >= 0);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_FedAndOmt_CarriesBothFilesDiagnosticsThenTheMergeReport() {
        var fed = FomLoader.Load(TestFile("harbour.fed")).Diagnostics.Select(Describe).ToList();
        var omt = FomLoader.Load(TestFile("harbour.omt")).Diagnostics.Select(Describe).ToList();

        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour.omt"));

        Assert.Equal(fed.Concat(omt), result.Diagnostics.Take(fed.Count + omt.Count).Select(Describe));
        Assert.Equal(FomDiagnosticCodes.PairMerged, result.Diagnostics[result.Diagnostics.Count - 1].Code);
        Assert.Equal(fed.Count + omt.Count + 1, result.Diagnostics.Count);
    }

    [Fact]
    public void Load_OneFile_PlacesEachDiagnosticInItsFileWithoutAPrefix() {
        var result = FomLoader.Load(TestFile("harbour.omt"));

        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d => Assert.Equal(TestFile("harbour.omt"), d.SourceFile));
        Assert.All(result.Diagnostics, d => Assert.False(d.Message.StartsWith("harbour.omt: ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Load_Hla13_DoesNotJudgeCompleteness() {
        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour.omt"));

        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
    }

    // ------------------------------------------------------------- IEEE 1516-2010

    [Fact]
    public void Load_OneFdd_ParsesItAndReportsCompleteness() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"));

        Assert.False(result.HasErrors);
        Assert.Equal(FomStandard.Ieee1516_2010, result.Document.Standard);
        Assert.Equal("HarbourBase", result.Document.Identification.Name);
        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
    }

    [Fact]
    public void Load_ModuleWithoutItsBase_IsIncompleteButNotAnError() {
        var result = FomLoader.Load(TestFile("harbour-cranes.xml"));

        Assert.False(result.HasErrors);
        var missing = Assert.Single(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
        Assert.Equal("Metres", missing.Subject);
        Assert.Equal(DiagnosticSeverity.Warning, missing.Severity);
    }

    [Fact]
    public void Load_ModulesInDependencyOrder_MergesThemIntoOneCompleteDocument() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"), TestFile("harbour-cranes.xml"));

        Assert.False(result.HasErrors);
        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.ModuleMerge);
        Assert.Equal("HarbourCranes", result.Document.Identification.Name);
        Assert.Equal(
            new[] { "HLAobjectRoot", "HLAobjectRoot.Vessel", "HLAobjectRoot.Vessel.ContainerShip", "HLAobjectRoot.Crane" },
            result.Document.AllObjectClasses().Select(c => c.QualifiedName));
        Assert.Equal("Metres", FindAttribute(result.Document, "HLAobjectRoot.Vessel", "Draught").DataType);
        Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
    }

    [Fact]
    public void Load_ModuleUsingATypeNoModuleDefines_ReportsItAsMissing() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"), TestFile("harbour-tugs.xml"));

        Assert.False(result.HasErrors);
        var missing = Assert.Single(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
        Assert.Equal(FomDiagnosticCodes.DataTypeNotDefined, missing.Code);
        Assert.Equal("BollardPullTonnes", missing.Subject);
        Assert.Equal("HLAobjectRoot.Vessel.Tug.BollardPull", Assert.Single(missing.RelatedElements));
    }

    // ------------------------------------------------------------ failures in files

    [Fact]
    public void Load_Hla13AndIeee1516Together_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour-base.xml"));

        Assert.True(result.HasErrors);
        Assert.Contains(Errors(result), message => message.IndexOf("cannot be loaded together", StringComparison.Ordinal) >= 0);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_Hla13AndIeee1516Together_ReturnsAnEmptyDocumentWithEveryFilesDiagnostics() {
        var fedMessages = FomLoader.Load(TestFile("harbour.fed")).Diagnostics.Select(d => d.Message);

        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour-base.xml"));

        Assert.Equal(FomStandard.Unknown, result.Document.Standard);
        Assert.Empty(result.Document.ObjectClasses);
        Assert.All(fedMessages, message => Assert.Contains(result.Diagnostics, d => d.Message == message));
    }

    [Fact]
    public void Load_ModulesOfDifferentRevisions_MergesThemWithAWarning() {
        var result = FomLoader.Load(TestFile("harbour-pilots-2000.xml"), TestFile("harbour-base.xml"));

        var warning = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.MixedRevisions);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(new[] { TestFile("harbour-pilots-2000.xml"), TestFile("harbour-base.xml") }, warning.RelatedElements);
        Assert.Contains("different IEEE 1516 revisions", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_ConflictingModules_ReportsEachConflictAsAWarning() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"), TestFile("harbour-callsign-ascii.xml"));

        var conflict = Assert.Single(result.Diagnostics, d => d.Category == FomDiagnosticCategory.ModuleMerge);
        Assert.Equal(FomDiagnosticCodes.ModuleMergeConflict, conflict.Code);
        Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void Load_ModulesOfOneRevision_GiveNoRevisionWarning() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"), TestFile("harbour-cranes.xml"));

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.MixedRevisions);
    }

    [Fact]
    public void Load_SeveralFilesOneWithAnIllegalPathCharacter_ReportsAnErrorInsteadOfThrowing() {
        // .NET Framework's Path.GetFileName throws for '|'; the loader must still report, not throw.
        var result = FomLoader.Load(TestFile("harbour-base.xml"), "bad|name.xml");

        Assert.True(result.HasErrors);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_SeveralUnreadableFiles_ReportsEveryOne() {
        var first = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-missing-a.xml");
        var second = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-missing-b.xml");

        var result = FomLoader.Load(first, second);

        var errors = Errors(result).ToList();
        Assert.Contains(errors, message => message.IndexOf("missing-a", StringComparison.Ordinal) >= 0);
        Assert.Contains(errors, message => message.IndexOf("missing-b", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void Load_MissingFile_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(MissingFile());

        Assert.True(result.HasErrors);
        Assert.Equal(FomStandard.Unknown, result.Document.Standard);
        Assert.Contains(result.Diagnostics, d => d.Code == FomDiagnosticCodes.FileNotFound);
    }

    [Fact]
    public void Load_MissingModuleAmongGoodOnes_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"), MissingFile());

        Assert.True(result.HasErrors);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_FileFollowingNoStandard_ReportsAnErrorInsteadOfThrowing() {
        var result = FomLoader.Load(TestFile("not-a-fom.txt"));

        Assert.True(result.HasErrors);
        Assert.Equal(FomStandard.Unknown, result.Document.Standard);
    }

    [Fact]
    public void Load_FileFollowingNoStandardBeforeAnotherFile_KeepsEachFilesDiagnosticsInInputOrder() {
        var undetectable = TestFile("not-a-fom.txt");
        var omt = TestFile("harbour.omt");

        var result = FomLoader.Load(undetectable, omt);

        var fromFiles = result.Diagnostics.Select(d => d.SourceFile).ToList();
        Assert.Contains(undetectable, fromFiles);
        Assert.Contains(omt, fromFiles);
        Assert.True(fromFiles.LastIndexOf(undetectable) < fromFiles.IndexOf(omt));
        Assert.All(fromFiles, sourceFile => Assert.True(sourceFile == undetectable || sourceFile == omt));
    }

    [Fact]
    public void Diagnostics_AreTheDocumentDiagnostics() {
        var result = FomLoader.Load(TestFile("harbour.fed"), TestFile("harbour-base.xml"));

        Assert.Same(result.Document.Diagnostics, result.Diagnostics);
    }

    // -------------------------------------------------------------------- IsEmpty

    [Fact]
    public void IsEmpty_GoodLoad_IsFalse() {
        var result = FomLoader.Load(TestFile("harbour-base.xml"));

        Assert.False(result.IsEmpty);
        Assert.Equal(result.Document.IsEmpty, result.IsEmpty);
    }

    [Fact]
    public void IsEmpty_MissingFile_IsTrue() {
        var result = FomLoader.Load(MissingFile());

        Assert.True(result.IsEmpty);
        Assert.Equal(result.Document.IsEmpty, result.IsEmpty);
    }

    // ------------------------------------------------------------- SupportedFormats

    [Fact]
    public void SupportedFormats_ListsOneFormatPerStandardAndFileKindInAFixedOrder() {
        var formats = FomLoader.SupportedFormats;

        Assert.Equal(
            new[] { FomStandard.Hla13, FomStandard.Hla13, FomStandard.Ieee1516_2000, FomStandard.Ieee1516_2010, FomStandard.Ieee1516_2025 },
            formats.Select(f => f.Standard));
        Assert.Equal(new[] { ".fed" }, formats[0].Extensions);
        Assert.Equal(new[] { ".omt", ".omd" }, formats[1].Extensions);
        Assert.All(formats.Skip(2), f => Assert.Equal(new[] { ".xml", ".fdd" }, f.Extensions));
    }

    [Fact]
    public void SupportedFormats_IsTheSameReadOnlyListEachTime() {
        var formats = FomLoader.SupportedFormats;

        Assert.Same(formats, FomLoader.SupportedFormats);
        Assert.Throws<NotSupportedException>(() => ((IList<FomFileFormat>)formats).Add(formats[0]));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)formats[0].Extensions).Add(".txt"));
    }

    [Theory]
    [InlineData(".omt")]
    [InlineData("omt")]
    [InlineData("*.omt")]
    [InlineData(".OMT")]
    [InlineData(" .omd ")]
    public void HasExtension_AcceptsTheExtensionWithOrWithoutTheDotAndInAnyCase(string extension) {
        Assert.True(FomLoader.SupportedFormats[1].HasExtension(extension));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("*")]
    [InlineData(".fed")]
    [InlineData(".omtx")]
    public void HasExtension_RejectsBlankAndForeignExtensions(string? extension) {
        Assert.False(FomLoader.SupportedFormats[1].HasExtension(extension));
    }

    // --------------------------------------------------------------- DetectStandard

    [Theory]
    [InlineData("harbour.fed", FomStandard.Hla13)]
    [InlineData("harbour.omt", FomStandard.Hla13)]
    [InlineData("harbour-pilots-2000.xml", FomStandard.Ieee1516_2000)]
    [InlineData("harbour-base.xml", FomStandard.Ieee1516_2010)]
    [InlineData("not-a-fom.txt", FomStandard.Unknown)]
    public void DetectStandard_ReadsTheStandardFromTheFile(string fileName, FomStandard expected) {
        Assert.Equal(expected, FomLoader.DetectStandard(TestFile(fileName)));
    }

    [Fact]
    public void DetectStandard_Ieee1516_2025Namespace_IsDetected() {
        var path = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-detect-2025-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, "<?xml version=\"1.0\"?><objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2025\"/>");
        try {
            Assert.Equal(FomStandard.Ieee1516_2025, FomLoader.DetectStandard(path));
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad|name.xml")]
    public void DetectStandard_UnusablePath_IsUnknownRatherThanAnException(string path) {
        Assert.Equal(FomStandard.Unknown, FomLoader.DetectStandard(path));
    }

    [Fact]
    public void DetectStandard_NullPath_ThrowsArgumentNullException() {
        var exception = Assert.Throws<ArgumentNullException>(() => FomLoader.DetectStandard(null!));

        Assert.Equal("filePath", exception.ParamName);
    }

    [Fact]
    public void DetectStandard_MissingFile_IsUnknownRatherThanAnException() {
        Assert.Equal(FomStandard.Unknown, FomLoader.DetectStandard(MissingFile()));
    }

    // ------------------------------------------------------------------- arguments

    [Fact]
    public void Load_NullArray_ThrowsArgumentNullException() {
        var exception = Assert.Throws<ArgumentNullException>(() => FomLoader.Load((string[])null!));

        Assert.Equal("filePaths", exception.ParamName);
    }

    [Fact]
    public void Load_NoFiles_ThrowsArgumentException() {
        var exception = Assert.Throws<ArgumentException>(() => FomLoader.Load());

        Assert.Equal("filePaths", exception.ParamName);
    }

    [Fact]
    public void Load_ArrayContainingNull_ThrowsArgumentException() {
        var exception = Assert.Throws<ArgumentException>(() => FomLoader.Load(TestFile("harbour-base.xml"), null!));

        Assert.Equal("filePaths", exception.ParamName);
    }

    [Fact]
    public void Load_ReadOnlyList_LoadsTheFilesInOrder() {
        var result = FomLoader.Load(new List<string> { TestFile("harbour-base.xml"), TestFile("harbour-cranes.xml") });

        Assert.False(result.HasErrors);
        Assert.Equal("HarbourCranes", result.Document.Identification.Name);
    }

    [Fact]
    public void Load_NullReadOnlyList_ThrowsArgumentNullException() {
        var exception = Assert.Throws<ArgumentNullException>(() => FomLoader.Load((IReadOnlyList<string>)null!));

        Assert.Equal("filePaths", exception.ParamName);
    }

    [Fact]
    public void Load_EmptyReadOnlyList_ThrowsArgumentException() {
        var exception = Assert.Throws<ArgumentException>(() => FomLoader.Load(new List<string>()));

        Assert.Equal("filePaths", exception.ParamName);
    }

    // ---------------------------------------------------------------------- helpers

    private static string TestFile(string name) => TestFiles.Path(Folder, name);

    /// <summary>A path in the test data folder that no file occupies.</summary>
    private static string MissingFile() =>
        Path.Combine(Path.GetDirectoryName(TestFile("harbour.fed"))!, "no-such-module.xml");

    /// <summary>What identifies a diagnostic across two loads of the same file.</summary>
    private static (string? SourceFile, string? Code, string Message) Describe(FomDiagnostic diagnostic) =>
        (diagnostic.SourceFile, diagnostic.Code, diagnostic.Message);

    private static IEnumerable<string> Errors(FomLoadResult result) =>
        result.Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Message);

    private static FomAttribute FindAttribute(FomDocument document, string classQualifiedName, string attributeName) {
        var owner = Assert.Single(document.AllObjectClasses(), c => c.QualifiedName == classQualifiedName);
        return Assert.Single(owner.Attributes, a => a.Name == attributeName);
    }
}
