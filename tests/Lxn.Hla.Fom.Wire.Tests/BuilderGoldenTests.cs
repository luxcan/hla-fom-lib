using System.Collections.Generic;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.BuildFixtures;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireValueBuilder on golden values: the 60-octet Spatial value and the
/// EntityIdentifier, EntityType and Marking values, each built by path and decoded back.
/// </summary>
public class BuilderGoldenTests {
    private static readonly WireModel Model = RprFixtures.RprModel();

    private static WireType Spatial => Model.Type("SpatialVariantStruct");

    /// <summary>The variant choices, a dictionary passed straight in.</summary>
    private static WireChoices SpatialChoices => WireChoices.FromAlternatives(new Dictionary<string, string> { ["Spatial"] = "DRM_FPW" });

    [Fact]
    public void Spatial_UnverifiedRuleR9_WorldLocationWithDrmFpwGivesTheSixtyOctetSample() {
        var builder = new WireValueBuilder(Spatial, "Spatial", SpatialChoices)
            .Set("Spatial.WorldLocation.X", X)
            .Set("Spatial.WorldLocation.Y", Y)
            .Set("Spatial.WorldLocation.Z", Z);

        var octets = builder.Build(out var findings);

        var expected = new OctetWriter().Octet(2).Zeros(7).Float64(X).Float64(Y).Float64(Z).Zeros(28).ToArray();
        Assert.Equal(expected, octets);
        Assert.Equal(60, octets.Length);
        Assert.Equal(
            new[] {
                "Spatial.IsFrozen",
                "Spatial.Orientation.Psi",
                "Spatial.Orientation.Theta",
                "Spatial.Orientation.Phi",
                "Spatial.VelocityVector.XVelocity",
                "Spatial.VelocityVector.YVelocity",
                "Spatial.VelocityVector.ZVelocity",
            },
            findings.UnsetPaths());
    }

    [Fact]
    public void Spatial_UnverifiedRuleR9_EveryFieldSetGivesTheSampleByteForByteAndDecodesClean() {
        var builder = new WireValueBuilder(Spatial, "Spatial", SpatialChoices)
            .Set("Spatial.WorldLocation.X", X)
            .Set("Spatial.WorldLocation.Y", Y)
            .Set("Spatial.WorldLocation.Z", Z)
            .Set("Spatial.IsFrozen", false)
            .Set("Spatial.Orientation.Psi", 0.5)
            .Set("Spatial.Orientation.Theta", -1.25)
            .Set("Spatial.Orientation.Phi", 3.0)
            .Set("Spatial.VelocityVector.XVelocity", 10.0)
            .Set("Spatial.VelocityVector.YVelocity", -2.5)
            .Set("Spatial.VelocityVector.ZVelocity", 0.25);

        var octets = builder.Clean();

        Assert.Equal(SpatialSample().ToArray(), octets);
        var result = Spatial.Decode(octets, "Spatial");
        Assert.Empty(result.Findings);
        Assert.Equal(X, result.Value.Number("Spatial.WorldLocation.X"));
        Assert.Equal("DRM_FPW", result.Value.Find("Spatial.DeadReckoningAlgorithm").Enumerator!.Name);
    }

    [Fact]
    public void Spatial_ChoiceMadeByCall_WritesTheSameDiscriminantAsAChoiceGivenUpFront() {
        var chosenLater = new WireValueBuilder(Spatial, "Spatial").Choose("Spatial", "drm_fpw").Set("Spatial.WorldLocation.X", X);
        var chosenFirst = new WireValueBuilder(Spatial, "Spatial", SpatialChoices).Set("Spatial.WorldLocation.X", X);

        Assert.Equal(chosenFirst.Build(out _), chosenLater.Build(out _));
    }

    [Fact]
    public void EntityIdentifier_GoldenValue() {
        var builder = new WireValueBuilder(Model.Type("EntityIdentifierStruct"), "EntityIdentifier")
            .Set("EntityIdentifier.FederateIdentifier.SiteID", 1)
            .Set("EntityIdentifier.FederateIdentifier.ApplicationID", 1)
            .Set("EntityIdentifier.EntityNumber", 101);

        var octets = builder.Clean();

        Assert.Equal("000100010065", Hex(octets));
        Assert.Empty(Model.Type("EntityIdentifierStruct").Decode(octets, "EntityIdentifier").Findings);
    }

    [Fact]
    public void EntityType_GoldenValue() {
        var builder = new WireValueBuilder(Model.Type("EntityTypeStruct"), null)
            .Set("EntityKind", 1)
            .Set("Domain", 1)
            .Set("CountryCode", 225)
            .Set("Category", 1)
            .Set("Subcategory", 1)
            .Set("Specific", 0)
            .Set("Extra", 0);

        var octets = builder.Clean();

        Assert.Equal("010100e101010000", Hex(octets));
        Assert.Empty(Model.Type("EntityTypeStruct").Decode(octets).Findings);
    }

    [Fact]
    public void Marking_GoldenValue_IsSetAsOctets() {
        var builder = new WireValueBuilder(Model.Type("MarkingStruct"), "Marking")
            .Enumerator("Marking.MarkingEncodingType", "ASCII")
            .Octets("Marking.MarkingData", new OctetWriter().Latin1("HARBOUR-001").ToArray());

        var octets = builder.Clean();

        Assert.Equal("01484152424f55522d303031", Hex(octets));
        var value = Model.Type("MarkingStruct").Decode(octets, "Marking").Value;
        Assert.Equal("484152424f55522d303031", value.Find("Marking.MarkingData").GetDisplayText());
    }

    /// <summary>The elements of the marking are octets, not characters, whatever its encoding type says.</summary>
    [Fact]
    public void Marking_TextIsWire5002() {
        var builder = new WireValueBuilder(Model.Type("MarkingStruct"), null);

        Fails(builder.TrySetText("MarkingData", "AB", out var error), error, WireFindingKind.WrongValueKind);
    }

    [Fact]
    public void TextIntoAFixedArrayOfCharacters_ShorterThanTheArray_IsPaddedWithNuls() {
        var hull = Ieee1516(ArrayType("HullText", "HLAASCIIchar", "11", "HLAfixedArray")).Type("HullText");

        var octets = new WireValueBuilder(hull, null).Text("", "AB").Clean();

        Assert.Equal("4142" + new string('0', 18), Hex(octets));
        var value = hull.Decode(octets).Value;
        Assert.Equal("AB", value.GetDisplayText());
        Assert.True(value.TryGetText(out var text));
        Assert.Equal("AB" + new string('\0', 9), text);
    }
}
