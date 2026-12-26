using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Layout;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Sets every leaf of a value with seeded random values in its type's domain: enumerators of the
/// FOM, counts within the cardinality, integers within range, encodable text. It records what each
/// leaf should decode to, so a property test can build the value, decode it and compare.
/// </summary>
internal sealed class ValueFiller {
    /// <summary>The most elements set per array; the rest of a longer fixed array stays unset (zeros).</summary>
    public const int ElementsSet = 8;

    private readonly Random _random;
    private readonly WireValueBuilder _builder;
    private readonly List<(string Path, Action<WireValue> Check)> _checks = new();

    public ValueFiller(WireValueBuilder builder, int seed) {
        _builder = builder;
        _random = new Random(seed);
    }

    /// <summary>True once an array had more elements than <see cref="ElementsSet"/>, so some leaves stay unset.</summary>
    public bool LeftLeavesUnset { get; private set; }

    /// <summary>Fills the value of <paramref name="type"/> at <paramref name="path"/>.</summary>
    public void Fill(WireType type, string path) {
        switch (type) {
            case WireEnumType enumeration:
                FillEnumeration(enumeration, path);
                break;

            case WireScalarType scalar:
                FillScalar(scalar, path);
                break;

            case WireStringType text:
                FillText(text, path);
                break;

            case WireArrayType { Layout: WireArrayLayout.PaddingToBoundary }:
                // The builder writes it.
                break;

            case WireArrayType array:
                FillArray(array, path);
                break;

            case WireRecordType record:
                FillFields(record, path);
                break;

            case WireVariantType variant:
                FillVariant(variant, path);
                break;

            default:
                throw new InvalidOperationException($"The filler only takes resolved types, not {type}.");
        }
    }

    /// <summary>Checks every leaf filled against the decoded <paramref name="root"/>.</summary>
    public void Check(WireValue root) {
        foreach (var (path, check) in _checks) {
            Assert.True(root.TryFind(path, out var value), $"'{path}' should be decoded.");
            check(value!);
        }
    }

    private void FillFields(WireRecordType record, string path) {
        for (var index = 0; index < record.Fields.Count; index++) {
            var field = record.Fields[index];
            if (record.ListCountedBy(index) >= 0) {
                // The builder writes the count of a list another field counts.
                continue;
            }

            if (field.CountRule == CountRule.HarmonicOrder) {
                // Order 0 or 1: only a square number of coefficients has an order.
                FillArray((WireArrayType)field.Type, Child(path, field.Name), _random.Next(2) == 0 ? 1 : 4);
            } else {
                Fill(field.Type, Child(path, field.Name));
            }
        }
    }

    private void FillEnumeration(WireEnumType enumeration, string path) {
        if (!enumeration.HasKnownValues) {
            Succeeds(_builder.TrySet(path, 0L, out var error), error);
            return;
        }

        var enumerator = enumeration.Enumerators[_random.Next(enumeration.Enumerators.Count)];
        Succeeds(_builder.TrySetEnumerator(path, enumerator.Name, out var failure), failure);
        Assert.True(enumeration.TryGetEnumerator(enumerator.NumericValues[0], out var decoded));
        _checks.Add((path, value => Assert.Same(decoded, value.Enumerator)));
    }

    private void FillScalar(WireScalarType scalar, string path) {
        var size = scalar.FixedSize!.Value;
        switch (scalar.PrimitiveKind) {
            case PrimitiveKind.FloatingPoint when size is sizeof(float) or sizeof(double):
                var number = Math.Round((_random.NextDouble() - 0.5) * 2e6, 3);
                var expected = size == sizeof(float) ? (float)number : number;
                Succeeds(_builder.TrySet(path, number, out var floatError), floatError);
                _checks.Add((path, value => Assert.Equal(expected, value.TryGetDouble(out var read) ? read : double.NaN)));
                break;

            case PrimitiveKind.Boolean:
                var flag = _random.Next(2) == 1;
                Succeeds(_builder.TrySet(path, flag, out var flagError), flagError);
                _checks.Add((path, value => Assert.Equal(flag ? 1L : 0L, value.TryGetInt64(out var read) ? read : -1)));
                break;

            case PrimitiveKind.SignedInteger when size <= sizeof(long):
                var signed = RandomSigned(size);
                Succeeds(_builder.TrySet(path, signed, out var signedError), signedError);
                _checks.Add((path, value => Assert.Equal(signed, value.TryGetInt64(out var read) ? read : signed ^ 1)));
                break;

            case PrimitiveKind.UnsignedInteger or PrimitiveKind.Octet when size <= sizeof(long):
                var unsigned = RandomBits(size);
                Succeeds(_builder.TrySet(path, unsigned, out var unsignedError), unsignedError);
                _checks.Add((path, value => Assert.Equal(unsigned, value.TryGetUInt64(out var read) ? read : unsigned ^ 1)));
                break;

            default:
                var octets = new byte[size];
                _random.NextBytes(octets);
                Succeeds(_builder.TrySetBytes(path, octets, out var bytesError), bytesError);
                _checks.Add((path, value => Assert.Equal(octets, value.GetBytes())));
                break;
        }
    }

