namespace Lxn.Hla.Fom.Merging;

/// <summary>How strictly <see cref="FomModuleMerger"/> treats a class that several modules define.</summary>
/// <remarks>Keep the values stable: this enum becomes public again with FomLoadOptions.</remarks>
internal enum FomModuleMergeStrictness {
    /// <summary>
    /// The union of every module: a later module may add attributes and parameters to a class and
    /// fill in what an earlier one left unstated. Only contradictory datatypes are reported, as warnings.
    /// </summary>
    Lenient = 0,

    /// <summary>
    /// The IEEE 1516 module-merge rule on top of <see cref="Lenient"/>: a class defined in several
    /// modules must be identical to its first definition that is not scaffolding (scaffolding has no
    /// attributes or parameters of its own). Each class that breaks the rule is an error diagnostic,
    /// as is each attribute or parameter given two datatypes. The roots, <c>HLAobjectRoot</c> and
    /// <c>HLAinteractionRoot</c>, are exempt: modules routinely restate them in part.
    /// </summary>
    Ieee1516Strict = 1,
}
