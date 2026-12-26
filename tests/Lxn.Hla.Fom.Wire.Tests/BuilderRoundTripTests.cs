using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The builder's property (docs/wire-design.md, "Encoding"): a value ToBytes writes with no Error
/// findings decodes with no findings. Checked over every resolved type of the test FOMs and the HLA 1.3
/// member types, with every leaf set to seeded random values in its domain, and each leaf decoded back.
/// </summary>
public class BuilderRoundTripTests {
    private const int Seeds = 4;

    /// <summary>The test models by name, built once.</summary>
    private static readonly Dictionary<string, WireModel> Models = new() {
        ["decode"] = DecodeModel(),
        ["path"] = PathFixtures.PathModel(),
        ["rpr"] = RprFixtures.RprModel(),
        ["hla13"] = Hla13(),
        ["rprEncodings"] = WireModel.Create(RprEncodingFixtures.Ieee1516Document()),
        ["rprEncodings13"] = WireModel.Create(RprEncodingFixtures.Hla13Document()),
        ["packed"] = WireModel.Create(ExactPackingTests.PackedDocument()),
        ["rpr1"] = WireModel.Create(Rpr1RecordTests.Rpr1Document()),
    };

    private static readonly FomDocument Ship = Hla13Ship();

    private static readonly WireModel ShipModel = WireModel.Create(Ship);

    /// <summary>
    /// Every resolved type of the test models, except those of more than 64 KiB, which take too long to
    /// fill one leaf at a time; the builder and decoder tests cover the element limit.
    /// </summary>
    public static IEnumerable<object[]> ResolvedTypes() =>
        from model in Models
        from type in model.Value.Types
        where type.IsResolved && !(type.FixedSize > 65536)
        select new object[] { model.Key, type.Name };

    /// <summary>The Ship attributes of the HLA 1.3 decode fixture whose member types can be laid out.</summary>
    public static IEnumerable<object[]> Hla13Members() =>
        from name in new[] { "Parts", "Crew", "Names", "Labels", "Callsign", "Alive" }
        select new object[] { name };

    [Theory]
    [MemberData(nameof(ResolvedTypes))]
    public void BuiltValue_WithNoErrors_DecodesWithNoFindingsAndEveryLeafBack(string modelName, string typeName) {
        RoundTrip(Models[modelName].Type(typeName));
    }

    [Theory]
    [MemberData(nameof(Hla13Members))]
    public void BuiltHla13MemberValue_DecodesWithNoFindingsAndEveryLeafBack(string attributeName) {
        RoundTrip(ShipModel.ShipMember(Ship, attributeName));
    }

    [Fact]
    public void ResolvedTypes_CoverEveryKindOfType() {
        var kinds = ResolvedTypes().Select(row => Models[(string)row[0]].Type((string)row[1]).Kind).Distinct();

        Assert.Equal(
            new[] { WireTypeKind.Scalar, WireTypeKind.Enumerated, WireTypeKind.CharacterString, WireTypeKind.Array, WireTypeKind.Record, WireTypeKind.Variant },
            kinds.OrderBy(kind => kind));
    }

    [Fact]
    public void UnverifiedRuleR2a_ABasicTypeOfThreeOctetsBesideOtherBoundaries_LaysOutAsTheDecoderReads() {
        var model = Ieee1516(
            Basic("U24", "24", "Big"),
            Record("Mixed", "A:HLAoctet", "B:HLAinteger16BE", "C:U24"),
            Record("Outer", "A:HLAoctet", "In:Mixed"),
            ArrayType("Outers", "Outer", "2", "HLAfixedArray"),
            ArrayType("U24s", "U24", "Dynamic", "HLAvariableArray"));

        // U24 has boundary 4, so Mixed is 0, 2, 4 (7 octets, boundary 4) wherever it starts.
        Assert.Equal(7, model.Type("Mixed").FixedSize);
        Assert.Equal(11, model.Type("Outer").FixedSize);
        Assert.Equal(6, model.Type("Outer").Resolve(null, "In.B").Offset);
        Assert.Equal(23, model.Type("Outers").FixedSize);
        Assert.Equal(20, model.Type("Outers").Resolve(null, "[1].In.C").Offset);
        Assert.Equal(4, model.Type<WireArrayType>("U24s").FirstElementOffset);

        var octets = new WireValueBuilder(model.Type("Outers"), null).Set("[0].In.B", 2).Set("[1].In.B", 3).Build(out _);
        Assert.Equal(23, octets.Length);
        Assert.Equal(3, octets[19]);
        Assert.Empty(model.Type("Outers").Decode(octets).Findings);
        RoundTrip(model.Type("Outers"));
        RoundTrip(model.Type("U24s"));
    }

    private static void RoundTrip(WireType type) {
        for (var seed = 0; seed < Seeds; seed++) {
            var rootName = seed % 2 == 0 ? null : "Root";
            var builder = new WireValueBuilder(type, rootName);
            var filler = new ValueFiller(builder, seed);
            filler.Fill(type, rootName ?? "");

            var built = new List<WireFinding>();
            var octets = builder.ToBytes(built);

            Assert.DoesNotContain(built, finding => finding.Severity == DiagnosticSeverity.Error);
            if (!filler.LeftLeavesUnset) {
                Assert.Empty(built);
            }

            var result = type.Decode(octets, rootName);
            Assert.Empty(result.Findings);
            Assert.Equal(octets.Length, result.ConsumedLength);
            filler.Check(result.Value);
            if (type.FixedSize is { } fixedSize) {
                Assert.Equal(fixedSize, octets.Length);
            }
        }
    }
}
