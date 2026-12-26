namespace Lxn.Hla.Fom.Model;

/// <summary>Which stage of a load found a <see cref="FomDiagnostic"/>.</summary>
/// <remarks>
/// Each library code range belongs to one category, so an application filters by category without
/// parsing codes. The values follow the order of the code ranges (FOM1xxx to FOM8xxx). Applications
/// store them as integers: once released, never renumber or reorder them.
/// </remarks>
public enum FomDiagnosticCategory {
    /// <summary>Files, encoding and format detection (codes FOM1xxx).</summary>
    Reading = 0,

    /// <summary>A problem inside one file's content: IEEE 1516 XML (FOM2xxx) or HLA 1.3 (FOM3xxx).</summary>
    Content = 1,

    /// <summary>The merge of an HLA 1.3 FED with its OMT (FOM4xxx).</summary>
    Hla13Merge = 2,

    /// <summary>The merge of IEEE 1516 modules, including mixed revisions (FOM5xxx).</summary>
    ModuleMerge = 3,

    /// <summary>Loader composition: a wrong file mix or mixed standards (FOM6xxx).</summary>
    Loader = 4,

    /// <summary>A class link that sealing or a builder had to drop, such as a cycle (FOM7xxx).</summary>
    Structure = 5,

    /// <summary>A datatype used but defined nowhere (FOM8xxx).</summary>
    Completeness = 6,
}
