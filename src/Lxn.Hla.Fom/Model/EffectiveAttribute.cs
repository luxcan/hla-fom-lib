using System.Diagnostics.CodeAnalysis;

namespace Lxn.Hla.Fom.Model;

/// <summary>An attribute as a class sees it after inheritance, together with the class that declared it.</summary>
/// <remarks>
/// The attribute is inherited when <see cref="DeclaredBy"/> is not the class that was asked:
/// <c>!ReferenceEquals(m.DeclaredBy, cls)</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1711", Justification = "An HLA attribute, not a .NET attribute; the name is the domain term.")]
public sealed class EffectiveAttribute {
    internal EffectiveAttribute(FomObjectClass declaredBy, FomAttribute attribute) {
        DeclaredBy = declaredBy;
        Attribute = attribute;
    }

    /// <summary>The class that introduced the attribute: the class asked, or one of its ancestors.</summary>
    public FomObjectClass DeclaredBy { get; }

    /// <summary>The attribute, as <see cref="DeclaredBy"/> declares it.</summary>
    public FomAttribute Attribute { get; }
}
