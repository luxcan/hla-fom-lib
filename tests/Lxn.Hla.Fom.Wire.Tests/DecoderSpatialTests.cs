using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.DecodeFixtures;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireDecoder on the 60-octet Spatial value: the clean sample and its values, the
/// findings table of docs/wire-design.md, stops, offsets relative to the offset argument and buffer ownership.
/// </summary>
public class DecoderSpatialTests {
    private static readonly WireModel Model = DecodeModel();

    private static WireType Spatial => Model.Type("SpatialVariantStruct");

    [Fact]
    public void Sample_UnverifiedRuleR9_DecodesWithNoFindingsAndEveryOctetAccountedFor() {
        var octets = SpatialSample().ToArray();

        var result = Spatial.Decode(octets, "Spatial");

        Assert.Equal(60, octets.Length);
        Assert.Empty(result.Findings);
        Assert.False(result.HasErrors);
        Assert.Equal(60, result.ConsumedLength);
        var root = result.Value;
        Assert.Equal("Spatial", root.FieldPath);
        Assert.Same(Spatial, root.Type);
        Assert.Equal(0, root.Offset);
        Assert.Equal(60, root.Length);
        Assert.False(root.IsOpaque);
        Assert.Equal("SpatialFPW", root.Alternative!.Name);
    }

    [Fact]
    public void Sample_UnverifiedRuleR9_ChildrenAreTheDiscriminantThenThePayloadFieldsAtTheirOffsets() {
        var root = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value;

        Assert.Equal(
            new[] {
                "Spatial.DeadReckoningAlgorithm@0+1",
                "Spatial.WorldLocation@8+24",
                "Spatial.IsFrozen@32+1",
                "Spatial.Orientation@36+12",
                "Spatial.VelocityVector@48+12",
            },
            root.Children.Select(child => $"{child.FieldPath}@{child.Offset}+{child.Length}"));
    }

    [Fact]
    public void Sample_ValuesReadByPath() {
        var root = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value;

        Assert.Equal(X, root.Number("Spatial.WorldLocation.X"));
        Assert.Equal(Y, root.Number("Spatial.WorldLocation.Y"));
        Assert.Equal(Z, root.Number("Spatial.WorldLocation.Z"));
        Assert.Equal(0.5, root.Number("Spatial.Orientation.Psi"));
        Assert.Equal(-1.25, root.Number("Spatial.Orientation.Theta"));
        Assert.Equal(0.25, root.Number("Spatial.VelocityVector.ZVelocity"));
        Assert.Equal("-2500000", root.Find("Spatial.WorldLocation.X").GetDisplayText());
        Assert.Equal("1234.5", root.Find("Spatial.WorldLocation.Y").GetDisplayText());
        Assert.Equal("-2.5", root.Find("Spatial.VelocityVector.YVelocity").GetDisplayText());
    }

    [Fact]
    public void Sample_UnverifiedRuleR4_TheDiscriminantIsAnEnumerationValueReadAsItsRepresentation() {
        var discriminant = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value.Find("Spatial.DeadReckoningAlgorithm");

        Assert.Equal("DRM_FPW", discriminant.Enumerator!.Name);
        Assert.True(discriminant.TryGetInt64(out var value));
        Assert.Equal(2, value);
        Assert.Equal("2", discriminant.GetDisplayText());
    }

    [Fact]
    public void Sample_IsFrozenIsAnRprBooleanEnumeration() {
        var isFrozen = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value.Find("Spatial.IsFrozen");

        Assert.Equal("RPRboolean", isFrozen.Type.Name);
        Assert.Equal("False", isFrozen.Enumerator!.Name);
        Assert.Equal("0", isFrozen.GetDisplayText());
    }

    [Fact]
    public void Sample_WithoutARootName_PathsAreRelative() {
        var result = WireDecoder.Decode(Spatial, SpatialSample().ToArray());

        Assert.Equal("", result.Value.FieldPath);
        Assert.Equal("WorldLocation.X", result.Value.Find("WorldLocation.X").FieldPath);
        Assert.Equal(X, result.Value.Number("WorldLocation.X"));
    }

    [Fact]
    public void Sample_FieldsAreFoundRelativeToANodeOrByTheirFullPath() {
        var root = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value;
        var location = root.Find("Spatial.WorldLocation");

        Assert.Same(location.Find("Z"), location.Find("Spatial.WorldLocation.Z"));
        Assert.Same(root.Find("worldlocation.z"), root.Find("SPATIAL.WorldLocation.Z"));
        Assert.Same(root, root.Find(""));
        Assert.Same(root, root.Find("Spatial"));
        Assert.False(root.TryFind("Spatial.WorldLocation.W", out _));
        Assert.False(root.TryFind("Spatial.WorldLocation[0]", out _));
        Assert.False(root.TryFind("Spatial..X", out _));
    }

