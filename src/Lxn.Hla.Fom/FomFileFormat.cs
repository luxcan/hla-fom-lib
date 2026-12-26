using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;

namespace Lxn.Hla.Fom;

/// <summary>One kind of input file <see cref="FomLoader"/> reads: its standard and its file extensions.</summary>
/// <remarks>
/// Read-only. The three IEEE 1516 revisions share the same extensions, so an extension alone cannot
/// tell them apart; <see cref="FomLoader.DetectStandard(string)"/> reads a file's content to decide.
/// </remarks>
public sealed class FomFileFormat {
    internal FomFileFormat(FomStandard standard, params string[] extensions) {
        Standard = standard;
        Extensions = new ReadOnlyCollection<string>(extensions);
    }

    /// <summary>The HLA standard files of this format are parsed as.</summary>
    public FomStandard Standard { get; }

    /// <summary>The file extensions, lower-case with the leading dot (e.g. <c>.xml</c>), as <c>Path.GetExtension</c> returns them.</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>True when <paramref name="extension"/>, with or without the leading dot and ignoring case, belongs to this format.</summary>
    /// <param name="extension">The extension to test, e.g. <c>.omt</c>, <c>omt</c> or <c>*.omt</c>; null or blank never matches.</param>
    public bool HasExtension(string? extension) {
        var normalized = FomFileParser.NormalizeExtension(extension);
        return normalized.Length != 0
            && Extensions.Any(e => string.Equals(e, normalized, StringComparison.OrdinalIgnoreCase));
    }
}
