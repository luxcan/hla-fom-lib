using System;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.PathFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireType.TryResolvePath: field resolution, variant choices, counts, data-dependent offsets and WIRE4001 to WIRE4010.</summary>
public class PathResolutionTests {
    private static readonly WireModel Spatial = RprFixtures.SpatialModel();

    private static readonly WireModel Paths = PathModel();

    private static WireType SpatialType => Spatial.Type("SpatialVariantStruct");

    // ------------------------------------------------------------- field resolution

    [Fact]
    public void Spatial_UnverifiedRuleR9_WorldLocationXIsAt8() {
        var location = SpatialType.Resolve("Spatial", "Spatial.WorldLocation.X", Choose("Spatial=DRM_FPW"));

        Assert.Equal(8, location.Offset);
        Assert.Equal("Spatial.WorldLocation.X", location.Path);
        Assert.Equal(8, location.Type.FixedSize);
        Assert.Equal(Endianness.Big, Assert.IsType<WireScalarType>(location.Type).Endianness);
        Assert.Same(Spatial.Type("HLAfloat64BE"), location.Type);
    }

    [Theory]
    [InlineData("Spatial.WorldLocation", 8, "WorldLocationStruct")]
    [InlineData("Spatial.IsFrozen", 32, "RPRboolean")]
    [InlineData("Spatial.Orientation", 36, "OrientationStruct")]
    [InlineData("Spatial.Orientation.Phi", 44, "HLAfloat32BE")]
    [InlineData("Spatial.VelocityVector.ZVelocity", 56, "HLAfloat32BE")]
    public void Spatial_UnverifiedRuleR9_FieldsOfTheRecordPayloadAreAddressedDirectlyUnderTheVariant(string path, int offset, string typeName) {
        var location = SpatialType.Resolve("Spatial", path, Choose("Spatial=DRM_FPW"));

        Assert.Equal(offset, location.Offset);
        Assert.Equal(typeName, location.Type.Name);
    }

    [Fact]
    public void Spatial_TheDiscriminantIsAt0AndNeedsNoChoice() {
        var location = SpatialType.Resolve("Spatial", "Spatial.DeadReckoningAlgorithm", WireChoices.Empty);

        Assert.Equal(0, location.Offset);
        Assert.Same(Spatial.Type("DeadReckoningAlgorithmEnum8"), location.Type);
    }

