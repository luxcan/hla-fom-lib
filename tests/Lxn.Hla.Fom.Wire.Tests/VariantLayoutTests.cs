using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Variant records: discriminants, alternatives, payload placement (R9) and their findings.</summary>
public class VariantLayoutTests {
    [Fact]
    public void Spatial_UnverifiedRuleR9_HasPayloadBoundary8AndThePayloadAt8() {
        var model = RprFixtures.SpatialModel();

        var spatial = model.Type<WireVariantType>("SpatialVariantStruct");
        Assert.Equal(WireTypeKind.Variant, spatial.Kind);
        Assert.Equal("DeadReckoningAlgorithm", spatial.DiscriminantName);
        Assert.Same(model.Type("DeadReckoningAlgorithmEnum8"), spatial.DiscriminantType);
        Assert.Equal(8, spatial.PayloadBoundary);
        Assert.All(spatial.Alternatives, alternative => Assert.Equal(8, alternative.PayloadOffset));
        Assert.Equal(8, spatial.Boundary);
        Assert.Null(spatial.FixedSize);
        Assert.Equal(1, spatial.MinimumSize);
        Assert.Equal(WireAssumptions.UnverifiedLayoutRule, spatial.Assumptions);
        Assert.True(spatial.IsResolved);
        Assert.Empty(model.Findings);

        Assert.True(spatial.TryGetAlternative("DRM_FPW", out var fpw));
        Assert.Equal(60, fpw!.PayloadOffset + fpw.Type!.FixedSize);
    }

    [Fact]
    public void Variant_UnverifiedRuleR9_ChosenAlternativeWithASmallerBoundaryStillStartsAtTheLargest() {
        var model = Ieee1516(
            Enumerated("Shape", "HLAoctet", "Small=0", "Large=1"),
            Variant("Sized", "Which", "Shape", "Narrow=Small:HLAinteger16BE", "Wide=Large:HLAfloat64BE"));

        var sized = model.Type<WireVariantType>("Sized");
        Assert.True(sized.TryGetAlternative("Small", out var narrow));
        Assert.Equal(2, narrow!.Type!.Boundary);
        Assert.Equal(8, narrow.PayloadOffset);
        Assert.Equal(8, sized.PayloadBoundary);
        Assert.Equal(8, sized.Boundary);
    }

