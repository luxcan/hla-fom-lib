using System.Collections.Generic;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// Assembles a <see cref="ModelIdentification"/>: for documents built with
/// <see cref="FomDocumentBuilder"/>, or for copy-with edits through
/// <see cref="ModelIdentification.ToBuilder"/> and <see cref="FomDocument.WithIdentification"/>.
/// </summary>
/// <remarks>Not thread-safe. The lists refuse null items with <see cref="System.ArgumentNullException"/>.</remarks>
public sealed class ModelIdentificationBuilder {
    /// <summary>Creates an empty builder.</summary>
    public ModelIdentificationBuilder() {
    }

    public string? Name { get; set; }
    public string? Type { get; set; }
    public string? Version { get; set; }
    public string? ModificationDate { get; set; }
    public string? SecurityClassification { get; set; }
    public string? ReleaseRestriction { get; set; }
    public string? Purpose { get; set; }
    public string? ApplicationDomain { get; set; }
    public string? Description { get; set; }
    public string? UseLimitation { get; set; }
    public string? Other { get; set; }
    public string? Glyph { get; set; }
    public IList<string> Keywords { get; } = new NonNullCollection<string>();
    public IList<string> PointsOfContact { get; } = new NonNullCollection<string>();
    public IList<string> UseHistory { get; } = new NonNullCollection<string>();
    public IList<ModelReference> References { get; } = new NonNullCollection<ModelReference>();

    /// <summary>Creates the immutable identification from the current values.</summary>
    /// <returns>A new identification; later changes to this builder do not reach it.</returns>
    public ModelIdentification Build() => new(this);
}
