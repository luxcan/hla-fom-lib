using System;
using System.Linq;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.PathFixtures;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Sizes: WireType.TryGetEncodedSize with choices and counts,
/// WireArrayType.GetEncodedSize and WireVariantType.GetEncodedSize.
/// </summary>
public class EncodedSizeTests {
    private static readonly WireModel Spatial = RprFixtures.SpatialModel();

    private static readonly WireModel Paths = PathModel();

    private static WireVariantType SpatialType => Spatial.Type<WireVariantType>("SpatialVariantStruct");

    // ------------------------------------------------------------- TryGetEncodedSize

    [Fact]
    public void FixedSizeType_NeedsNoChoices() {
        Assert.Equal(8, Spatial.Type("HLAfloat64BE").EncodedSize(null, null));
        Assert.Equal(24, Paths.Type("Grid").EncodedSize("a", WireChoices.Empty));
    }

    [Theory]
    [InlineData("DRM_FPW", 60)]
    [InlineData("Static", 48)]
    [InlineData("DRM_RVW", 84)]
    [InlineData("DRM_FVW", 72)]
    public void Spatial_UnverifiedRuleR9_IsThePayloadOffsetPlusTheChosenPayload(string enumerator, int size) {
        Assert.Equal(size, SpatialType.EncodedSize("Spatial", Choose("Spatial=" + enumerator)));
    }

    [Fact]
    public void Spatial_WithoutARootName_TheRootChoiceIsKeyedByTheEmptyPath() {
        Assert.Equal(60, SpatialType.EncodedSize(null, Choose("=DRM_FPW")));
    }

    [Fact]
    public void Variant_WithoutAChoice_IsVariantChoiceRequiredListingTheEnumerators() {
        var error = SpatialType.EncodedSizeFails("Spatial", null, WireFindingKind.VariantChoiceRequired);

        Assert.Equal("Spatial", error.FieldPath);
        Assert.Equal(RprFixtures.SelectableAlgorithms, error.Choices);
    }

    [Fact]
    public void Variant_WithAChoiceThatSelectsNothing_IsUnknownAlternative() {
        SpatialType.EncodedSizeFails("Spatial", Choose("Spatial=Bogus"), WireFindingKind.UnknownAlternative);
        Paths.Type("Signal").EncodedSizeFails("m", Choose("m=Bell"), WireFindingKind.UnknownAlternative);
    }

    [Theory]
    [InlineData("2", 10)]
    [InlineData("3", 16)]
    [InlineData("99", 8)]
    public void IntegerDiscriminant_UnverifiedRuleR9_IsSizedByTheChosenDecimalValueWithHlaOtherForTheRest(string value, int size) {
        Assert.Equal(size, Paths.Type("Coded").EncodedSize("t", Choose("t=" + value)));
    }

    [Fact]
    public void IntegerDiscriminant_WithoutAChoice_ListsTheDecimalValuesTheAlternativesClaim() {
        var error = Paths.Type("Coded").EncodedSizeFails("t", null, WireFindingKind.VariantChoiceRequired);

        Assert.Equal("t", error.FieldPath);
        Assert.Equal(new[] { "1", "2", "3" }, error.Choices);
    }

    [Fact]
    public void CountedArray_UnverifiedRuleR8_IsTheCountItsPaddingAndTheElements() {
        var samples = Paths.Type("Samples");

        Assert.Equal(32, samples.EncodedSize("s", WireChoices.Empty.WithCount("s", 3)));
        Assert.Equal(8, samples.EncodedSize("s", WireChoices.Empty.WithCount("S", 0)));
    }

    [Fact]
    public void CountedArray_WithoutACount_IsCountRequired() {
        var error = Paths.Type("Samples").EncodedSizeFails("s", WireChoices.Empty.WithCount("t", 3), WireFindingKind.CountRequired);

        Assert.Equal("WIRE4009", error.Code);
        Assert.Equal("s", error.FieldPath);
        Assert.Equal("Samples", error.TypeName);
    }