    [Fact]
    public void Variant_UnverifiedRuleR9_HlaOtherPayloadWidensThePayloadBoundary() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1"),
            Variant("Tagged", "Mode", "Mode", "Short=A:HLAinteger16BE", "Rest=HLAother:HLAfloat64BE"));

        var tagged = model.Type<WireVariantType>("Tagged");
        Assert.Equal(8, tagged.PayloadBoundary);
        Assert.All(tagged.Alternatives, alternative => Assert.Equal(8, alternative.PayloadOffset));
        Assert.Equal(8, tagged.Boundary);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Variant_UnverifiedRuleR9_AlternativeNoValueSelectsStillWidensThePayloadBoundary() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1"),
            Variant("Tagged", "Mode", "Mode", "Short=A:HLAinteger16BE", "Wide=Bogus:HLAfloat64BE"));

        var tagged = model.Type<WireVariantType>("Tagged");
        var wide = tagged.Alternatives[1];
        Assert.Empty(wide.EnumeratorNames);
        Assert.Empty(wide.DiscriminantValues);
        Assert.Equal(8, tagged.PayloadBoundary);
        Assert.Equal(8, tagged.Alternatives[0].PayloadOffset);
        model.SingleFinding(WireFindingKind.InconsistentDefinition, "Tagged");
    }

    [Fact]
    public void Variant_UnverifiedRuleR9_OnlyNoDataAlternatives_PadToOne() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAinteger16BE", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Down=Off:", "Up=On:NA"));

        var toggle = model.Type<WireVariantType>("Switch");
        Assert.Equal(1, toggle.PayloadBoundary);
        Assert.Equal(2, toggle.Alternatives[0].PayloadOffset);
        Assert.Equal(2, toggle.Boundary);
        Assert.All(toggle.Alternatives, alternative => Assert.Null(alternative.Type));
    }

    [Fact]
    public void Alternatives_MapTheirEnumeratorsToValuesAndHlaOtherIsTheDefault() {
        var movement = DecodeFixtures.DecodeModel().Type<WireVariantType>("Movement");

        Assert.Equal(new[] { "AtRest", "Moving", "Rest" }, movement.Alternatives.Select(a => a.Name));
        var moving = movement.Alternatives[1];
        Assert.Equal(new[] { "Towed", "Sailing" }, moving.EnumeratorNames);
        Assert.Equal(new long[] { 2, 4 }, moving.DiscriminantValues);
        Assert.False(moving.IsOther);
        var other = movement.Alternatives[2];
        Assert.True(other.IsOther);
        Assert.Same(other, movement.OtherAlternative);
        Assert.Empty(other.EnumeratorNames);
        Assert.Empty(other.DiscriminantValues);
        Assert.Null(other.Type);
    }

    [Fact]
    public void TryGetAlternative_ByNameOrValue_FallsBackToHlaOther() {
        var movement = DecodeFixtures.DecodeModel().Type<WireVariantType>("Movement");

        Assert.True(movement.TryGetAlternative("sailing", out var byName));
        Assert.Equal("Moving", byName!.Name);
        Assert.True(movement.TryGetAlternative(1, out var byValue));
        Assert.Equal("AtRest", byValue!.Name);
        Assert.True(movement.TryGetAlternative("Adrift", out var unclaimed));
        Assert.Same(movement.OtherAlternative, unclaimed);
        Assert.True(movement.TryGetAlternative(99, out var unknownValue));
        Assert.Same(movement.OtherAlternative, unknownValue);
        Assert.False(movement.TryGetAlternative("Dredging", out var notAnEnumerator));
        Assert.Null(notAnEnumerator);
    }

    [Fact]
    public void TryGetAlternative_WithoutHlaOther_IsFalseForAnUnclaimedEnumerator() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Up=On:HLAinteger32BE"));

        var toggle = model.Type<WireVariantType>("Switch");
        Assert.Null(toggle.OtherAlternative);
        Assert.False(toggle.TryGetAlternative("Off", out _));
        Assert.False(toggle.TryGetAlternative(0, out _));
        Assert.True(toggle.TryGetAlternative(1, out _));
    }

    [Fact]
    public void TryGetAlternative_NullName_Throws() {
        var spatial = RprFixtures.SpatialModel().Type<WireVariantType>("SpatialVariantStruct");

        var exception = Assert.Throws<ArgumentNullException>(() => spatial.TryGetAlternative(null!, out _));
        Assert.Equal("enumeratorName", exception.ParamName);
    }

    // ------------------------------------------------------------------ encodings (WIRE1002)

    [Fact]
    public void Variant_OtherEncoding_IsUnresolvedWithUnsupportedEncoding() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            new VariantRecordDataType("Switch", "Mode", "Mode", "TaggedUnion", alternatives: new[] { new VariantAlternative("Up", "On", "HLAoctet") }));

        Assert.Equal(WireFindingKind.UnsupportedEncoding, model.Type<WireUnresolvedType>("Switch").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedEncoding, "Switch");
    }

    [Fact]
    public void Variant_BlankEncoding_IsLaidOut() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            new VariantRecordDataType("Switch", "Mode", "Mode", null, alternatives: new[] { new VariantAlternative("Up", "On", "HLAoctet") }));

        Assert.IsType<WireVariantType>(model.Type("Switch"));
        Assert.Empty(model.Findings);
    }

    // ---------------------------------------------------------------- discriminants (WIRE1006)

    [Theory]
    [InlineData("HLAfloat32BE")]
    [InlineData("HLAASCIIstring")]
    [InlineData("HLAoctet")]
    [InlineData("NA")]
    [InlineData(null)]
    public void Variant_DiscriminantNotAnEnumerationOrInteger_IsUnresolvedWithInvalidDiscriminant(string? discriminantType) {
        var model = Ieee1516(Variant("Switch", "Mode", discriminantType, "Up=1:HLAoctet"));

        Assert.Equal(WireFindingKind.InvalidDiscriminant, model.Type<WireUnresolvedType>("Switch").Reason);
        var finding = model.SingleFinding(WireFindingKind.InvalidDiscriminant, "Switch");
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
    }

    [Fact]
    public void Variant_DiscriminantEnumerationWithUnknownValues_IsUnresolvedWithInvalidDiscriminant() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off", "On=1"),
            Variant("Switch", "Mode", "Mode", "Up=On:HLAoctet"));

        Assert.Equal(WireFindingKind.InvalidDiscriminant, model.Type<WireUnresolvedType>("Switch").Reason);
        Assert.Equal(
            new[] { WireFindingKind.EnumeratorValuesUnknown, WireFindingKind.InvalidDiscriminant },
            model.Findings.Select(f => f.Kind));
    }

    [Fact]
    public void Variant_IntegerDiscriminant_ReadsEnumeratorNamesAsDecimalValues() {
        var model = Ieee1516(Variant("Tagged", "Tag", "HLAinteger16BE", "Short=1, 2:HLAinteger16BE", "Long=3:HLAfloat64BE", "Rest=HLAother:"));

        var tagged = model.Type<WireVariantType>("Tagged");
        Assert.Equal(new long[] { 1, 2 }, tagged.Alternatives[0].DiscriminantValues);
        Assert.True(tagged.TryGetAlternative("3", out var longAlternative));
        Assert.Equal("Long", longAlternative!.Name);
        Assert.Equal(8, tagged.PayloadBoundary);
        Assert.Equal(8, longAlternative.PayloadOffset);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Variant_UndefinedDiscriminant_IsUnresolvedForThatReasonWithOneFinding() {
        var model = Ieee1516(Variant("Switch", "Mode", "Mode", "Up=On:HLAoctet"));

        Assert.Equal(WireFindingKind.UndefinedDataType, model.Type<WireUnresolvedType>("Switch").Reason);
        model.SingleFinding(WireFindingKind.UndefinedDataType, "Mode");
    }

    // --------------------------------------------------------------- alternatives (WIRE1007)

    [Fact]
    public void Alternative_NamingAnEnumeratorTheDiscriminantLacks_IsIgnoredWithInconsistentDefinition() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Up=On, Sideways:HLAoctet"));

        var up = Assert.Single(model.Type<WireVariantType>("Switch").Alternatives);
        Assert.Equal(new[] { "On" }, up.EnumeratorNames);
        var finding = model.SingleFinding(WireFindingKind.InconsistentDefinition, "Switch");
        Assert.Contains("Sideways", finding.Message);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.False(model.HasErrors);
    }

    [Fact]
    public void Alternatives_ClaimingOneEnumeratorTwice_GiveItToTheFirstWithInconsistentDefinition() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "First=On:HLAoctet", "Second=ON, Off:HLAinteger32BE"));

        var toggle = model.Type<WireVariantType>("Switch");
        Assert.Equal(new[] { "Off" }, toggle.Alternatives[1].EnumeratorNames);
        Assert.True(toggle.TryGetAlternative("On", out var on));
        Assert.Equal("First", on!.Name);
        model.SingleFinding(WireFindingKind.InconsistentDefinition, "Switch");
    }

    [Fact]
    public void Alternatives_ClaimingOneValueThroughTwoEnumerators_GiveItToTheFirstWithInconsistentDefinition() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1", "B=1", "C=2"),
            Variant("Switch", "Mode", "Mode", "X=A:HLAoctet", "Y=B, C:HLAinteger32BE"));

        var toggle = model.Type<WireVariantType>("Switch");
        var y = toggle.Alternatives[1];
        Assert.Equal(new[] { "C" }, y.EnumeratorNames);
        Assert.Equal(new long[] { 2 }, y.DiscriminantValues);
        Assert.True(toggle.TryGetAlternative(1, out var byValue));
        Assert.Equal("X", byValue!.Name);
        Assert.True(toggle.TryGetAlternative("B", out var byAlias));
        Assert.Equal("X", byAlias!.Name);
        var finding = model.SingleFinding(WireFindingKind.InconsistentDefinition, "Switch");
        Assert.Contains("'B'", finding.Message);
        Assert.Contains("'X'", finding.Message);
    }

    [Fact]
    public void Alternative_ClaimingTwoEnumeratorsOfOneValue_KeepsBothNamesAndTheValueOnce() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1", "B=1", "C=2"),
            Variant("Switch", "Mode", "Mode", "X=A, B:HLAoctet", "Y=C:HLAinteger32BE"));

        var x = model.Type<WireVariantType>("Switch").Alternatives[0];
        Assert.Equal(new[] { "A", "B" }, x.EnumeratorNames);
        Assert.Equal(new long[] { 1 }, x.DiscriminantValues);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Alternatives_SecondHlaOtherOrHlaOtherWithOtherNames_AreInconsistentDefinitions() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Rest=HLAother, On:HLAoctet", "More=HLAother:"));

        var toggle = model.Type<WireVariantType>("Switch");
        Assert.Equal("Rest", toggle.OtherAlternative!.Name);
        Assert.Empty(toggle.Alternatives[0].EnumeratorNames);
        Assert.Equal(2, model.Findings.Count(f => f.Kind == WireFindingKind.InconsistentDefinition));
    }

    [Fact]
    public void Alternative_RangeNotation_IsUnresolvedWithUnsupportedConstruct() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "Low=1", "High=2"),
            Variant("Switch", "Mode", "Mode", "Up=[Low..High]:HLAoctet"));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Switch").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Switch");
    }

    [Fact]
    public void Alternative_WithAnUndefinedPayload_KeepsTheVariantButNotResolved() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Switch", "Mode", "Mode", "Up=On:Fathoms"));

        var toggle = model.Type<WireVariantType>("Switch");
        Assert.False(toggle.IsResolved);
        Assert.IsType<WireUnresolvedType>(toggle.Alternatives[0].Type);
        model.SingleFinding(WireFindingKind.UndefinedDataType, "Fathoms");
    }

    // -------------------------------------------------------------------- tail position

    [Fact]
    public void Variant_WithALengthFromBufferPayload_IsOnlyLaidOutInTailPosition() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Variant("Switch", "Mode", "Mode", "Up=On:Rest"),
            Record("Last", "Id:HLAoctet", "Body:Switch"),
            Record("Middle", "Body:Switch", "Id:HLAoctet"));

        Assert.Equal(WireAssumptions.UnverifiedLayoutRule | WireAssumptions.LengthFromBuffer, model.Type("Switch").Assumptions);
        Assert.IsType<WireRecordType>(model.Type("Last"));
        Assert.IsType<WireUnresolvedType>(model.Type("Middle"));
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Middle");
    }
}