    [Fact]
    public void Spatial_TheDiscriminantWinsOverAPayloadFieldOfTheSameName() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1"),
            Record("Clash", "Mode:HLAfloat64BE"),
            Variant("Clashing", "Mode", "Mode", "Only=A:Clash"));

        var location = model.Type("Clashing").Resolve(null, "Mode", Choose("=A"));

        Assert.Equal(0, location.Offset);
        Assert.Same(model.Type("Mode"), location.Type);
    }

    [Fact]
    public void Spatial_NamesAndRootMatchIgnoringCaseAndThePathKeepsTheCallersSpelling() {
        var location = SpatialType.Resolve("Spatial", "spatial.worldLOCATION.x", Choose("SPATIAL=DRM_FPW"));

        Assert.Equal(8, location.Offset);
        Assert.Equal("spatial.worldLOCATION.x", location.Path);
    }

    [Fact]
    public void Spatial_TheRootItselfIsAt0() {
        var location = SpatialType.Resolve("Spatial", "Spatial");

        Assert.Equal(0, location.Offset);
        Assert.Same(SpatialType, location.Type);
        Assert.Equal("Spatial", location.Path);
    }

    [Fact]
    public void RelativePath_TheEmptyPathIsTheRootAndTheRootChoiceIsKeyedByTheEmptyPath() {
        Assert.Same(SpatialType, SpatialType.Resolve(null, "").Type);

        var location = SpatialType.Resolve(null, "WorldLocation.Y", Choose("=DRM_FPW"));

        Assert.Equal(16, location.Offset);
        Assert.Equal("WorldLocation.Y", location.Path);
    }

    [Fact]
    public void ScalarPayload_IsAddressedByAnEnumeratorOfTheChosenAlternative() {
        var signal = Paths.Type("Signal");

        var horn = signal.Resolve("Signal", "Signal.Horn", Choose("Signal=Horn"));
        var lamp = signal.Resolve("Signal", "Signal.Lamp", Choose("Signal=Lamp"));

        Assert.Equal(4, horn.Offset);
        Assert.Same(Paths.Type("HLAinteger16BE"), horn.Type);
        Assert.Equal(4, lamp.Offset);
        Assert.Same(Paths.Type("HLAfloat32BE"), lamp.Type);
    }

    [Fact]
    public void ScalarPayload_AnyEnumeratorOfTheChosenAlternativeAddressesIt() {
        var location = Paths.Type("Signal").Resolve("m", "m.LongHorn", Choose("m=Horn"));

        Assert.Equal(4, location.Offset);
        Assert.Same(Paths.Type("HLAinteger16BE"), location.Type);
    }

    [Fact]
    public void PayloadAddressedByAnotherEnumerator_ItsChoicesAreKeyedByTheChosenEnumerator() {
        var location = Paths.Type("Nested").Resolve("n", "n.LongHorn.Lamp", Choose("n=Horn", "n.horn=Lamp"));

        Assert.Equal(8, location.Offset);
        Assert.Equal("n.LongHorn.Lamp", location.Path);
        Assert.Same(Paths.Type("HLAfloat32BE"), location.Type);
    }

    [Fact]
    public void PayloadAddressedByAnotherEnumerator_AChoiceKeyedByThatEnumeratorIsNotFound() {
        var error = Paths.Type("Nested").ResolveFails(
            "n", "n.LongHorn.Lamp", Choose("n=Horn", "n.LongHorn=Lamp"), WireFindingKind.VariantChoiceRequired);

        Assert.Equal("n.LongHorn", error.FieldPath);
        Assert.Contains("'n.Horn'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PayloadAddressedByAnotherEnumerator_ItsCountIsKeyedByTheChosenEnumerator() {
        var listing = Paths.Type("Listing");
        var choices = Choose("l=Horn").WithCount("l.Horn", 2);

        Assert.Equal(24, listing.Resolve("l", "l.LongHorn[1]", choices).Offset);
        var error = listing.ResolveFails("l", "l.LongHorn[2]", choices, WireFindingKind.IndexOutOfRange);
        Assert.Equal("l.LongHorn", error.FieldPath);
        Assert.Equal("below 2", error.Expected);
    }

    [Fact]
    public void ScalarPayload_OfHlaOther_IsAddressedByTheChosenEnumerator() {
        var location = Paths.Type("Tagged").Resolve("t", "t.B", Choose("t=B"));

        Assert.Equal(4, location.Offset);
        Assert.Same(Paths.Type("HLAinteger32BE"), location.Type);
    }

    [Fact]
    public void IntegerDiscriminant_UnverifiedRuleR9_PayloadIsAddressedByTheChosenDecimalValue() {
        var location = Paths.Type("Coded").Resolve("t", "t.3", Choose("t=3"));

        Assert.Equal(8, location.Offset);
        Assert.Equal("t.3", location.Path);
        Assert.Same(Paths.Type("HLAfloat64BE"), location.Type);
    }

    [Fact]
    public void IntegerDiscriminant_MissingChoice_ListsTheDecimalValuesTheAlternativesClaim() {
        var error = Paths.Type("Coded").ResolveFails("t", "t.3", null, WireFindingKind.VariantChoiceRequired);

        Assert.Equal("t", error.FieldPath);
        Assert.Equal(new[] { "1", "2", "3" }, error.Choices);
    }

    [Fact]
    public void ScalarPayload_AnEnumeratorOfAnotherAlternative_IsUnknownField() {
        var error = Paths.Type("Signal").ResolveFails("m", "m.Lamp", Choose("m=Horn"), WireFindingKind.UnknownField);

        Assert.Equal("m", error.FieldPath);
        Assert.Equal("Signal", error.TypeName);
        Assert.Equal("Lamp", error.Actual);
    }

    [Fact]
    public void NoDataAlternative_HasNothingToAddress() {
        Paths.Type("Signal").ResolveFails("m", "m.None", Choose("m=None"), WireFindingKind.UnknownField);
    }

    [Fact]
    public void ArrayOfVariants_ChoicesAreKeyedByThePathWithItsSubscripts() {
        var holders = Paths.Type("Holders");

        var location = holders.Resolve("Foo", "Foo[0].Bar.Horn", Choose("foo[0].BAR=Horn"));

        Assert.Equal(4, location.Offset);
        Assert.Equal("Foo[0].Bar.Horn", location.Path);
        var missing = holders.ResolveFails("Foo", "Foo[2].Bar.Horn", Choose("Foo[0].Bar=Horn"), WireFindingKind.VariantChoiceRequired);
        Assert.Equal("Foo[2].Bar", missing.FieldPath);
    }

    [Fact]
    public void NestedSubscripts_IndexNestedArrays() {
        var grid = Paths.Type("Grid");

        var cell = grid.Resolve("a", "a[1][2]");
        var row = grid.Resolve("a", "a[1]");

        Assert.Equal(12, cell.Offset);
        Assert.Same(Paths.Type("HLAinteger16BE"), cell.Type);
        Assert.Equal(8, row.Offset);
        Assert.Same(Paths.Type("Row"), row.Type);
    }

    [Fact]
    public void LeadingSubscript_IndexesAnArrayRootOfARelativePath() {
        var location = Paths.Type("Grid").Resolve(null, "[2][3]");

        Assert.Equal(22, location.Offset);
        Assert.Equal("[2][3]", location.Path);
    }

    [Fact]
    public void Subscripts_AreWrittenInDecimalInTheResolvedPath() {
        Assert.Equal("a[1][2]", Paths.Type("Grid").Resolve("a", "a[01][002]").Path);
    }

    [Fact]
    public void Hla13ZeroOrMoreMember_ElementsOfALengthFromBufferArrayHaveStaticOffsets() {
        var document = Hla13Ship();
        var parts = WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Parts"));

        var location = parts.Resolve("Parts", "Parts[2].Value");

        Assert.Equal(20, location.Offset);
        Assert.Equal("float", location.Type.Name);
    }

    // ------------------------------------------------------------- choices

    [Fact]
    public void MissingChoice_IsVariantChoiceRequiredListingTheDiscriminantsEnumerators() {
        var error = SpatialType.ResolveFails("Spatial", "Spatial.WorldLocation.X", WireChoices.Empty, WireFindingKind.VariantChoiceRequired);

        Assert.Equal("WIRE4006", error.Code);
        Assert.Equal("Spatial", error.FieldPath);
        Assert.Equal("SpatialVariantStruct", error.TypeName);
        Assert.Equal(RprFixtures.SelectableAlgorithms, error.Choices);
        Assert.Equal(
            new[] { "Static", "DRM_FPW", "DRM_RPW", "DRM_RVW", "DRM_FVW", "DRM_FPB", "DRM_RPB", "DRM_RVB", "DRM_FVB" },
            error.Choices);
    }

    [Fact]
    public void NullChoices_AreNoChoices() {
        SpatialType.ResolveFails("Spatial", "Spatial.WorldLocation", null, WireFindingKind.VariantChoiceRequired);
    }

    [Fact]
    public void ChoiceNamingNoEnumerator_IsUnknownAlternativeListingTheEnumerators() {
        var error = SpatialType.ResolveFails("Spatial", "Spatial.WorldLocation", Choose("Spatial=Bogus"), WireFindingKind.UnknownAlternative);

        Assert.Equal("Spatial", error.FieldPath);
        Assert.Equal("Bogus", error.Actual);
        Assert.Equal(RprFixtures.SelectableAlgorithms, error.Choices);
    }

    [Fact]
    public void ChoiceOfAnUnclaimedEnumeratorWithoutHlaOther_IsUnknownAlternative() {
        var error = Paths.Type("Signal").ResolveFails("m", "m.Horn", Choose("m=Bell"), WireFindingKind.UnknownAlternative);

        // Bell, which no alternative claims, is not a choice that selects one.
        Assert.Equal(new[] { "None", "Horn", "LongHorn", "Lamp" }, error.Choices);
    }

    [Fact]
    public void Choices_IsACopyNoCallerCanChange() {
        var error = Paths.Type("Signal").ResolveFails("m", "m.Horn", null, WireFindingKind.VariantChoiceRequired);

        Assert.IsNotType<System.Collections.Generic.List<string>>(error.Choices);
        Assert.Throws<NotSupportedException>(() => ((System.Collections.Generic.IList<string>)error.Choices).Add("Hack"));
        Assert.DoesNotContain("Hack", error.Choices);
    }

    [Fact]
    public void ChoiceOfAnUnclaimedEnumeratorWithHlaOther_SelectsHlaOther() {
        // Adrift is claimed by no alternative, so it selects the HLAother one, which carries no data.
        DecodeFixtures.DecodeModel().Type("Movement").ResolveFails("Ferry", "Ferry.Speed", Choose("Ferry=Adrift"), WireFindingKind.UnknownField);
    }

    [Fact]
    public void ChoiceMatchesEnumeratorsIgnoringCase() {
        Assert.Equal(8, SpatialType.Resolve("Spatial", "Spatial.WorldLocation", Choose("Spatial=drm_fpw")).Offset);
    }

    // ------------------------------------------------------------- counts and ranges

    [Fact]
    public void CountedArray_UnverifiedRuleR8_ElementsFollowTheCountAndItsPadding() {
        var location = Paths.Type("Samples").Resolve("s", "s[5]");

        Assert.Equal(48, location.Offset);
    }

    [Fact]
    public void CountedArray_IndexIsCheckedAgainstTheGivenCount() {
        var samples = Paths.Type("Samples");
        var choices = WireChoices.Empty.WithCount("s", 3);

        Assert.Equal(24, samples.Resolve("s", "s[2]", choices).Offset);
        var error = samples.ResolveFails("s", "s[3]", choices, WireFindingKind.IndexOutOfRange);
        Assert.Equal("s", error.FieldPath);
        Assert.Equal("below 3", error.Expected);
        Assert.Equal("3", error.Actual);
    }

    [Fact]
    public void CountedArray_WithoutACount_IndexIsCheckedAgainstTheCardinalitysMaximum() {
        var few = Paths.Type("FewSamples");

        Assert.Equal(32, few.Resolve("s", "s[3]").Offset);
        Assert.Equal("below 4", few.ResolveFails("s", "s[4]", null, WireFindingKind.IndexOutOfRange).Expected);
    }

    [Fact]
    public void CountedArray_AGivenCountOutsideTheCardinalityWins() {
        Assert.Equal(56, Paths.Type("FewSamples").Resolve("s", "s[6]", WireChoices.Empty.WithCount("s", 10)).Offset);
    }

    [Fact]
    public void FixedArray_IndexIsCheckedAgainstTheFixedCountWhateverCountIsGiven() {
        var error = Paths.Type("Grid").ResolveFails("a", "a[3]", WireChoices.Empty.WithCount("a", 10), WireFindingKind.IndexOutOfRange);

        Assert.Equal("a", error.FieldPath);
        Assert.Equal("Grid", error.TypeName);
        Assert.Equal("below 3", error.Expected);
    }

    [Fact]
    public void LengthFromBufferArray_IndexIsCheckedAgainstTheGivenCount() {
        var document = Hla13Ship();
        var parts = WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Parts"));

        parts.ResolveFails("Parts", "Parts[2]", WireChoices.Empty.WithCount("Parts", 2), WireFindingKind.IndexOutOfRange);
    }

    [Fact]
    public void LargeIndex_WhoseOffsetWouldExceedIntMaxValue_IsIndexOutOfRange() {
        var error = Paths.Type("Samples").ResolveFails("s", "s[2147483647]", null, WireFindingKind.IndexOutOfRange);

        Assert.Null(error.Expected);
    }

    // ------------------------------------------------------------- offsets that depend on the data

    [Fact]
    public void FieldAfterAString_HasNoStaticOffset() {
        var error = Paths.Type("Message").ResolveFails("m", "m.Code", null, WireFindingKind.OffsetDependsOnData);

        Assert.Equal("WIRE4008", error.Code);
        Assert.Equal("m.Code", error.FieldPath);
        Assert.Equal("HLAinteger32BE", error.TypeName);
    }

    [Fact]
    public void TheStringItself_AndItsCharacters_HaveStaticOffsets() {
        var message = Paths.Type("Message");

        Assert.Equal(0, message.Resolve("m", "m.Text").Offset);
        Assert.Equal(7, message.Resolve("m", "m.Text[3]").Offset);
    }

    [Fact]
    public void FieldAfterAVariant_HasNoStaticOffset() {
        Paths.Type("Tuned").ResolveFails("t", "t.After", Choose("t.Mode=Horn"), WireFindingKind.OffsetDependsOnData);
    }

    [Fact]
    public void ElementsOfVariableSize_OnlyTheFirstHasAStaticOffset() {
        var batches = Paths.Type("Batches");

        Assert.Equal(24, batches.Resolve("b", "b[0][1]").Offset);
        batches.ResolveFails("b", "b[1][0]", null, WireFindingKind.OffsetDependsOnData);
    }

    [Fact]
    public void PathAfterAVariableSizeItem_IsStillCheckedForBadNames() {
        Paths.Type("Message").ResolveFails("m", "m.Code.Bogus", null, WireFindingKind.UnknownField);
    }

    // ------------------------------------------------------------- path findings

    [Theory]
    [InlineData("a.")]
    [InlineData(".a")]
    [InlineData("a..b")]
    [InlineData("a.[1]")]
    [InlineData("a[")]
    [InlineData("a[]")]
    [InlineData("a[-1]")]
    [InlineData("a[+1]")]
    [InlineData("a[ 1]")]
    [InlineData("a[x]")]
    [InlineData("a[1]b")]
    [InlineData("a]")]
    [InlineData("a[2147483648]")]
    [InlineData(".")]
    public void MalformedPath_IsPathSyntax(string path) {
        var error = Paths.Type("Grid").ResolveFails("a", path, null, WireFindingKind.PathSyntax);

        Assert.Equal("WIRE4001", error.Code);
        Assert.Equal("", error.FieldPath);
        Assert.Equal(path, error.Actual);
    }

    [Theory]
    [InlineData("Other.X", "Other")]
    [InlineData("", "")]
    [InlineData("[0]", "")]
    [InlineData("SpatialX", "SpatialX")]
    public void PathNotStartingWithTheRootName_IsRootNameMismatch(string path, string actual) {
        var error = SpatialType.ResolveFails("Spatial", path, null, WireFindingKind.RootNameMismatch);

        Assert.Equal("", error.FieldPath);
        Assert.Equal("Spatial", error.Expected);
        Assert.Equal(actual, error.Actual);
    }

    [Fact]
    public void NoSuchField_IsUnknownFieldAtThePathReachedSoFar() {
        var error = SpatialType.ResolveFails("Spatial", "Spatial.WorldLocation.W", Choose("Spatial=DRM_FPW"), WireFindingKind.UnknownField);

        Assert.Equal("Spatial.WorldLocation", error.FieldPath);
        Assert.Equal("WorldLocationStruct", error.TypeName);
        Assert.Equal("W", error.Actual);
    }

    [Fact]
    public void FieldOfAScalar_IsUnknownField() {
        SpatialType.ResolveFails("Spatial", "Spatial.WorldLocation.X.Y", Choose("Spatial=DRM_FPW"), WireFindingKind.UnknownField);
    }

    [Fact]
    public void FieldOfAnArray_IsUnknownField() {
        Paths.Type("Grid").ResolveFails("a", "a.Length", null, WireFindingKind.UnknownField);
    }

    [Theory]
    [InlineData("Spatial.WorldLocation[0]", "Spatial.WorldLocation")]
    [InlineData("Spatial[0]", "Spatial")]
    [InlineData("Spatial.WorldLocation.X[1]", "Spatial.WorldLocation.X")]
    public void SubscriptOnANonArray_IsNotIndexable(string path, string reached) {
        var error = SpatialType.ResolveFails("Spatial", path, Choose("Spatial=DRM_FPW"), WireFindingKind.NotIndexable);

        Assert.Equal(reached, error.FieldPath);
    }

    [Fact]
    public void UnresolvedField_CanBeAddressedButNotEntered() {
        var broken = Paths.Type("Broken");

        var location = broken.Resolve(null, "B");
        Assert.Equal(1, location.Offset);
        Assert.IsType<WireUnresolvedType>(location.Type);

        var error = broken.ResolveFails(null, "B.C", null, WireFindingKind.UnresolvedPath);
        Assert.Equal("B", error.FieldPath);
        Assert.Equal("Missing", error.TypeName);
        broken.ResolveFails(null, "B[0]", null, WireFindingKind.UnresolvedPath);
    }

    [Fact]
    public void FieldAfterAnUnresolvedField_IsUnresolvedPathAtThatField() {
        var broken = Paths.Type("Broken");

        var error = broken.ResolveFails("x", "x.C", null, WireFindingKind.UnresolvedPath);
        Assert.Equal("x.B", error.FieldPath);
        Assert.Equal("Missing", error.TypeName);
        Assert.Equal(broken.EncodedSizeFails("x", null, WireFindingKind.UnresolvedPath).FieldPath, error.FieldPath);
    }

    [Fact]
    public void FieldAfterARecordHoldingAnUnresolvedField_IsUnresolvedPathAtThatRecord() {
        var error = Paths.Type("Wrapper").ResolveFails("w", "w.After", null, WireFindingKind.UnresolvedPath);

        Assert.Equal("w.Inner", error.FieldPath);
        Assert.Equal("Missing", error.TypeName);
    }

    [Fact]
    public void ElementAfterAnUnresolvedElement_IsUnresolvedPathAtTheFirstElement() {
        var list = Paths.Type("BrokenList");

        Assert.Equal(0, list.Resolve("l", "l[0]").Offset);
        var error = list.ResolveFails("l", "l[1]", null, WireFindingKind.UnresolvedPath);
        Assert.Equal("l[0]", error.FieldPath);
        Assert.Equal("Missing", error.TypeName);
        list.ResolveFails("l", "l[3]", null, WireFindingKind.IndexOutOfRange);
    }

    /// <summary>Only the alternative chosen for the earlier item decides whether its size can ever be known.</summary>
    [Fact]
    public void ItemAfterAVariantWithAnUnresolvedAlternative_DependsOnItsChosenAlternative() {
        var model = Ieee1516(MooringTypes());
        var list = model.Type("Moorings");
        var berth = model.Type("Berth");

        list.ResolveFails("M", "M[1].Kind", Choose("M[0]=Rope"), WireFindingKind.OffsetDependsOnData);
        list.ResolveFails("M", "M[1].Kind", null, WireFindingKind.OffsetDependsOnData);
        berth.ResolveFails(null, "After", Choose("Line=Rope"), WireFindingKind.OffsetDependsOnData);

        var second = list.ResolveFails("M", "M[2].Kind", Choose("M[0]=Rope", "M[1]=Chain"), WireFindingKind.UnresolvedPath);
        Assert.Equal("M[1]", second.FieldPath);
        Assert.Equal("Missing", second.TypeName);
        Assert.Equal("Line", berth.ResolveFails(null, "After", Choose("Line=Chain"), WireFindingKind.UnresolvedPath).FieldPath);
        Assert.Equal("List", model.Type("Quay").ResolveFails(null, "After", Choose("List[0]=Chain"), WireFindingKind.UnresolvedPath).FieldPath);
    }

    /// <summary>The choices given may be for any earlier element, not only the first ones.</summary>
    [Theory]
    [InlineData("M[5]", "M[5]=Chain")]
    [InlineData("M[5]", "M[0]=Rope", "m[5]=Chain")]
    [InlineData("M[1]", "M[5]=Chain", "M[1]=Chain")]
    public void ElementAfterOneChosenUnresolved_IsUnresolvedPathAtThatElement(string blocker, params string[] choices) {
        var error = Ieee1516(MooringTypes()).Type("Moorings").ResolveFails("M", "M[6].Kind", Choose(choices), WireFindingKind.UnresolvedPath);

        Assert.Equal(blocker, error.FieldPath);
    }

    [Fact]
    public void ElementBeforeOneChosenUnresolved_DependsOnDataOnly() {
        Ieee1516(MooringTypes()).Type("Moorings").ResolveFails("M", "M[5].Kind", Choose("M[5]=Chain"), WireFindingKind.OffsetDependsOnData);
    }

    [Fact]
    public void ElementFarBeyondTheChoicesGiven_IsAnsweredWithoutVisitingEachElement() {
        Ieee1516(MooringTypes()).Type("Moorings").ResolveFails("M", "M[2147483647].Kind", Choose("M[0]=Rope"), WireFindingKind.OffsetDependsOnData);
    }

    [Fact]
    public void NotApplicableMember_CanBeAddressedButNotEntered() {
        var document = Hla13Ship();
        var flag = WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Flag"));

        Assert.Same(flag, flag.Resolve("Flag", "Flag").Type);
        flag.ResolveFails("Flag", "Flag.Value", null, WireFindingKind.UnresolvedPath);
    }

    [Fact]
    public void NullPath_Throws() {
        Assert.Throws<ArgumentNullException>(() => SpatialType.TryResolvePath("Spatial", null!, null, out _, out _));
    }
}
