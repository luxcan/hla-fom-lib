using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireDecoder on untrusted input: programmer errors throw, content never does, nothing is read
/// outside the range, hostile counts cost nothing, Validate allocates nothing on well-formed input,
/// and concurrent walks agree.
/// </summary>
public class DecoderGuardTests {
    private static readonly WireModel Model = DecodeModel();

    private static WireType Spatial => Model.Type("SpatialVariantStruct");

    // ------------------------------------------------------------- programmer errors

    [Fact]
    public void Decode_NullArgumentsThrow() {
        Assert.Throws<ArgumentNullException>("type", () => WireDecoder.Decode(null!, new byte[1]));
        Assert.Throws<ArgumentNullException>("value", () => WireDecoder.Decode(Spatial, null!));
        Assert.Throws<ArgumentNullException>("type", () => WireDecoder.Decode(null!, new byte[1], 0, 1, null));
        Assert.Throws<ArgumentNullException>("buffer", () => WireDecoder.Decode(Spatial, null!, 0, 0, null));
    }

    [Theory]
    [InlineData(-1, 0, "offset")]
    [InlineData(5, 0, "offset")]
    [InlineData(0, -1, "count")]
    [InlineData(0, 5, "count")]
    [InlineData(2, 3, "count")]
    public void Decode_ARangeOutsideTheBufferThrows(int offset, int count, string parameter) {
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => WireDecoder.Decode(Spatial, new byte[4], offset, count, null));
    }

    [Fact]
    public void Validate_NullArgumentsAndBadRangesThrow() {
        var findings = new List<WireFinding>();

        Assert.Throws<ArgumentNullException>("type", () => WireDecoder.Validate(null!, new byte[1], 0, 1, null, findings));
        Assert.Throws<ArgumentNullException>("buffer", () => WireDecoder.Validate(Spatial, null!, 0, 0, null, findings));
        Assert.Throws<ArgumentNullException>("findings", () => WireDecoder.Validate(Spatial, new byte[1], 0, 1, null, null!));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => WireDecoder.Validate(Spatial, new byte[4], 1, 4, null, findings));
        Assert.Throws<ArgumentException>(
            "findings",
            () => WireDecoder.Validate(Spatial, new byte[1], 0, 1, null, new ReadOnlyCollection<WireFinding>(findings)));
    }

    [Fact]
    public void Validate_KeepsExistingFindingsAndReturnsFalseOnlyForErrors() {
        var earlier = Model.Type("HLAboolean").Decode(new OctetWriter().Int32(5).ToArray()).Findings.Single();
        var findings = new List<WireFinding> { earlier };
        var warningsOnly = SpatialSample().Zeros(1).ToArray();
        var cutOff = SpatialSample().ToArray().Take(10).ToArray();

        Assert.True(WireDecoder.Validate(Spatial, warningsOnly, 0, warningsOnly.Length, null, findings));
        Assert.False(WireDecoder.Validate(Spatial, cutOff, 0, cutOff.Length, null, findings));

        Assert.Equal(
            new[] { WireFindingKind.EnumValueNotInFom, WireFindingKind.TrailingBytes, WireFindingKind.TooShort },
            findings.Select(finding => finding.Kind));
    }

    [Fact]
    public void AnEmptyRangeDecodesWithoutThrowing() {
        var result = WireDecoder.Decode(Spatial, new byte[3], 3, 0, "Spatial");

        result.Single(WireFindingKind.TooShort).AssertAt(0, 1, "Spatial.DeadReckoningAlgorithm");
        Assert.Equal(0, result.Value.Length);
    }

    // ------------------------------------------------------------- untrusted octets

    [Fact]
    public void RandomOctets_NeverThrowAndEveryNodeStaysInsideTheRange() {
        var random = new Random(20261219);
        var types = Model.Types.Where(type => type.Name is not ("MaxOctets" or "TooManyOctets")).ToList();
        foreach (var type in types) {
            for (var trial = 0; trial < 40; trial++) {
                var octets = new byte[random.Next(0, 80)];
                random.NextBytes(octets);
                if (octets.Length >= 4 && trial % 2 == 0) {
                    // Small counts, so arrays and strings are walked rather than rejected at once.
                    octets[0] = octets[1] = octets[2] = 0;
                    octets[3] %= 6;
                }

                var result = type.Decode(octets, trial % 3 == 0 ? "Root" : null);

                Assert.All(result.Findings, finding => Assert.True(finding.Offset >= 0 && finding.Length >= 0));
            }
        }
    }

    [Fact]
    public void HostileCounts_AreRejectedWithoutWalkingOrAllocatingForThem() {
        var hostile = new OctetWriter().Int32(int.MaxValue).Int32(0).Float64(1).ToArray();
        var started = DateTime.UtcNow;

        for (var round = 0; round < 1000; round++) {
            var result = WireDecoder.Decode(Model.Type("Samples"), hostile);
            Assert.Equal(WireFindingKind.CountExceedsRemaining, Assert.Single(result.Findings).Kind);
        }

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10), "Hostile counts should be rejected in constant time.");
#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        WireDecoder.Decode(Model.Type("Samples"), hostile);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 16 * 1024, "A hostile count should not size any allocation.");
#endif
    }

    // ------------------------------------------------------------- threading and allocation

    [Fact]
    public void ConcurrentWalks_OnOneTypeGiveTheSameFindings() {
        var clean = SpatialSample().ToArray();
        var padded = SpatialSample().Zeros(3).ToArray();
        padded[3] = 1;
        var expected = Spatial.Decode(padded, "Spatial").Findings.Select(finding => finding.ToString()).ToList();

        Parallel.For(0, 2000, round => {
            var octets = round % 2 == 0 ? clean : padded;
            var findings = new List<WireFinding>();
            Assert.True(WireDecoder.Validate(Spatial, octets, 0, octets.Length, "Spatial", findings));
            var decoded = WireDecoder.Decode(Spatial, octets, 0, octets.Length, "Spatial");
            Assert.Equal(round % 2 == 0 ? new List<string>() : expected, findings.Select(finding => finding.ToString()).ToList());
            Assert.Equal(X, decoded.Value.Number("Spatial.WorldLocation.X"));
        });
    }

    [Fact]
    public void AWalkStartedFromTheFindingsCollection_LeavesTheOuterWalksPathsIntact() {
        var model = TestFoms.Ieee1516(TestFoms.Record("Quad", "A:HLAoctet", "B:HLAinteger32BE", "C:HLAoctet", "D:HLAinteger32BE"));
        var octets = new OctetWriter().Octet(1).Octets(0, 5, 0).Int32(7).Octet(1).Octets(0, 6, 0).Int32(8).ToArray();
        var findings = new DecodingFindings(Model.Type("Padded"), new OctetWriter().Octet(1).Octets(0, 9, 0).Int32(7).ToArray());

        Assert.True(WireDecoder.Validate(model.Type("Quad"), octets, 0, octets.Length, "Outer", findings));

        Assert.Equal(new[] { "Outer.B", "Outer.D" }, findings.Select(finding => finding.FieldPath));
        Assert.Equal(new[] { "Inner.B", "Inner.B" }, findings.InnerPaths);
    }

