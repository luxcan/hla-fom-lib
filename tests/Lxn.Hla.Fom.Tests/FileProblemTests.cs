using System;
using System.IO;
using System.Security;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// A file that cannot be read gets one code per cause, a message that names the file, and keeps its
/// path on the document, so apps can tell a missing file from a locked one without reading the text.
/// </summary>
public sealed class FileProblemTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-file-problems-" + Guid.NewGuid().ToString("N"));

    public FileProblemTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    // ------------------------------------------------------------ through the loader

    [Fact]
    public void Load_MissingFile_IsFileNotFoundNamingTheFileAndKeepsThePath() {
        var path = Path.Combine(_directory, "tugs.xml");

        var result = FomLoader.Load(path);

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(FomDiagnosticCodes.FileNotFound, error.Code);
        Assert.Equal(FomDiagnosticCategory.Reading, error.Category);
        Assert.Equal($"The file 'tugs.xml' does not exist: {path}", error.Message);
        Assert.Equal(path, error.SourceFile);
        Assert.Equal(path, result.Document.SourcePath);
    }

    [Fact]
    public void Load_FileInAMissingFolder_IsFileNotFound() {
        var path = Path.Combine(_directory, "no-such-folder", "tugs.xml");

        var result = FomLoader.Load(path);

        Assert.Equal(FomDiagnosticCodes.FileNotFound, Assert.Single(result.Diagnostics).Code);
        Assert.Equal(path, result.Document.SourcePath);
    }

    /// <summary>Another program holding the file open without sharing it, as an editor or a spreadsheet may.</summary>
    [Fact]
    public void Load_FileOpenWithoutSharing_IsFileInUse() {
        var path = Path.Combine(_directory, "tugs.fed");
        File.WriteAllText(path, "(FED (Federation Harbour) (FEDversion v1.3))");
        using var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = FomLoader.Load(path);

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(FomDiagnosticCodes.FileInUse, error.Code);
        Assert.Contains("'tugs.fed' is open in another program", error.Message);
        Assert.Equal(path, result.Document.SourcePath);
    }

    [Fact]
    public void Load_FileThatIsNotAFom_KeepsItsPath() {
        var path = Path.Combine(_directory, "notes.txt");
        File.WriteAllText(path, "Shopping list: rope, buoys.");

        var result = FomLoader.Load(path);

        Assert.True(result.HasErrors);
        Assert.Equal(path, result.Document.SourcePath);
    }

    /// <summary>No single path describes several files that fail together.</summary>
    [Fact]
    public void Load_SeveralFilesThatFail_LeaveTheSourcePathNull() {
        var result = FomLoader.Load(Path.Combine(_directory, "a.xml"), Path.Combine(_directory, "b.xml"));

        Assert.Equal(2, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, d => Assert.Equal(FomDiagnosticCodes.FileNotFound, d.Code));
        Assert.Null(result.Document.SourcePath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Load_BlankPath_IsNoFilePath(string blank) {
        var result = FomLoader.Load(blank);

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(FomDiagnosticCodes.NoFilePath, error.Code);
        Assert.Equal("No file path was given.", error.Message);
        Assert.Null(result.Document.SourcePath);
    }

    // ------------------------------------------------------------ cause to code

    [Fact]
    public void From_AccessDenied_IsFileAccessDenied() {
        var diagnostic = FileReadFailure.From(new UnauthorizedAccessException("denied"), @"C:\foms\tugs.xml");

        Assert.Equal(FomDiagnosticCodes.FileAccessDenied, diagnostic.Code);
        Assert.Equal(@"No permission to read 'tugs.xml' (C:\foms\tugs.xml).", diagnostic.Message);
    }

    [Fact]
    public void From_SecurityException_IsFileAccessDenied() {
        Assert.Equal(FomDiagnosticCodes.FileAccessDenied, FileReadFailure.From(new SecurityException(), "tugs.xml").Code);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80070021))]
    public void From_SharingOrLockViolation_IsFileInUse(int hresult) {
        Assert.Equal(FomDiagnosticCodes.FileInUse, FileReadFailure.From(new IOException("busy", hresult), "tugs.xml").Code);
    }

    [Fact]
    public void From_OtherIoError_IsFileUnreadableWithTheSystemDetail() {
        var diagnostic = FileReadFailure.From(new IOException("The device is not ready."), @"C:\foms\tugs.xml");

        Assert.Equal(FomDiagnosticCodes.FileUnreadable, diagnostic.Code);
        Assert.Equal(@"'tugs.xml' could not be read (C:\foms\tugs.xml): The device is not ready.", diagnostic.Message);
    }

    [Fact]
    public void From_OutOfMemory_IsFileTooLarge() {
#pragma warning disable CA2201 // Only built to check the mapping; never thrown.
        var outOfMemory = new OutOfMemoryException();
#pragma warning restore CA2201

        Assert.Equal(FomDiagnosticCodes.FileTooLarge, FileReadFailure.From(outOfMemory, "huge.xml").Code);
    }

    [Fact]
    public void From_InvalidPath_IsFileUnreadable() {
        var diagnostic = FileReadFailure.From(new NotSupportedException(), "C:\\foms\\a:b.xml");

        Assert.Equal(FomDiagnosticCodes.FileUnreadable, diagnostic.Code);
        Assert.Contains("is not a valid file path", diagnostic.Message);
    }

    /// <summary>A stream's name is the whole "path", so it is not repeated in brackets.</summary>
    [Fact]
    public void From_NameWithoutAFolder_IsNotRepeated() {
        Assert.Equal("'broken.fed' could not be read: lost", FileReadFailure.From(new IOException("lost"), "broken.fed").Message);
    }

    [Fact]
    public void TooLarge_NamesTheFile() {
        var diagnostic = FileReadFailure.TooLarge(@"C:\foms\huge.xml");

        Assert.Equal(FomDiagnosticCodes.FileTooLarge, diagnostic.Code);
        Assert.Equal(@"'huge.xml' is too large to load (C:\foms\huge.xml).", diagnostic.Message);
    }

    [Fact]
    public void EveryFileProblemIsAReadingError() {
        foreach (var code in new[] {
                     FomDiagnosticCodes.FileNotFound, FomDiagnosticCodes.FileAccessDenied, FomDiagnosticCodes.FileInUse,
                     FomDiagnosticCodes.FileTooLarge, FomDiagnosticCodes.NoFilePath, FomDiagnosticCodes.FileUnreadable,
                 }) {
            Assert.Equal(FomDiagnosticCategory.Reading, FomDiagnosticCodes.CategoryOf(code));
        }
    }
}