    // ------------------------------------------------------------- the design's findings table

    [Fact]
    public void FiftyNineOctets_IsTooShortAtTheLastVelocityAndStops() {
        var octets = SpatialSample().ToArray().Take(59).ToArray();

        var result = Spatial.Decode(octets, "Spatial");

        var finding = result.Single(WireFindingKind.TooShort);
        finding.AssertAt(56, 4, "Spatial.VelocityVector.ZVelocity");
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal("4 octets", finding.Expected);
        Assert.Equal("3 octets", finding.Actual);
        Assert.Equal("HLAfloat32BE", finding.TypeName);
        Assert.True(result.HasErrors);
        Assert.Equal(59, result.ConsumedLength);
    }

    [Fact]
    public void FiftyNineOctets_TheItemWhereItStoppedIsOneOpaqueValueToTheEnd() {
        var result = Spatial.Decode(SpatialSample().ToArray().Take(59).ToArray(), "Spatial");

        var opaque = result.Value.LastLeaf();
        Assert.True(opaque.IsOpaque);
        Assert.Equal("Spatial.VelocityVector.ZVelocity", opaque.FieldPath);
        Assert.Equal(56, opaque.Offset);
        Assert.Equal(3, opaque.Length);
        Assert.False(opaque.TryGetDouble(out _));
        Assert.Equal("3e8000", opaque.GetDisplayText());
        Assert.Equal(59, result.Value.Length);
        Assert.Equal(11, result.Value.Find("Spatial.VelocityVector").Length);
    }

    [Fact]
    public void SixtyFourOctets_HasTrailingBytesOnTheRoot() {
        var octets = SpatialSample().Zeros(4).ToArray();

        var result = Spatial.Decode(octets, "Spatial");

        var finding = result.Single(WireFindingKind.TrailingBytes);
        finding.AssertAt(60, 4, "Spatial");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal("60 octets", finding.Expected);
        Assert.Equal("64 octets", finding.Actual);
        Assert.False(result.HasErrors);
        Assert.Equal(60, result.ConsumedLength);
        Assert.Equal(60, result.Value.Length);
    }

    [Fact]
    public void NonZeroPaddingAfterTheDiscriminant_UnverifiedRuleR9_BelongsToTheFirstPayloadField() {
        var octets = SpatialSample().ToArray();
        octets[3] = 0x7F;

        var result = Spatial.Decode(octets, "Spatial");

        var finding = result.Single(WireFindingKind.NonZeroPadding);
        finding.AssertAt(1, 7, "Spatial.WorldLocation");
        Assert.Equal("00000000000000", finding.Expected);
        Assert.Equal("00007f00000000", finding.Actual);
        Assert.Equal("WorldLocationStruct", finding.TypeName);
        Assert.Equal(X, result.Value.Number("Spatial.WorldLocation.X"));
    }

    [Fact]
    public void NonZeroPaddingInsideThePayload_UnverifiedRuleR6_BelongsToTheFieldAfterIt() {
        var octets = SpatialSample().ToArray();
        octets[34] = 0x7F;

        var result = Spatial.Decode(octets, "Spatial");

        var finding = result.Single(WireFindingKind.NonZeroPadding);
        finding.AssertAt(33, 3, "Spatial.Orientation");
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Equal("000000", finding.Expected);
        Assert.Equal("007f00", finding.Actual);
        Assert.Equal("OrientationStruct", finding.TypeName);
        Assert.Equal(36, result.Value.Find("Spatial.Orientation").Offset);
        Assert.Equal(0.5, result.Value.Number("Spatial.Orientation.Psi"));
    }

    [Fact]
    public void UnknownDiscriminant_WithHlaOther_IsEnumValueNotInFomAndSelectsHlaOther() {
        var octets = new OctetWriter().Octet(12).Zeros(7).ToArray();

        var result = Model.Type("Movement").Decode(octets, "Ferry");

        var finding = result.Single(WireFindingKind.EnumValueNotInFom);
        finding.AssertAt(0, 1, "Ferry.Kind");
        Assert.Equal("12", finding.Actual);
        Assert.Equal("Unknown=0, Moored=1, Towed=2, Adrift=3, Sailing=4", finding.Expected);
        Assert.True(result.Value.Alternative!.IsOther);
        Assert.Null(result.Value.Find("Ferry.Kind").Enumerator);
        Assert.Equal(8, result.ConsumedLength);
    }

