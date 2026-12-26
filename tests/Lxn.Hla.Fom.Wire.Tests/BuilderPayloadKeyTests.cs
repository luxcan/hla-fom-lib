using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.BuildFixtures;
using static Lxn.Hla.Fom.Wire.Tests.PathFixtures;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireValueBuilder with a non-record payload addressed by an enumerator other than the one chosen:
/// choices and counts below it are keyed by the chosen enumerator, as TryResolvePath, the size
/// computation and the decoder key them.
/// </summary>
public class BuilderPayloadKeyTests {
    private static readonly WireModel Paths = PathModel();

    /// <summary>Nested with Horn chosen, its inner Signal with Lamp chosen and 1.5 in it.</summary>
    private static readonly byte[] NestedLamp = new OctetWriter().Octet(1).Zeros(3).Octet(3).Zeros(3).Float32(1.5f).ToArray();

    [Fact]
    public void ChoiceBelowAPayloadAddressedByAnotherEnumerator_IsUsedBySetAndLayout() {
        var octets = new WireValueBuilder(Paths.Type("Nested"), null)
            .Choose("", "Horn")
            .Choose("LongHorn", "Lamp")
            .Set("LongHorn.Lamp", 1.5)
            .Clean();

        Assert.Equal(NestedLamp, octets);
        var result = Paths.Type("Nested").Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal(1.5, result.Value.Number("Horn.Lamp"));
    }

    [Fact]
    public void ChoiceGivenUpFrontUnderTheChosenEnumerator_ReachesAPayloadAddressedByAnotherOne() {
        var octets = new WireValueBuilder(Paths.Type("Nested"), null, Choose("=Horn", "horn=Lamp"))
            .Set("LongHorn.Lamp", 1.5)
            .Clean();

        Assert.Equal(NestedLamp, octets);
    }

    [Fact]
    public void ChoiceGivenUpFrontUnderAnotherEnumerator_IsMissingForSetAndLayoutAlike() {
        var builder = new WireValueBuilder(Paths.Type("Nested"), null, Choose("=Horn", "LongHorn=Lamp"));

        var error = Fails(builder.TrySet("LongHorn.Lamp", 1.5, out var finding), finding, WireFindingKind.VariantChoiceRequired);
        var octets = builder.Build(out var findings);

        Assert.Equal("LongHorn", error.FieldPath);
        Assert.Equal(new byte[] { 1, 0, 0, 0 }, octets);
        var missing = Assert.Single(findings);
        Assert.Equal(WireFindingKind.VariantChoiceRequired, missing.Kind);
        Assert.Equal("Horn", missing.FieldPath);
    }

    [Fact]
    public void CountBelowAPayloadAddressedByAnotherEnumerator_IsUsedBySetAndLayout() {
        var builder = new WireValueBuilder(Paths.Type("Listing"), null).Choose("", "Horn").Count("LongHorn", 2).Set("LongHorn[1]", 2.0);

        Fails(builder.TrySet("LongHorn[2]", 3.0, out var error), error, WireFindingKind.IndexOutOfRange);
        var octets = builder.Build(out var findings);

        Assert.Equal(new OctetWriter().Octet(1).Zeros(7).Int32(2).Zeros(4).Float64(0).Float64(2.0).ToArray(), octets);
        Assert.Equal(new[] { "Horn[0]" }, findings.UnsetPaths());
        var result = Paths.Type("Listing").Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal(2.0, result.Value.Number("Horn[1]"));
    }
}