    [Theory]
    [InlineData("HLAASCIIstring", 5, 9)]
    [InlineData("HLAunicodeString", 3, 10)]
    public void String_IsItsCountAndOneCodeUnitPerCharacter(string typeName, int count, int size) {
        Assert.Equal(size, Spatial.Type(typeName).EncodedSize("Name", WireChoices.Empty.WithCount("Name", count)));
    }

    [Fact]
    public void Hla13ZeroOrMoreMember_NeedsItsElementCount() {
        var document = Hla13Ship();
        var parts = WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Parts"));

        Assert.Equal(24, parts.EncodedSize("Parts", WireChoices.Empty.WithCount("Parts", 3)));
        Assert.Equal("Parts", parts.EncodedSizeFails("Parts", null, WireFindingKind.CountRequired).FieldPath);
    }

    [Fact]
    public void Record_UnverifiedRuleR6_PadsAFieldThatFollowsAVariableSizeOneByTheRealOffset() {
        Assert.Equal(16, Paths.Type("Message").EncodedSize("m", WireChoices.Empty.WithCount("m.Text", 5)));
    }

    [Fact]
    public void Record_FieldAfterAVariantFollowsTheChosenPayload() {
        Assert.Equal(9, Paths.Type("Tuned").EncodedSize("t", Choose("t.Mode=Lamp")));
    }

    [Fact]
    public void ArrayOfVariants_UnverifiedRuleR7_EachElementHasItsOwnChoiceAndStartsOnItsBoundary() {
        var choices = Choose("Foo[0].Bar=Horn", "Foo[1].Bar=Lamp", "Foo[2].Bar=None");

        Assert.Equal(20, Paths.Type("Holders").EncodedSize("Foo", choices));
    }

    [Fact]
    public void ArrayOfVariants_AMissingElementChoiceIsReportedAtThatElement() {
        var choices = Choose("Foo[0].Bar=Horn", "Foo[2].Bar=None");

        Assert.Equal("Foo[1].Bar", Paths.Type("Holders").EncodedSizeFails("Foo", choices, WireFindingKind.VariantChoiceRequired).FieldPath);
    }

    [Fact]
    public void CountedArrayOfCountedArrays_EachElementHasItsOwnCount() {
        var batches = Paths.Type("Batches");
        var choices = WireChoices.Empty.WithCount("b", 2).WithCount("b[0]", 1);

        Assert.Equal("b[1]", batches.EncodedSizeFails("b", choices, WireFindingKind.CountRequired).FieldPath);
        Assert.Equal(32, batches.EncodedSize("b", choices.WithCount("b[1]", 0)));
    }

    [Fact]
    public void NonRecordPayload_CountIsKeyedUnderTheChosenEnumerator() {
        var blob = Paths.Type("Blob");
        var choices = Choose("b=Horn").WithCount("b.Horn", 2);

        Assert.Equal(32, blob.EncodedSize("b", choices));
        Assert.Equal("b.Horn", blob.EncodedSizeFails("b", Choose("b=Horn"), WireFindingKind.CountRequired).FieldPath);
    }

    [Fact]
    public void UnresolvedPart_IsUnresolvedPath() {
        var error = Paths.Type("Broken").EncodedSizeFails("x", null, WireFindingKind.UnresolvedPath);

        Assert.Equal("x.B", error.FieldPath);
        Assert.Equal("Missing", error.TypeName);
    }

    [Fact]
    public void NotApplicableMember_IsUnresolvedPath() {
        var document = Hla13Ship();
        var flag = WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Flag"));

        Assert.Equal("Flag", flag.EncodedSizeFails("Flag", null, WireFindingKind.UnresolvedPath).FieldPath);
    }

    [Fact]
    public void CountThatMakesTheValueLargerThanIntMaxValue_IsIndexOutOfRange() {
        var error = Paths.Type("Samples").EncodedSizeFails("s", WireChoices.Empty.WithCount("s", int.MaxValue), WireFindingKind.IndexOutOfRange);

        Assert.Equal("s", error.FieldPath);
    }

