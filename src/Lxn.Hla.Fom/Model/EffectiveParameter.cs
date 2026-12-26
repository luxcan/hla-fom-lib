namespace Lxn.Hla.Fom.Model;

/// <summary>A parameter as an interaction class sees it after inheritance, together with the class that declared it.</summary>
/// <remarks>
/// The parameter is inherited when <see cref="DeclaredBy"/> is not the class that was asked:
/// <c>!ReferenceEquals(m.DeclaredBy, cls)</c>.
/// </remarks>
public sealed class EffectiveParameter {
    internal EffectiveParameter(FomInteractionClass declaredBy, FomParameter parameter) {
        DeclaredBy = declaredBy;
        Parameter = parameter;
    }

    /// <summary>The interaction class that introduced the parameter: the class asked, or one of its ancestors.</summary>
    public FomInteractionClass DeclaredBy { get; }

    /// <summary>The parameter, as <see cref="DeclaredBy"/> declares it.</summary>
    public FomParameter Parameter { get; }
}
