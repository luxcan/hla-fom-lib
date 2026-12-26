using System;
using System.IO;
using System.Text;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>Reads one family of FOM/FED files into the normalised <see cref="FomDocument"/>.</summary>
internal interface IFomParser {
    /// <summary>The standard this parser produces.</summary>
    FomStandard Standard { get; }

    /// <summary>
    /// Reads the document. Content problems are reported through
    /// <see cref="FomDocument.Diagnostics"/> rather than thrown, so a partially
    /// broken file still yields whatever could be understood.
    /// </summary>
    /// <remarks>
    /// One rule for every parser: a problem with the content never throws, but a failure of
    /// <paramref name="reader"/> itself is not content and propagates unchanged.
    /// </remarks>
    /// <param name="reader">The document text.</param>
    /// <param name="sourcePath">The file the text came from, stored as <see cref="FomDocument.SourcePath"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="IOException">Reading <paramref name="reader"/> failed.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="reader"/> was disposed.</exception>
    /// <exception cref="DecoderFallbackException"><paramref name="reader"/> could not decode its input.</exception>
    FomDocument Parse(TextReader reader, string? sourcePath = null);
}
