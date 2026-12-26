namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>One step of a resolved field path: what it moves to and, for a part, which one.</summary>
internal readonly struct PathStep {
    public PathStep(PathStepKind kind, int index) {
        Kind = kind;
        Index = index;
    }

    public PathStepKind Kind { get; }

    /// <summary>The field's position or the element's index; 0 for a discriminant or payload step.</summary>
    public int Index { get; }
}
