using System.Diagnostics.CodeAnalysis;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>The HLA standard a FOM/FED document conforms to.</summary>
/// <remarks>The values are stored by consumers as integers: never renumber or reorder them.</remarks>
public enum FomStandard {
    Unknown = 0,
    /// <summary>HLA 1.3 / DoD 1.3 — parenthesised <c>.fed</c> Federation Execution Data file.</summary>
    Hla13 = 1,
    /// <summary>IEEE 1516-2000 OMT DIF (XML).</summary>
    [SuppressMessage("Naming", "CA1707", Justification = "Consumers store and display these names; renaming them is a breaking change.")]
    Ieee1516_2000 = 2,
    /// <summary>IEEE 1516-2010 "HLA Evolved" OMT DIF (XML, FOM modules).</summary>
    [SuppressMessage("Naming", "CA1707", Justification = "Consumers store and display these names; renaming them is a breaking change.")]
    Ieee1516_2010 = 3,
    /// <summary>IEEE 1516-2025 OMT DIF (XML).</summary>
    [SuppressMessage("Naming", "CA1707", Justification = "Consumers store and display these names; renaming them is a breaking change.")]
    Ieee1516_2025 = 4,
}

/// <summary>How serious a <see cref="FomDiagnostic"/> is.</summary>
/// <remarks>Ordered from least to most serious, and stored by consumers as integers: never renumber or reorder.</remarks>
public enum DiagnosticSeverity { Info = 0, Warning = 1, Error = 2 }

/// <summary>Base for every named element in the normalised object model.</summary>
/// <remarks>Only the library derives from it: the constructors are not visible outside it.</remarks>
public abstract class FomNode {
    /// <summary>Creates a node for the parsers and mergers, which fill it through the internal setters.</summary>
    private protected FomNode() {
    }

    /// <summary>Creates a node from the public constructor of a derived element.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="semantics">The semantics text, if any.</param>
    /// <param name="notes">The note references, if any.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    private protected FomNode(string name, string? semantics, string? notes) {
        Guard.NotNull(name);

        Name = name;
        Semantics = semantics;
        Notes = notes;
    }

    /// <summary>Local name exactly as written in the source document.</summary>
    public string Name { get; internal set; } = "";

    /// <summary>
    /// Dotted path identifying this node within its document, e.g. <c>HLAobjectRoot.Vessel</c>.
    /// No constructor takes it: it is computed when the document is loaded or built.
    /// </summary>
    public string QualifiedName { get; internal set; } = "";

    /// <summary>OMT &lt;semantics&gt; text, if present.</summary>
    public string? Semantics { get; internal set; }

    /// <summary>Note references carried by the element (1516-2010 <c>notes</c> attribute).</summary>
    public string? Notes { get; internal set; }

    /// <summary>
    /// True once the node belongs to an owner: the child list of another element's constructor, a
    /// <see cref="FomDocumentBuilder"/>, or a sealed document. A node has one owner, so an owned
    /// node cannot be handed to a second one.
    /// </summary>
    internal bool IsOwned { get; private set; }

    public override string ToString() => StringChecks.IsNullOrEmpty(QualifiedName) ? Name : QualifiedName;

    /// <summary>Records that the node now belongs to an owner; see <see cref="IsOwned"/>.</summary>
    internal void MarkOwned() => IsOwned = true;

    /// <summary>
    /// Readies the node for a sealed document: sets <see cref="QualifiedName"/> when nothing has
    /// set it yet (<paramref name="ownerQualifiedName"/>, a dot and <see cref="Name"/>, or just
    /// <see cref="Name"/> when there is no owner; a name the parser already set is kept) and marks
    /// the node as owned by the document.
    /// </summary>
    internal void SealNode(string? ownerQualifiedName) {
        if (StringChecks.IsNullOrEmpty(QualifiedName)) {
            QualifiedName = ownerQualifiedName is null ? Name : ownerQualifiedName + "." + Name;
        }

        MarkOwned();
    }
}