    // ------------------------------------------------------------- WireArrayType.GetEncodedSize

    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 16)]
    [InlineData(3, 32)]
    public void ArrayGetEncodedSize_UnverifiedRuleR8_OfACountedArrayOfFloat64(int count, int size) {
        Assert.Equal(size, Paths.Type<WireArrayType>("Samples").GetEncodedSize(count));
    }

    [Fact]
    public void ArrayGetEncodedSize_UnverifiedRuleR7_PadsEveryElementButTheLast() {
        var model = Ieee1516(RprFixtures.SpatialTypes().Append(ArrayType("Track", "SpatialFPStruct", "3", "HLAfixedArray")).ToArray());
        var track = model.Type<WireArrayType>("Track");

        Assert.Equal(56, track.ElementStride);
        Assert.Equal(0, track.GetEncodedSize(0));
        Assert.Equal(108, track.GetEncodedSize(2));
        Assert.Equal(track.FixedSize, track.GetEncodedSize(3));
    }

    [Fact]
    public void ArrayGetEncodedSize_OfALengthFromBufferArray_IsTheElementsAlone() {
        var document = Hla13Ship();
        var parts = Assert.IsAssignableFrom<WireArrayType>(WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Parts")));

        Assert.Equal(24, parts.GetEncodedSize(3));
    }

    [Fact]
    public void ArrayGetEncodedSize_OfVariableSizeElements_IsKnownOnlyWhenEmpty() {
        var batches = Paths.Type<WireArrayType>("Batches");

        Assert.Equal(8, batches.GetEncodedSize(0));
        Assert.Null(batches.GetEncodedSize(1));
    }

    [Fact]
    public void ArrayGetEncodedSize_AboveIntMaxValue_IsNull() {
        Assert.Null(Paths.Type<WireArrayType>("Samples").GetEncodedSize(int.MaxValue));
    }

    [Fact]
    public void ArrayGetEncodedSize_OfANegativeCount_Throws() {
        Assert.Throws<ArgumentOutOfRangeException>(() => Paths.Type<WireArrayType>("Samples").GetEncodedSize(-1));
    }

    // ------------------------------------------------------------- WireVariantType.GetEncodedSize

    [Theory]
    [InlineData("DRM_FPW", 60)]
    [InlineData("Static", 48)]
    public void VariantGetEncodedSize_UnverifiedRuleR9_IsThePayloadOffsetPlusThePayload(string enumerator, int size) {
        Assert.True(SpatialType.TryGetAlternative(enumerator, out var alternative));

        Assert.Equal(size, SpatialType.GetEncodedSize(alternative!));
    }

    [Fact]
    public void VariantGetEncodedSize_UnverifiedRuleR9_OfAnHlaOtherWithoutData_IsThePayloadOffset() {
        var movement = DecodeFixtures.DecodeModel().Type<WireVariantType>("Movement");

        Assert.Equal(8, movement.GetEncodedSize(movement.OtherAlternative!));
        Assert.Equal(8, movement.EncodedSize("Ferry", Choose("Ferry=Adrift")));
        Assert.Equal(28, movement.EncodedSize("Ferry", Choose("Ferry=Sailing")));
    }

    [Fact]
    public void VariantGetEncodedSize_OfAVariableSizePayload_IsNull() {
        var blob = Paths.Type<WireVariantType>("Blob");

        Assert.Null(blob.GetEncodedSize(blob.Alternatives[0]));
    }

    [Fact]
    public void VariantGetEncodedSize_OfAnotherVariantsAlternative_Throws() {
        var other = Paths.Type<WireVariantType>("Signal").Alternatives[0];

        Assert.Throws<ArgumentException>(() => SpatialType.GetEncodedSize(other));
    }

    [Fact]
    public void VariantGetEncodedSize_OfNull_Throws() {
        Assert.Throws<ArgumentNullException>(() => SpatialType.GetEncodedSize(null!));
    }
}