#if NET
    public static IEnumerable<object[]> WellFormedValues() {
        yield return new object[] { "SpatialVariantStruct", SpatialSample().ToArray() };
        yield return new object[] { "SpatialFPStruct", SpatialSample().ToArray().Skip(8).ToArray() };
        yield return new object[] { "Padded", new OctetWriter().Octet(1).Zeros(3).Int32(7).ToArray() };
        yield return new object[] { "HLAboolean", new OctetWriter().Int32(1).ToArray() };
        yield return new object[] { "Setting", new OctetWriter().Octet(2).Zeros(7).Float64(1).ToArray() };
        yield return new object[] { "Coded", new OctetWriter().Int16(9).Zeros(2).Float32(1).ToArray() };
        yield return new object[] { "Samples", new OctetWriter().Int32(2).Zeros(4).Float64(1).Float64(2).ToArray() };
        yield return new object[] { "Pairs", new OctetWriter().Int32(1).Octet(1).Zeros(3).Int32(2).Octet(2).ToArray() };
        yield return new object[] { "Lengthless", new OctetWriter().Int16(1).Int16(2).ToArray() };
        yield return new object[] { "Tagged", new OctetWriter().Int32(2).Latin1("ok").Zeros(2).Int32(42).ToArray() };
        yield return new object[] { "HLAunicodeString", new OctetWriter().Int32(2).Utf16('\uD83D', '\uDE00').ToArray() };
        yield return new object[] { "HullText", new OctetWriter().Latin1("HULL-7").Zeros(5).ToArray() };
    }

    [Theory]
    [MemberData(nameof(WellFormedValues))]
    public void Validate_AllocatesNothingOnWellFormedInput(string typeName, byte[] octets) {
        var type = Model.Type(typeName);
        var findings = new List<WireFinding>(4);
        for (var warmUp = 0; warmUp < 3; warmUp++) {
            Assert.True(WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings));
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var valid = WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(valid);
        Assert.Empty(findings);
        Assert.Equal(0, allocated);
    }
#endif

    /// <summary>A findings collection that decodes another value, on the same thread, each time a finding is added.</summary>
    private sealed class DecodingFindings : Collection<WireFinding> {
        private readonly WireType _type;
        private readonly byte[] _octets;

        public DecodingFindings(WireType type, byte[] octets) {
            _type = type;
            _octets = octets;
        }

        public List<string> InnerPaths { get; } = new();

        protected override void InsertItem(int index, WireFinding item) {
            var inner = WireDecoder.Decode(_type, _octets, 0, _octets.Length, "Inner");
            InnerPaths.AddRange(inner.Findings.Select(finding => finding.FieldPath));
            base.InsertItem(index, item);
        }
    }
}
