using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// HLA 1.3 member and component cardinality (docs/wire-design.md, "HLA 1.3 and RPR conventions"):
/// the synthesised array a cardinality makes of a member's or a component's datatype.
/// </summary>
internal sealed partial class TypeResolver {
    /// <summary>Characters that make the text after a cardinality something other than one field name.</summary>
    private static readonly char[] FormulaCharacters = { '=', '(', ')', ',' };

    /// <summary>The cardinality <c>0+</c>, of a list a length field allows to be empty.</summary>
    private static readonly FomCardinality ZeroOrMore = FomCardinality.Parse("0+");

    /// <summary>
    /// True when <paramref name="cardinality"/> changes the shape of a member or component: the
    /// document is HLA 1.3 or of unknown standard (IEEE 1516 members and fields state none), and the
    /// cardinality is stated and is not exactly one.
    /// </summary>
    private bool ChangesShape(FomCardinality cardinality) =>
        !IsIeee1516(_document.Standard) && cardinality.Kind != FomCardinalityKind.Unspecified && FixedCountOf(cardinality) != 1;

    /// <summary>
    /// <paramref name="cardinality"/> with a bare <c>0-1</c> read as the range <c>[0..1]</c>: such a member
    /// or component is absent, taking no octets, or is there once.
    /// </summary>
    private static FomCardinality OptionalAsRange(FomCardinality cardinality) =>
        IsOptional(cardinality) ? FomCardinality.Parse("[0..1]") : cardinality;

    /// <summary>True for a bare <c>0-1</c>, with no condition.</summary>
    private static bool IsOptional(FomCardinality cardinality) => NameComparison.IsKeyword(cardinality.Text, "0-1");

    /// <summary>
    /// The record <paramref name="type"/> with its field present, when that is its only field and optional
    /// (RPR 1.0 <c>ModulationStruct</c>, note 52); otherwise null. An absent one takes no octets, so a list
    /// that takes every remaining octet holds only present ones, one nesting level less deep than
    /// <paramref name="type"/>.
    /// </summary>
    private WireType? WithFieldPresent(WireType type) =>
        type is WireRecordType { DataType: FixedRecordDataType { Fields.Count: 1 } record } laidOut &&
        IsOptional(record.Fields[0].Cardinality) &&
        laidOut.Fields[0].Type is WireArrayType optional
            ? LayOutRecord(record, new() { optional.ElementType })
            : null;

    /// <summary>
    /// The element counts a component's <paramref name="cardinality"/> allows: <c>0+</c> or <c>1+</c> for one
    /// that also names its count field, and otherwise as <see cref="OptionalAsRange"/> reads it.
    /// </summary>
    private static FomCardinality CountsOf(FomCardinality cardinality) =>
        TryReadCountField(cardinality.Text, out var counts, out _) ? counts : OptionalAsRange(cardinality);

    /// <summary>The field an HLA 1.3 component cardinality <c>0+ (Field)</c> or <c>1+ (Field)</c> names as its element count, or null.</summary>
    private string? CountFieldNamedBy(FomCardinality cardinality) =>
        !IsIeee1516(_document.Standard) && TryReadCountField(cardinality.Text, out _, out var field) ? field : null;

    /// <summary>Reads <c>0+ (Field)</c> or <c>1+ (Field)</c>.</summary>
    private static bool TryReadCountField(string? cardinality, out FomCardinality counts, out string field) {
        var count = TryReadQualified(cardinality, "0+", out field) ? "0+"
            : TryReadQualified(cardinality, "1+", out field) ? "1+"
            : null;
        counts = FomCardinality.Parse(count);
        return count is not null && field.Length > 0 && field.IndexOfAny(FormulaCharacters) < 0;
    }

    /// <summary>
    /// The array an HLA 1.3 cardinality makes of <paramref name="element"/>, with no source
    /// definition: for one fixed count n, a fixed array named <c>X[n]</c> (convention "1.3 member
    /// cardinality n &gt; 1", flagged Hla13Cardinality); for any other count, such as <c>0+</c>,
    /// <c>1+</c> or Dynamic, a length-from-buffer array named <c>X[]</c> (flagged LengthFromBuffer),
    /// which is laid out only in tail position.
    /// </summary>
    /// <param name="element">The member's or component's datatype.</param>
    /// <param name="cardinality">A cardinality for which <see cref="ChangesShape"/> is true.</param>
    /// <param name="array">The synthesised array, when it can be laid out.</param>
    /// <param name="problem">
    /// Otherwise why not, for a WIRE1004 message: a cardinality Wire does not support (such as a multi-dimensional one), an
    /// element that itself takes every remaining octet or is padding, a size above <see cref="int.MaxValue"/>, more
    /// items than <see cref="WalkItems.Limit"/> or a signature that is too long.
    /// </param>
    private bool TryApplyCardinality(
        WireType element,
        FomCardinality cardinality,
        [NotNullWhen(true)] out WireArrayType? array,
        [NotNullWhen(false)] out string? problem) {
        array = null;
        if (cardinality.Kind == FomCardinalityKind.Unrecognized) {
            problem = $"cardinality '{cardinality.Text}', which Wire does not support";
            return false;
        }

        if (element.TakesRemainder) {
            problem = $"cardinality '{cardinality.Text}' over '{element.Name}', which itself takes every remaining octet; Wire does not support that";
            return false;
        }

        if (IsPadding(element)) {
            problem = $"cardinality '{cardinality.Text}' over '{element.Name}', which is padding; Wire does not support that";
            return false;
        }

        var fixedCount = FixedCountOf(cardinality);
        var layout = fixedCount is null ? WireArrayLayout.LengthFromBuffer : WireArrayLayout.Fixed;
        if (!ArrayGeometry.TryCreate(element, layout, cardinality, fixedCount, 0, IsPacked(null), out var geometry)) {
            problem = $"cardinality '{cardinality.Text}', which would take more than {int.MaxValue} octets; Wire does not support that";
            return false;
        }

        if (TypeSignature.OfArray(element, geometry) is not { } signature) {
            problem = $"cardinality '{cardinality.Text}', which gives a signature longer than {TypeSignature.MaxLength} characters; Wire does not support that";
            return false;
        }

        array = fixedCount is { } count
            ? new WireArrayType(element.Name + "[" + count.ToString(CultureInfo.InvariantCulture) + "]", null, element, geometry, signature, WireAssumptions.Hla13Cardinality)
            : new WireArrayType(element.Name + "[]", null, element, geometry, signature, WireAssumptions.LengthFromBuffer);
        if (array.ItemsBelow > WalkItems.Limit) {
            array = null;
            problem = $"cardinality '{cardinality.Text}', which would hold more than {WalkItems.Limit} items for a decoder to walk; Wire does not support that";
            return false;
        }

        problem = null;
        return true;
    }
}
