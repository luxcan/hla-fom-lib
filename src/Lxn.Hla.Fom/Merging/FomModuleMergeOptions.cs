namespace Lxn.Hla.Fom.Merging;

/// <summary>Settings for <see cref="FomModuleMerger.Merge(System.Collections.Generic.IReadOnlyList{Model.FomDocument}, FomModuleMergeOptions)"/>.</summary>
internal sealed class FomModuleMergeOptions {
    /// <summary>How a class that several modules define is checked. Defaults to <see cref="FomModuleMergeStrictness.Lenient"/>.</summary>
    public FomModuleMergeStrictness Strictness { get; set; } = FomModuleMergeStrictness.Lenient;
}
