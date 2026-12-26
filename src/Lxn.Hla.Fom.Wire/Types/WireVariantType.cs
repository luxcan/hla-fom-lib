using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// A variant record, or the HLA 1.3 complex type of the RPR FOM that spells one out: a discriminant followed by the payload of the alternative it selects.
/// <see cref="WireType.FixedSize"/> is always null; the size depends on the alternative.
/// </summary>
/// <remarks>
/// Its layout rests on rule R9, which the standard's text has not confirmed, so every variant
/// carries <see cref="WireAssumptions.UnverifiedLayoutRule"/>. A <c>RPRextendedVariantRecord</c> also
/// has the payload's size, 4 octets, between the discriminant and the payload. It has no path or node of
/// its own: the decoder checks it and the builder writes it.
/// </remarks>
public sealed class WireVariantType : WireType {
    /// <summary>The octets of the payload size a <c>RPRextendedVariantRecord</c> has before its payload.</summary>
    internal const int PayloadSizeSize = 4;

    /// <summary>The alternative of each discriminant value, as the decoder reads it (<see cref="ScalarReader.AsRead"/>).</summary>
    private readonly Dictionary<long, WireAlternative> _byValue;
    private string? _selectingNames;

    internal WireVariantType(
        FomDataType dataType,
        string discriminantName,
        WireType discriminantType,
        List<WireAlternative> alternatives,
        Dictionary<long, WireAlternative> byValue,
        int payloadBoundary,
        int payloadOffset,
        bool hasPayloadSize,
        string signature,
        WireAssumptions assumptions)
        : base(
            dataType.Name,
            dataType,
            fixedSize: null,
            hasPayloadSize ? payloadOffset : discriminantType.MinimumSize,
            Math.Max(discriminantType.Boundary, payloadBoundary),
            signature,
            alternatives.Aggregate(discriminantType.Assumptions | assumptions, (combined, alternative) => combined | (alternative.Type?.Assumptions ?? WireAssumptions.None)),
            discriminantType.IsResolved && alternatives.All(alternative => alternative.Type?.IsResolved ?? true),
            WalkItems.Saturated(1L + alternatives.Select(PayloadItems).DefaultIfEmpty(0).Max()),
            alternatives.Aggregate(Placement.MultipleOf(payloadOffset), (smallest, alternative) => Math.Min(smallest, alternative.Type?.SizeMultiple ?? smallest))) {
        DiscriminantName = discriminantName;
        DiscriminantType = discriminantType;
        Alternatives = new ReadOnlyCollection<WireAlternative>(alternatives);
        OtherAlternative = FirstOther(alternatives);
        PayloadBoundary = payloadBoundary;
        PayloadOffset = payloadOffset;
        HasPayloadSize = hasPayloadSize;
        _byValue = byValue;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Variant;

    /// <summary>The discriminant's name, addressable as a path segment at offset 0.</summary>
    public string DiscriminantName { get; }

    /// <summary>A <see cref="WireEnumType"/>, or a <see cref="WireScalarType"/> integer for non-standard FOMs.</summary>
    public WireType DiscriminantType { get; }

    /// <summary>The alternatives in declaration order, HLAother included.</summary>
    public IReadOnlyList<WireAlternative> Alternatives { get; }

    /// <summary>The HLAother default (the first, if the FOM declares several), or null.</summary>
    public WireAlternative? OtherAlternative { get; }

    /// <summary>
    /// V = max(1, the largest boundary over every alternative that has a datatype) (R9, which carries
    /// <see cref="WireAssumptions.UnverifiedLayoutRule"/>).
    /// </summary>
    public int PayloadBoundary { get; }

    /// <summary>Where every payload starts (R9, or where an HLA 1.3 FOM lists it), the <see cref="WireAlternative.PayloadOffset"/> of each alternative.</summary>
    internal int PayloadOffset { get; }

    /// <summary>
    /// True for a <c>RPRextendedVariantRecord</c>: a 32-bit big-endian unsigned size of the payload in
    /// octets ends where the payload starts. It has no path; the builder writes it.
    /// </summary>
    internal bool HasPayloadSize { get; }

    /// <summary>
    /// The alternative that claims this enumerator name (ignoring case); otherwise
    /// <see cref="OtherAlternative"/> when the name is an enumerator of the discriminant; otherwise false.
    /// </summary>
    /// <param name="enumeratorName">An enumerator of the discriminant (a decimal value for an integer discriminant).</param>
    /// <param name="alternative">The selected alternative, or null.</param>
    /// <returns>True when the name selects an alternative.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="enumeratorName"/> is null.</exception>
    public bool TryGetAlternative(string enumeratorName, [NotNullWhen(true)] out WireAlternative? alternative) {
        Guard.NotNull(enumeratorName);

        alternative = null;
        return Discriminants.TryGetValues(DiscriminantType, enumeratorName, out _, out var values)
               && TryGetAlternative(values[0], out alternative);
    }

    /// <summary>
    /// The alternative whose <see cref="WireAlternative.DiscriminantValues"/> contain the value;
    /// otherwise <see cref="OtherAlternative"/>; otherwise false. As for <see cref="WireEnumType.TryGetEnumerator(long, out EnumeratorValue?)"/>,
    /// a number that is a signed discriminant's bit pattern and the negative value of the same octets are one value.
    /// </summary>
    /// <param name="discriminantValue">The discriminant value; an unsigned 64-bit value is passed as its bit pattern.</param>
    /// <param name="alternative">The selected alternative, or null.</param>
    /// <returns>True when the value selects an alternative.</returns>
    public bool TryGetAlternative(long discriminantValue, [NotNullWhen(true)] out WireAlternative? alternative) {
        if (!_byValue.TryGetValue(ScalarReader.AsRead(discriminantValue, Discriminants.ScalarOf(this)), out alternative)) {
            alternative = OtherAlternative;
        }

        return alternative is not null;
    }

    /// <summary>
    /// The size of this variant with <paramref name="alternative"/> chosen: its
    /// <see cref="WireAlternative.PayloadOffset"/> plus the payload's fixed size, or the payload
    /// offset alone for an alternative that carries no data.
    /// </summary>
    /// <param name="alternative">One of <see cref="Alternatives"/>.</param>
    /// <returns>The size in octets; null when the payload's size is variable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alternative"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="alternative"/> belongs to another variant.</exception>
    public int? GetEncodedSize(WireAlternative alternative) {
        Guard.NotNull(alternative);
        if (!Alternatives.Contains(alternative)) {
            throw new ArgumentException($"The alternative '{alternative.Name}' is not one of variant '{Name}'.", nameof(alternative));
        }

        // UNVERIFIED: IEEE 1516.2-2010 R9. The payload starts at PayloadOffset whichever alternative is chosen,
        // and a no-data alternative still has its padding written (implementations agree).
        if (alternative.Type is null) {
            return alternative.PayloadOffset;
        }

        long? size = alternative.PayloadOffset + (long?)alternative.Type.FixedSize;
        return Alignment.IsOversize(size) ? null : (int?)size;
    }

    /// <summary>
    /// The enumerators that select an alternative, for the Expected text of every WIRE3002 finding on this
    /// type. Built once on first use and then shared, as <see cref="WireEnumType.EnumeratorList"/> is.
    /// </summary>
    internal string SelectingNames => _selectingNames ??= string.Join(", ", Alternatives.SelectMany(alternative => alternative.EnumeratorNames));

    /// <inheritdoc/>
    internal override bool TakesRemainder => Alternatives.Any(alternative => alternative.Type?.TakesRemainder ?? false);

    /// <summary>
    /// The items the payload of <paramref name="alternative"/> adds to a walk: a record payload's fields
    /// sit directly under the variant, any other payload is one item, and no data adds none.
    /// </summary>
    private static long PayloadItems(WireAlternative alternative) => alternative.Type switch {
        null => 0,
        WireRecordType record => record.ItemsBelow,
        { } payload => 1L + payload.ItemsBelow,
    };

    private static WireAlternative? FirstOther(IEnumerable<WireAlternative> alternatives) =>
        alternatives.FirstOrDefault(alternative => alternative.IsOther);
}
