using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// A type Wire cannot lay out: boundary 1, no fixed size, minimum size 0, signature <c>"?"</c>. The
/// decoder turns its region into an opaque value.
/// </summary>
public sealed class WireUnresolvedType : WireType {
    internal WireUnresolvedType(string name, FomDataType? dataType, WireFindingKind reason, string message)
        : base(name, dataType, fixedSize: null, minimumSize: 0, boundary: 1, TypeSignature.Unresolved, WireAssumptions.None, isResolved: false) {
        Reason = reason;
        Message = message;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Unresolved;

    /// <summary>Why: a WIRE1xxx kind.</summary>
    public WireFindingKind Reason { get; }

    /// <summary>The text of the model finding that explains it, for logs. No wording contract.</summary>
    public string Message { get; }
}
