using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>
/// The alternative <see cref="WireChoices"/> selects for a variant, shared by path resolution and
/// size computation so both follow one rule: no implicit choice, ever.
/// </summary>
internal static class VariantChoice {
    /// <summary>
    /// The alternative chosen for the variant at <paramref name="variantPath"/>, which is also the key
    /// looked up in <paramref name="choices"/>.
    /// </summary>
    public static bool TrySelect(
        WireVariantType variant,
        string variantPath,
        WireChoices choices,
        [NotNullWhen(true)] out WireAlternative? alternative,
        [NotNullWhen(true)] out string? enumeratorName,
        [NotNullWhen(false)] out WireFinding? error) =>
        TrySelect(variant, variantPath, variantPath, choices, out alternative, out enumeratorName, out error);

    /// <summary>
    /// The alternative chosen for the variant at <paramref name="variantPath"/>: WIRE4006 when no
    /// choice is given for it, WIRE4007 when the choice selects no alternative. An enumerator no
    /// alternative claims selects HLAother when there is one.
    /// </summary>
    /// <param name="variant">The variant reached.</param>
    /// <param name="variantPath">Its path as the caller spells it, for findings.</param>
    /// <param name="choiceKey">
    /// The key looked up in <paramref name="choices"/>: the path, with any non-record payload above it
    /// named by the enumerator chosen for its variant.
    /// </param>
    /// <param name="choices">The caller's choices.</param>
    /// <param name="alternative">The selected alternative.</param>
    /// <param name="enumeratorName">The chosen enumerator name as given.</param>
    /// <param name="error">Otherwise the finding, whose Choices list the enumerators that select an alternative.</param>
    public static bool TrySelect(
        WireVariantType variant,
        string variantPath,
        string choiceKey,
        WireChoices choices,
        [NotNullWhen(true)] out WireAlternative? alternative,
        [NotNullWhen(true)] out string? enumeratorName,
        [NotNullWhen(false)] out WireFinding? error) {
        alternative = null;
        if (!choices.TryGetAlternative(choiceKey, out enumeratorName)) {
            var keyNote = NameComparison.AreEqual(choiceKey, variantPath)
                ? ""
                : $" Its choice is keyed by '{choiceKey}', which names each payload above it by the enumerator chosen for its variant.";
            error = WireFinding.ForPath(
                WireFindingKind.VariantChoiceRequired,
                variantPath,
                variant.Name,
                $"The variant at {FieldPathSyntax.Describe(variantPath)} ({variant.Name}) has no alternative chosen; " +
                $"choose one of the enumerators of its discriminant '{variant.DiscriminantName}'.{keyNote}",
                choices: EnumeratorsOf(variant));
            return false;
        }

        if (!variant.TryGetAlternative(enumeratorName, out alternative)) {
            error = UnknownAlternative(variant, variantPath, enumeratorName);
            enumeratorName = null;
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// WIRE4007: <paramref name="enumeratorName"/>, chosen for the variant at <paramref name="variantPath"/>,
    /// selects no alternative. Its Choices list the enumerators that select an alternative.
    /// </summary>
    public static WireFinding UnknownAlternative(WireVariantType variant, string variantPath, string enumeratorName) =>
        WireFinding.ForPath(
            WireFindingKind.UnknownAlternative,
            variantPath,
            variant.Name,
            $"The choice '{enumeratorName}' for the variant at {FieldPathSyntax.Describe(variantPath)} ({variant.Name}) " +
            "selects no alternative: it is not an enumerator of the discriminant, or no alternative claims it and there is no HLAother.",
            actual: enumeratorName,
            choices: EnumeratorsOf(variant));

    /// <summary>
    /// The names a choice can take: the discriminant's enumerators that select an alternative (every
    /// one with a known value when there is an HLAother) in declaration order, or, for an integer
    /// discriminant, the decimal values the alternatives claim.
    /// </summary>
    public static IReadOnlyList<string> EnumeratorsOf(WireVariantType variant) =>
        variant.DiscriminantType is WireEnumType enumeration
            ? enumeration.Enumerators.Select(enumerator => enumerator.Name).Where(name => variant.TryGetAlternative(name, out _)).ToList()
            : variant.Alternatives.SelectMany(alternative => alternative.EnumeratorNames).ToList();
}
