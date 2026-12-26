using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The thread-safety and determinism contracts in the XML docs: one model read from many threads,
/// shared choices, and the same input giving the same output from the decoder and the builder.
/// </summary>
public class ContractTests {
    private static readonly WireModel Model = DecodeModel();

    private static readonly WireChoices FpwChoices = WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW").WithCount("Arr", 3);

    [Fact]
    public void OneModel_UnverifiedRuleR9_ReadFromManyThreadsGivesTheSameAnswersEverywhere() {
        var spatial = Model.Type("SpatialVariantStruct");
        var samples = Model.Type("SamplesThenOctet");
        var expectedTypes = Model.Types.Select(type => type.Name + " " + type.Signature).ToList();

        var answers = new string[1000];
        Parallel.For(0, answers.Length, round => {
            Assert.True(Model.TryGetType("spatialvariantstruct", out var type));
            Assert.True(spatial.TryResolvePath("Spatial", "Spatial.WorldLocation.Y", FpwChoices, out var location, out _));
            Assert.True(spatial.TryGetEncodedSize("Spatial", FpwChoices, out var size, out _));
            Assert.False(samples.TryResolvePath("S", "S.Tail", FpwChoices, out _, out var error));
            Assert.Equal(expectedTypes, Model.Types.Select(t => t.Name + " " + t.Signature));
            answers[round] = $"{type!.Name} {location!.Offset} {size} {error!.Code} {FpwChoices}";
        });

        Assert.Single(answers.Distinct());
        Assert.Equal("SpatialVariantStruct 16 60 WIRE4008 ARR#3;SPATIAL=DRM_FPW", answers[0]);
    }

    [Fact]
    public void Decode_SameOctetsTwice_GivesTheSameTreeAndFindings() {
        var spatial = Model.Type("SpatialVariantStruct");
        var octets = SpatialSample().ToArray();
        octets[3] = 1;

        var first = spatial.Decode(octets, "Spatial");
        var second = spatial.Decode(octets, "Spatial");

        Assert.Equal(Dump(first.Value), Dump(second.Value));
        Assert.Equal(first.Findings.Select(f => f.ToString()), second.Findings.Select(f => f.ToString()));
        Assert.NotEmpty(first.Findings);
    }

    [Fact]
    public void ToBytes_CalledAgain_GivesTheSameFindingsInTheSameOrder() {
        var builder = new WireValueBuilder(Model.Type("SpatialVariantStruct"), "Spatial", FpwChoices).Set("Spatial.WorldLocation.X", X);

        var first = builder.Build(out var firstFindings);
        var second = builder.Build(out var secondFindings);

        Assert.Equal(first, second);
        Assert.Equal(firstFindings.Select(f => f.ToString()), secondFindings.Select(f => f.ToString()));
        Assert.Equal(9, firstFindings.Count);
    }

    private static List<string> Dump(WireValue value) {
        var lines = new List<string>();
        Walk(value);
        return lines;

        void Walk(WireValue node) {
            lines.Add($"{node.FieldPath} {node.Offset}+{node.Length} {node.IsOpaque} {node.GetDisplayText()}");
            foreach (var child in node.Children) {
                Walk(child);
            }
        }
    }
}
