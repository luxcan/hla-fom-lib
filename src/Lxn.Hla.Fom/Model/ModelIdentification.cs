using System;
using System.Collections.Generic;

namespace Lxn.Hla.Fom.Model;

/// <summary>Bookkeeping for the whole document: the model identification block.</summary>
/// <remarks>
/// Immutable, so it is safe to share between documents and threads. Create one with
/// <see cref="ModelIdentificationBuilder"/>; <c>new ModelIdentificationBuilder().Build()</c> is the
/// empty identification. To change one, edit a copy from <see cref="ToBuilder"/> and pass the
/// result to <see cref="FomDocument.WithIdentification"/>.
/// </remarks>
public sealed class ModelIdentification {
    /// <summary>Copies the builder's current values.</summary>
    internal ModelIdentification(ModelIdentificationBuilder source) {
        Name = source.Name;
        Type = source.Type;
        Version = source.Version;
        ModificationDate = source.ModificationDate;
        SecurityClassification = source.SecurityClassification;
        ReleaseRestriction = source.ReleaseRestriction;
        Purpose = source.Purpose;
        ApplicationDomain = source.ApplicationDomain;
        Description = source.Description;
        UseLimitation = source.UseLimitation;
        Other = source.Other;
        Glyph = source.Glyph;
        Keywords = FomReadOnlyList<string>.Frozen(new List<string>(source.Keywords));
        PointsOfContact = FomReadOnlyList<string>.Frozen(new List<string>(source.PointsOfContact));
        UseHistory = FomReadOnlyList<string>.Frozen(new List<string>(source.UseHistory));
        References = FomReadOnlyList<ModelReference>.Frozen(new List<ModelReference>(source.References));
    }

    public string? Name { get; }
    public string? Type { get; }
    public string? Version { get; }
    public string? ModificationDate { get; }
    public string? SecurityClassification { get; }
    public string? ReleaseRestriction { get; }
    public string? Purpose { get; }
    public string? ApplicationDomain { get; }
    public string? Description { get; }
    public string? UseLimitation { get; }
    public string? Other { get; }
    public string? Glyph { get; }
    public IReadOnlyList<string> Keywords { get; }
    public IReadOnlyList<string> PointsOfContact { get; }
    public IReadOnlyList<string> UseHistory { get; }

    /// <summary>
    /// The references, in source order. One flat text of the shape
    /// <c>"type: identification; ..."</c> is <c>string.Join("; ", References)</c>.
    /// </summary>
    public IReadOnlyList<ModelReference> References { get; }

    /// <summary>The identification of a document that has none.</summary>
    internal static ModelIdentification Empty { get; } = new ModelIdentificationBuilder().Build();

    /// <summary>Returns a builder holding a copy of every value, for copy-with edits.</summary>
    /// <returns>A new builder; changing it does not change this identification.</returns>
    public ModelIdentificationBuilder ToBuilder() {
        var builder = new ModelIdentificationBuilder {
            Name = Name,
            Type = Type,
            Version = Version,
            ModificationDate = ModificationDate,
            SecurityClassification = SecurityClassification,
            ReleaseRestriction = ReleaseRestriction,
            Purpose = Purpose,
            ApplicationDomain = ApplicationDomain,
            Description = Description,
            UseLimitation = UseLimitation,
            Other = Other,
            Glyph = Glyph,
        };

        AddAll(builder.Keywords, Keywords);
        AddAll(builder.PointsOfContact, PointsOfContact);
        AddAll(builder.UseHistory, UseHistory);
        AddAll(builder.References, References);
        return builder;
    }

    /// <summary>A copy with the changes <paramref name="edit"/> makes to a builder of this identification.</summary>
    internal ModelIdentification With(Action<ModelIdentificationBuilder> edit) {
        var builder = ToBuilder();
        edit(builder);
        return builder.Build();
    }

    private static void AddAll<T>(ICollection<T> target, IReadOnlyList<T> source) {
        foreach (var item in source) {
            target.Add(item);
        }
    }
}
