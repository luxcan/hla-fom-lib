using System.Collections.Generic;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom;

/// <summary>What <see cref="FomLoader"/> produced: the one document and everything said about it.</summary>
/// <remarks>
/// Immutable, like the sealed <see cref="Document"/> it wraps, so it may be shared between threads.
/// Loading the same files again gives the same document and the same diagnostics in the same order.
/// </remarks>
public sealed class FomLoadResult {
    internal FomLoadResult(FomDocument document) {
        Document = document;
    }

    /// <summary>
    /// The loaded document: one file as parsed, or the merge of several. Never null; when the load
    /// failed it is an empty sealed document that holds the diagnostics.
    /// </summary>
    public FomDocument Document { get; }

    /// <summary>
    /// Every issue from every stage of the load, in this order: each file's (Reading, Content), in
    /// input order; then the merge's (Hla13Merge or ModuleMerge); then the loader's (Loader); then
    /// Completeness, the most used datatype first, then by name; then Structure, from sealing.
    /// Equals <see cref="FomDocument.Diagnostics"/> of <see cref="Document"/>.
    /// </summary>
    /// <remarks>
    /// Filter it by <see cref="FomDiagnostic.Category"/>, <see cref="FomDiagnostic.Severity"/> or
    /// <see cref="FomDiagnostic.Code"/>. A document is incomplete when any diagnostic has the
    /// category <see cref="FomDiagnosticCategory.Completeness"/>.
    /// </remarks>
    public IReadOnlyList<FomDiagnostic> Diagnostics => Document.Diagnostics;

    /// <summary>
    /// True when any diagnostic is an error. Equals <see cref="FomDocument.HasErrors"/>. Missing
    /// datatypes are warnings, so they never set it.
    /// </summary>
    public bool HasErrors => Document.HasErrors;

    /// <summary>
    /// True when nothing was read: no classes, interactions, datatypes or dimensions. Equals
    /// <see cref="FomDocument.IsEmpty"/>.
    /// </summary>
    public bool IsEmpty => Document.IsEmpty;
}
