using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>One reference of a <see cref="ModelIdentification"/>, such as a dependency or a cited standard.</summary>
public sealed class ModelReference {
    /// <summary>Creates a reference.</summary>
    /// <param name="type">The reference type, for example <c>Dependency</c>, or null when it has none.</param>
    /// <param name="identification">
    /// The text that identifies what is referenced. A flat reference read back from storage
    /// round-trips as <c>new ModelReference(null, text)</c>.
    /// </param>
    /// <exception cref="System.ArgumentNullException"><paramref name="identification"/> is null.</exception>
    public ModelReference(string? type, string identification) {
        Guard.NotNull(identification);

        Type = type;
        Identification = identification;
    }

    /// <summary>The reference type, for example <c>Dependency</c>.</summary>
    public string? Type { get; }

    /// <summary>The text that identifies what is referenced.</summary>
    public string Identification { get; }

    /// <summary>
    /// <see cref="Type"/> and <see cref="Identification"/> joined with <c>": "</c>, leaving out a
    /// null or blank part, so <c>new ModelReference(null, text).ToString()</c> is <c>text</c>.
    /// </summary>
    /// <returns>The flat reference text. This format is fixed.</returns>
    public override string ToString() {
        if (StringChecks.IsNullOrWhiteSpace(Type)) {
            return StringChecks.IsNullOrWhiteSpace(Identification) ? "" : Identification;
        }

        return StringChecks.IsNullOrWhiteSpace(Identification) ? Type : Type + ": " + Identification;
    }
}