    [Fact]
    public void UnknownDiscriminant_WithoutHlaOther_IsEnumValueNotInFomThenNoMatchingAlternative() {
        var octets = SpatialSample().ToArray();
        octets[0] = 0x0C;

        var result = Spatial.Decode(octets, "Spatial");

        Assert.Equal(new[] { WireFindingKind.EnumValueNotInFom, WireFindingKind.NoMatchingAlternative }, result.Findings.Select(finding => finding.Kind));
        Assert.Equal(
            "Other=0, Static=1, DRM_FPW=2, DRM_RPW=3, DRM_RVW=4, DRM_FVW=5, DRM_FPB=6, DRM_RPB=7, DRM_RVB=8, DRM_FVB=9",
            result.Findings[0].Expected);
        var noMatch = result.Findings[1];
        noMatch.AssertAt(0, 1, "Spatial.DeadReckoningAlgorithm");
        Assert.Equal(DiagnosticSeverity.Error, noMatch.Severity);
        Assert.Equal("12", noMatch.Actual);
        Assert.Equal("DeadReckoningAlgorithmEnum8", noMatch.TypeName);
        Assert.Equal(60, result.ConsumedLength);
    }

    [Fact]
    public void UnknownDiscriminant_WithoutHlaOther_KeepsTheDiscriminantAndTheRestIsOpaque() {
        var octets = SpatialSample().ToArray();
        octets[0] = 0x0C;

        var root = Spatial.Decode(octets, "Spatial").Value;

        Assert.Null(root.Alternative);
        Assert.Equal(2, root.Children.Count);
        Assert.Equal("Spatial.DeadReckoningAlgorithm", root.Children[0].FieldPath);
        var rest = root.Children[1];
        Assert.True(rest.IsOpaque);
        Assert.Equal(1, rest.Offset);
        Assert.Equal(59, rest.Length);
        Assert.Equal(60, root.Length);
    }

    [Fact]
    public void NoTrailingBytesFollowAStop() {
        var octets = SpatialSample().Zeros(4).ToArray();
        octets[0] = 0x0C;

        var result = Spatial.Decode(octets, "Spatial");

        Assert.DoesNotContain(result.Findings, finding => finding.Kind == WireFindingKind.TrailingBytes);
        Assert.Equal(64, result.ConsumedLength);
    }

    // ------------------------------------------------------------- ranges and ownership

    [Fact]
    public void Offsets_UnverifiedRuleR1_AreRelativeToTheOffsetArgument() {
        var sample = SpatialSample().ToArray();
        sample[3] = 0x7F;
        var buffer = new OctetWriter().Octets(0xAA, 0xBB, 0xCC).Octets(sample).Octets(0xDD).ToArray();

        var result = WireDecoder.Decode(Spatial, buffer, 3, 60, "Spatial");

        result.Single(WireFindingKind.NonZeroPadding).AssertAt(1, 7, "Spatial.WorldLocation");
        Assert.Equal(8, result.Value.Find("Spatial.WorldLocation.X").Offset);
        Assert.Equal(X, result.Value.Number("Spatial.WorldLocation.X"));
        Assert.Equal(sample, result.Value.GetBytes());
    }

    [Fact]
    public void ValidateOffsets_UnverifiedRuleR1_AreRelativeToTheOffsetArgumentToo() {
        var sample = SpatialSample().ToArray();
        sample[3] = 0x7F;
        var buffer = new OctetWriter().Octets(0xAA, 0xBB, 0xCC).Octets(sample).Octets(0xDD).ToArray();
        var findings = new System.Collections.Generic.List<WireFinding>();

        Assert.True(WireDecoder.Validate(Spatial, buffer, 3, 60, "Spatial", findings));

        Assert.Single(findings).AssertAt(1, 7, "Spatial.WorldLocation");
    }

    [Fact]
    public void TheTreeNeverReferencesTheCallersBuffer() {
        var buffer = SpatialSample().ToArray();
        var result = WireDecoder.Decode(Spatial, buffer, 0, buffer.Length, "Spatial");

        Array.Clear(buffer, 0, buffer.Length);

        Assert.Equal(X, result.Value.Number("Spatial.WorldLocation.X"));
        Assert.Equal(SpatialSample().ToArray(), result.Value.GetBytes());
    }

    [Fact]
    public void GetBytesReturnsACopy() {
        var location = Spatial.Decode(SpatialSample().ToArray(), "Spatial").Value.Find("Spatial.WorldLocation.X");

        location.GetBytes()[0] = 0;

        Assert.Equal(X, location.Number(""));
    }
}
