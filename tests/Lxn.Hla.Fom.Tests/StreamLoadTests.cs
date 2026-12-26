using System;
using System.IO;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary><see cref="FomLoader.Load(Stream, string)"/>: one file read from a stream exactly as from disk.</summary>
public sealed class StreamLoadTests {
    private const string Folder = "Loader";

    [Fact]
    public void Load_StreamOfAFed_GivesTheSameDocumentAsThePath() {
        var path = TestFiles.Path(Folder, "harbour.fed");
        var fromPath = FomLoader.Load(path).Document;

        using var stream = File.OpenRead(path);
        var fromStream = FomLoader.Load(stream, "harbour.fed").Document;

        Assert.Equal(fromPath.Standard, fromStream.Standard);
        Assert.Equal(
            fromPath.AllObjectClasses().Select(c => c.QualifiedName),
            fromStream.AllObjectClasses().Select(c => c.QualifiedName));
        Assert.Equal(fromPath.AttributeCount, fromStream.AttributeCount);
        Assert.Equal(
            fromPath.Diagnostics.Select(d => (d.Code, d.Severity, d.Message)),
            fromStream.Diagnostics.Select(d => (d.Code, d.Severity, d.Message)));
    }

    [Fact]
    public void Load_Stream_UsesTheSourceNameAsThePathOfTheDocumentAndItsDiagnostics() {
        using var stream = Utf8Stream("<?xml version=\"1.0\"?><objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\"><objects><objectClass/></objects></objectModel>");

        var result = FomLoader.Load(stream, "generated.xml");

        Assert.Equal("generated.xml", result.Document.SourcePath);
        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d => Assert.Equal("generated.xml", d.SourceFile));
    }

    [Fact]
    public void Load_StreamWithAmbiguousContent_ConsultsTheSourceNameExtension() {
        using var stream = Utf8Stream("(objects (class ObjectRoot (class Barge)))");

        var result = FomLoader.Load(stream, "barges.fed");

        Assert.Equal(FomStandard.Hla13, result.Document.Standard);
        Assert.Contains(result.Document.AllObjectClasses(), c => c.Name == "Barge");
    }

    [Fact]
    public void Load_Stream_ReadsFromTheCurrentPositionAndLeavesTheStreamOpen() {
        var fed = File.ReadAllBytes(TestFiles.Path(Folder, "harbour.fed"));
        var junk = Encoding.ASCII.GetBytes("not part of the file");
        using var stream = new MemoryStream(junk.Concat(fed).ToArray());
        stream.Position = junk.Length;

        var result = FomLoader.Load(stream, "harbour.fed");

        Assert.False(result.HasErrors);
        Assert.Equal(FomStandard.Hla13, result.Document.Standard);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void Load_StreamOfUndeclaredLatin1Xml_IsReadAsLatin1LikeAFile() {
        var path = TestFiles.Path("FileReading", "locks-undeclared-latin1.xml");
        using var stream = File.OpenRead(path);

        var result = FomLoader.Load(stream, "locks.xml");

        Assert.False(result.HasErrors);
        Assert.Contains(result.Diagnostics, d => d.Code == FomDiagnosticCodes.EncodingFallback);
    }

    [Theory]
    [InlineData(nameof(IOException))]
    [InlineData(nameof(InvalidDataException))]
    [InlineData(nameof(TimeoutException))]
    public void Load_StreamThatFailsWhileReading_GivesAnUnreadableError(string failure) {
        using var stream = new FailingStream(failure switch {
            nameof(IOException) => new IOException("The connection was lost."),
            nameof(InvalidDataException) => new InvalidDataException("The compressed data is corrupt."),
            _ => new TimeoutException("The other end did not answer."),
        });

        var result = FomLoader.Load(stream, "broken.fed");

        var error = Assert.Single(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.FileUnreadable, error.Code);
        Assert.Equal("broken.fed", error.SourceFile);
        Assert.Contains("broken.fed", error.Message);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Load_NullStreamOrName_Throws() {
        using var stream = Utf8Stream("(FED)");

        Assert.Throws<ArgumentNullException>("stream", () => FomLoader.Load((Stream)null!, "x.fed"));
        Assert.Throws<ArgumentNullException>("sourceName", () => FomLoader.Load(stream, null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Load_BlankSourceName_Throws(string blank) {
        using var stream = Utf8Stream("(FED)");

        Assert.Throws<ArgumentException>("sourceName", () => FomLoader.Load(stream, blank));
    }

    [Fact]
    public void Load_StreamThatCannotBeRead_Throws() {
        var stream = Utf8Stream("(FED)");
        stream.Dispose();

        Assert.Throws<ArgumentException>("stream", () => FomLoader.Load(stream, "x.fed"));
    }

    private static MemoryStream Utf8Stream(string text) => new(new UTF8Encoding(false).GetBytes(text));

    /// <summary>A readable stream whose every read fails, as a broken network or file share would.</summary>
    private sealed class FailingStream : Stream {
        private readonly Exception _failure;

        public FailingStream(Exception failure) => _failure = failure;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw _failure;

        public override void Flush() {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
