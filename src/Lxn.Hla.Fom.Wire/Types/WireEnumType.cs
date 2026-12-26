using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// An enumeration: the size, boundary and byte order of its representation (R4), plus its
/// enumerators. HLAboolean is one.
/// </summary>
public sealed class WireEnumType : WireType {
    /// <summary>Each enumerator and the FOM's number for it, by the value the decoder reads for that number.</summary>
    private readonly Dictionary<long, (EnumeratorValue Enumerator, long Number)> _byValue = new();
    private readonly Dictionary<string, EnumeratorValue> _byName = new(NameComparison.Comparer);
    private string? _enumeratorList;

    internal WireEnumType(EnumeratedDataType dataType, WireScalarType representation, WireAssumptions assumptions)
        : base(
            dataType.Name,
            dataType,
            representation.FixedSize,
            representation.MinimumSize,
            representation.Boundary,
            TypeSignature.OfEnumeration(representation),
            representation.Assumptions | assumptions,
            isResolved: true) {
        Representation = representation;
        Enumerators = dataType.Enumerators;

        var hasKnownValues = true;
        foreach (var enumerator in dataType.Enumerators) {
            // The first enumerator of a repeated name or value keeps it.
            _byName.TryAdd(enumerator.Name, enumerator);
            hasKnownValues &= enumerator.NumericValues.Count > 0;
            foreach (var value in enumerator.NumericValues) {
                _byValue.TryAdd(ScalarReader.AsRead(value, representation), (enumerator, value));
            }
        }

        HasKnownValues = hasKnownValues;
    }

    /// <inheritdoc/>
    public override WireTypeKind Kind => WireTypeKind.Enumerated;

    /// <summary>
    /// The representation (inferred from an EnumNN name for HLA 1.3, with
    /// <see cref="WireAssumptions.EnumWidthFromName"/>).
    /// </summary>
    public WireScalarType Representation { get; }

    /// <summary>The FOM's enumerators in declaration order.</summary>
    public IReadOnlyList<EnumeratorValue> Enumerators { get; }

    /// <summary>
    /// False when any enumerator's values are unreadable or missing (WIRE1008); then the decoder
    /// skips the membership check.
    /// </summary>
    public bool HasKnownValues { get; }

    /// <summary>
    /// The enumerators with their values, for example <c>"Other=0, Static=1"</c>: the Expected text of
    /// every WIRE3001 finding on this type. Built once on first use and then shared, so a finding costs
    /// the same whatever the number of enumerators; a race only builds an equal string twice.
    /// </summary>
    internal string EnumeratorList => _enumeratorList ??= string.Join(", ", Enumerators.Select(item =>
        item.Name + "=" + string.Join("/", item.NumericValues.Select(number => ScalarReader.Decimal(number, Representation)))));

    /// <summary>
    /// The enumerator with this numeric value. O(1). Over a signed representation a FOM may number an
    /// enumerator by its bit pattern, above the signed maximum: both that number and the negative value
    /// of the same octets find it.
    /// </summary>
    /// <param name="value">The value; an unsigned 64-bit value is passed as its bit pattern.</param>
    /// <param name="enumerator">The first enumerator that lists the value, or null.</param>
    /// <returns>True when an enumerator with a known value matches.</returns>
    public bool TryGetEnumerator(long value, [NotNullWhen(true)] out EnumeratorValue? enumerator) {
        enumerator = _byValue.TryGetValue(ScalarReader.AsRead(value, Representation), out var entry) ? entry.Enumerator : null;
        return enumerator is not null;
    }

    /// <summary>The enumerator with this name, ordinal ignoring case.</summary>
    /// <param name="name">The enumerator name.</param>
    /// <param name="enumerator">The first enumerator of that name, or null.</param>
    /// <returns>True when the type has an enumerator of that name.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetEnumerator(string name, [NotNullWhen(true)] out EnumeratorValue? enumerator) {
        Guard.NotNull(name);

        return _byName.TryGetValue(name, out enumerator);
    }

    /// <summary>The FOM's own number for a value read from octets, or <paramref name="value"/> itself when no enumerator has it.</summary>
    internal long NumberOf(long value) => _byValue.TryGetValue(value, out var entry) ? entry.Number : value;
}
