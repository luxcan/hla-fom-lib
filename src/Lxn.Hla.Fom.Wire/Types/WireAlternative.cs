using System.Collections.Generic;

namespace Lxn.Hla.Fom.Wire;

/// <summary>One alternative of a <see cref="WireVariantType"/>. Immutable, like the type that owns it.</summary>
public sealed class WireAlternative {
    internal WireAlternative(
        string name,
        IReadOnlyList<string> enumeratorNames,
        IReadOnlyList<long> discriminantValues,
        bool isOther,
        WireType? type,
        int payloadOffset) {
        Name = name;
        EnumeratorNames = enumeratorNames;
        DiscriminantValues = discriminantValues;
        IsOther = isOther;
        Type = type;
        PayloadOffset = payloadOffset;
    }

    /// <summary>The alternative's own name in the FOM (for display).</summary>
    public string Name { get; }

    /// <summary>
    /// The enumerators it claims, as the FOM spells them; empty for HLAother. A name the
    /// discriminant does not have, or one an earlier alternative claims by name or by value, is left
    /// out (WIRE1007).
    /// </summary>
    public IReadOnlyList<string> EnumeratorNames { get; }

    /// <summary>The numeric values of those enumerators, as the FOM numbers them; empty for HLAother.</summary>
    public IReadOnlyList<long> DiscriminantValues { get; }

    /// <summary>True for the HLAother default.</summary>
    public bool IsOther { get; }

    /// <summary>The payload type; null when the alternative carries no data.</summary>
    public WireType? Type { get; }

    /// <summary>
    /// Where the payload starts, from the start of the variant: Pad(discriminant size,
    /// <see cref="WireVariantType.PayloadBoundary"/>), or, for a <c>RPRextendedVariantRecord</c>, 8: after the
    /// discriminant and the payload's size. In an HLA 1.3 complex type it is where the FOM lists the payload. The same for every alternative under R9; kept
    /// per alternative so a different verified rule changes no signature.
    /// </summary>
    public int PayloadOffset { get; }
}