    private void FillText(WireStringType type, string path, int minimumLength = 0) {
        var text = new StringBuilder();
        var length = Math.Max(minimumLength, type.Layout == WireArrayLayout.NullTerminated ? type.Cardinality.Minimum ?? 0 : 0) + _random.Next(6);
        for (var index = 0; index < length; index++) {
            text.Append((char)_random.Next(0x20, 0xFF));
        }

        if (type.TextEncoding == WireTextEncoding.Utf16BigEndian) {
            text.Append("\u20AC\U0001F600");
        }

        var written = text.ToString();
        Succeeds(_builder.TrySetText(path, written, out var error), error);
        _checks.Add((path, value => Assert.Equal(written, value.TryGetText(out var read) ? read : null)));
    }

    private void FillArray(WireArrayType array, string path, int? chosenCount = null) {
        int count;
        if (array.FixedCount is { } fixedCount) {
            count = fixedCount;
        } else {
            var minimum = array.Cardinality.Minimum ?? 0;
            var maximum = Math.Min(array.Cardinality.Maximum ?? int.MaxValue, minimum + 3L);
            count = chosenCount ?? _random.Next(minimum, (int)maximum + 1);
            Succeeds(_builder.TrySetCount(path, count, out var error), error);

            // Elements of no octets in an array without a count leave no trace of how many there were.
            if (array.Layout != WireArrayLayout.LengthFromBuffer || array.ElementType.FixedSize != 0) {
                _checks.Add((path, value => Assert.Equal(count, value.CountAsWritten)));
            }
        }

        LeftLeavesUnset |= count > ElementsSet && array.ElementType.FixedSize != 0;
        for (var index = 0; index < Math.Min(count, ElementsSet); index++) {
            var elementPath = path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (array.Layout == WireArrayLayout.NullTerminatedList) {
                // An empty string would end the list.
                FillText((WireStringType)array.ElementType, elementPath, minimumLength: 1);
            } else {
                Fill(array.ElementType, elementPath);
            }
        }
    }

    private void FillVariant(WireVariantType variant, string path) {
        var candidates = ChoiceNames(variant).ToList();
        var chosen = candidates[_random.Next(candidates.Count)];
        Succeeds(_builder.TryChooseAlternative(path, chosen, out var error), error);
        Assert.True(variant.TryGetAlternative(chosen, out var alternative));
        _checks.Add((path, value => Assert.Same(alternative, value.Alternative)));
        switch (alternative!.Type) {
            case null:
                break;

            case WireRecordType record:
                FillFields(record, path);
                break;

            default:
                Fill(alternative.Type, Child(path, chosen));
                break;
        }
    }

    /// <summary>
    /// The names a choice can take that select an alternative: the discriminant's enumerators, or for
    /// an integer discriminant the values the alternatives claim and, with HLAother, one they do not.
    /// </summary>
    private static IEnumerable<string> ChoiceNames(WireVariantType variant) {
        var names = variant.DiscriminantType is WireEnumType enumeration
            ? enumeration.Enumerators.Select(enumerator => enumerator.Name)
            : variant.Alternatives.SelectMany(alternative => alternative.EnumeratorNames)
                .Concat(variant.OtherAlternative is null ? Array.Empty<string>() : new[] { "77" });
        return names.Where(name => variant.TryGetAlternative(name, out _));
    }

    private long RandomSigned(int size) {
        var unused = 64 - (8 * size);
        return unchecked((long)RandomBits(size) << unused) >> unused;
    }

    private ulong RandomBits(int size) {
        var octets = new byte[sizeof(ulong)];
        _random.NextBytes(octets);
        var bits = BitConverter.ToUInt64(octets, 0);
        return size == sizeof(ulong) ? bits : bits & ((1UL << (8 * size)) - 1);
    }

    private static string Child(string path, string name) => path.Length == 0 ? name : path + "." + name;

    private static void Succeeds(bool succeeded, WireFinding? error) => Assert.True(succeeded, error?.ToString());
}
