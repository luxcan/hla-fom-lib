using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Arrays and strings: layouts, element placement (R7, R8, R10, R11), conventions and their findings.</summary>
public class ArrayLayoutTests {
    // ------------------------------------------------------------------ fixed arrays (R7)

    [Fact]
    public void FixedArray_UnverifiedRuleR7_HasNoCountAndTheElementBoundary() {
        var model = Ieee1516(ArrayType("Vector", "HLAfloat32BE", "3", "HLAfixedArray"));

        var vector = model.Type<WireArrayType>("Vector");
        Assert.Equal(WireTypeKind.Array, vector.Kind);
        Assert.Equal(WireArrayLayout.Fixed, vector.Layout);
        Assert.Equal(3, vector.FixedCount);
        Assert.Equal(0, vector.FirstElementOffset);
        Assert.Equal(4, vector.ElementStride);
        Assert.Equal(12, vector.FixedSize);
        Assert.Equal(12, vector.MinimumSize);
        Assert.Equal(4, vector.Boundary);
        Assert.Same(model.Type("HLAfloat32BE"), vector.ElementType);
        Assert.Equal(FomCardinalityKind.Fixed, vector.Cardinality.Kind);
        Assert.Equal(WireAssumptions.None, vector.Assumptions);
        Assert.True(vector.IsResolved);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void FixedArray_UnverifiedRuleR7_StrideIsTheElementSizePaddedToItsBoundaryWithNothingAfterTheLast() {
        var types = RprFixtures.SpatialTypes().Append(ArrayType("Track", "SpatialFPStruct", "3", "HLAfixedArray")).ToArray();
        var model = Ieee1516(types);

        var track = model.Type<WireArrayType>("Track");
        Assert.Equal(52, track.ElementType.FixedSize);
        Assert.Equal(56, track.ElementStride);
        Assert.Equal((2 * 56) + 52, track.FixedSize);
        Assert.Equal(8, track.Boundary);
    }

    [Fact]
    public void HlaToken_IsAFixedArrayOfNoOctets() {
        var token = Ieee1516().Type<WireArrayType>("HLAtoken");

        Assert.Equal(WireArrayLayout.Fixed, token.Layout);
        Assert.Equal(0, token.FixedCount);
        Assert.Equal(0, token.FixedSize);
        Assert.Equal(0, token.MinimumSize);
        Assert.Equal(1, token.Boundary);
        Assert.Equal(1, token.ElementStride);
    }

    [Fact]
    public void FixedArray_RangeWithEqualBounds_IsAFixedCount() {
        var model = Ieee1516(ArrayType("Pair", "HLAinteger16BE", "[2..2]", "HLAfixedArray"));

        Assert.Equal(2, model.Type<WireArrayType>("Pair").FixedCount);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData("[1..3]")]
    [InlineData("Dynamic")]
    [InlineData("1+")]
    [InlineData(null)]
    public void FixedArray_WithoutOneFixedCount_IsUnresolvedWithUnsupportedConstruct(string? cardinality) {
        var model = Ieee1516(ArrayType("Pair", "HLAinteger16BE", cardinality, "HLAfixedArray"));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Pair").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Pair");
    }

    [Theory]
    [InlineData("HLAvariableArray")]
    [InlineData("HLAfixedArray")]
    [InlineData(null)]
    public void Array_MultiDimensionalCardinality_IsUnresolvedWithUnsupportedConstruct(string? encoding) {
        var model = Ieee1516(ArrayType("Grid", "HLAinteger16BE", "[2..2,3..3]", encoding));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Grid").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Grid");
    }

    [Fact]
    public void FixedArray_OfVariableSizeElements_HasNoFixedSizeOrStrideButAMinimum() {
        var model = Ieee1516(ArrayType("Names", "HLAunicodeString", "3", "HLAfixedArray"));

        var names = model.Type<WireArrayType>("Names");
        Assert.Null(names.FixedSize);
        Assert.Null(names.ElementStride);
        Assert.Equal(4 + 4 + 4, names.MinimumSize);
        Assert.Equal(4, names.Boundary);
    }

    // --------------------------------------------------------------- counted arrays (R8)

    [Fact]
    public void VariableArray_UnverifiedRuleR8_OfFloat64PadsTheCountSoElementZeroIsAt8() {
        var model = Ieee1516(ArrayType("Samples", "HLAfloat64BE", "Dynamic", "HLAvariableArray"));

        var samples = model.Type<WireArrayType>("Samples");
        Assert.Equal(WireArrayLayout.VariableCounted, samples.Layout);
        Assert.Null(samples.FixedCount);
        Assert.Equal(8, samples.FirstElementOffset);
        Assert.Equal(8, samples.ElementStride);
        Assert.Equal(8, samples.Boundary);
        Assert.Null(samples.FixedSize);
        Assert.Equal(4, samples.MinimumSize);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void VariableArray_UnverifiedRuleR8_EmptyFloat64ArrayIsTheCountAndItsPaddingEightOctets() {
        // An empty counted array is FirstElementOffset octets: the count, then padding to the element boundary.
        var samples = Ieee1516(ArrayType("Samples", "HLAfloat64BE", "Dynamic", "HLAvariableArray")).Type<WireArrayType>("Samples");

        Assert.Equal(8, samples.FirstElementOffset);
    }

    [Fact]
    public void VariableArray_UnverifiedRuleR8_OfSmallElementsHasBoundaryFourAndNoPadding() {
        var opaque = Ieee1516().Type<WireArrayType>("HLAopaqueData");

        Assert.Equal(WireTypeKind.Array, opaque.Kind);
        Assert.Equal(4, opaque.FirstElementOffset);
        Assert.Equal(4, opaque.Boundary);
        Assert.Equal(1, opaque.ElementStride);
    }

    [Theory]
    [InlineData("[0..10]")]
    [InlineData("3")]
    [InlineData(null)]
    public void VariableArray_AnyOneDimensionalCardinality_IsCounted(string? cardinality) {
        var model = Ieee1516(ArrayType("Samples", "HLAinteger32BE", cardinality, "HLAvariableArray"));

        Assert.Equal(WireArrayLayout.VariableCounted, model.Type<WireArrayType>("Samples").Layout);
        Assert.Empty(model.Findings);
    }

    // ---------------------------------------------------------------------- strings (R10, R11)

    [Fact]
    public void HlaAsciiString_UnverifiedRuleR10_IsALatin1StringCountingOctets() {
        var text = Ieee1516().Type<WireStringType>("HLAASCIIstring");

        Assert.Equal(WireTypeKind.CharacterString, text.Kind);
        Assert.Equal(WireTextEncoding.Latin1, text.TextEncoding);
        Assert.Equal(WireArrayLayout.VariableCounted, text.Layout);
        Assert.Equal(4, text.FirstElementOffset);
        Assert.Equal(4, text.Boundary);
        Assert.Equal(1, text.ElementStride);
    }

    [Fact]
    public void HlaUnicodeString_UnverifiedRuleR11_IsAUtf16BigEndianStringOfTwoOctetUnits() {
        var text = Ieee1516().Type<WireStringType>("HLAunicodeString");

        Assert.Equal(WireTextEncoding.Utf16BigEndian, text.TextEncoding);
        Assert.Equal(4, text.Boundary);
        Assert.Equal(2, text.ElementStride);
    }

    [Theory]
    [InlineData("HLAtransportationName", WireTextEncoding.Utf16BigEndian)]
    [InlineData("HLAupdateRateName", WireTextEncoding.Utf16BigEndian)]
    public void VariableArrayOfACharacterType_IsAStringByItsElementName(string name, WireTextEncoding encoding) {
        Assert.Equal(encoding, Ieee1516().Type<WireStringType>(name).TextEncoding);
    }

    [Fact]
    public void DocumentVariableArrayOfAsciiChars_IsAString() {
        var model = Ieee1516(ArrayType("Callsign", "HLAASCIIchar", "Dynamic", "HLAvariableArray"));

        Assert.Equal(WireTextEncoding.Latin1, model.Type<WireStringType>("Callsign").TextEncoding);
    }

    [Theory]
    [InlineData("HLAoctet", "HLAvariableArray")]
    [InlineData("HLAoctetPairLE", "HLAvariableArray")]
    [InlineData("HLAASCIIchar", "HLAfixedArray")]
    public void OctetArraysAndFixedCharacterArrays_AreNotStrings(string element, string encoding) {
        var model = Ieee1516(ArrayType("Blob", element, "8", encoding));

        Assert.Equal(WireTypeKind.Array, model.Type("Blob").Kind);
        Assert.IsNotType<WireStringType>(model.Type("Blob"));
    }

    [Fact]
    public void StringName_OverAnElementOfTheWrongSize_StaysAGenericArray() {
        var model = Ieee1516(ArrayType("HLAASCIIstring", "HLAinteger32BE", "Dynamic", "HLAvariableArray"));

        Assert.Equal(WireTypeKind.Array, model.Type("HLAASCIIstring").Kind);
    }

    // ------------------------------------------------------------ encodings and conventions

    [Fact]
    public void ArrayWithoutEncoding_FixedCardinality_IsAFixedArrayWithArrayEncodingInferred() {
        var model = Ieee1516(ArrayType("Vector", "HLAfloat32BE", "3", null));

        var vector = model.Type<WireArrayType>("Vector");
        Assert.Equal(WireArrayLayout.Fixed, vector.Layout);
        Assert.Equal(WireAssumptions.ArrayEncodingInferred, vector.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Theory]
    [InlineData("Dynamic")]
    [InlineData("[1..3]")]
    [InlineData(null)]
    public void ArrayWithoutEncoding_OtherCardinality_IsUnresolvedWithUnsupportedEncoding(string? cardinality) {
        var model = Ieee1516(ArrayType("Vector", "HLAfloat32BE", cardinality, " "));

        Assert.Equal(WireFindingKind.UnsupportedEncoding, model.Type<WireUnresolvedType>("Vector").Reason);
        var finding = model.SingleFinding(WireFindingKind.UnsupportedEncoding, "Vector");
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
    }

    [Theory]
    [InlineData("RPRlengthlessArray")]
    [InlineData(" rprLENGTHLESSarray ")]
    public void LengthlessArray_FixedCardinality_IsAFixedArrayWithoutAssumptions(string encoding) {
        var model = Ieee1516(ArrayType("HullCode", "HLAoctet", "11", encoding));

        var hullCode = model.Type<WireArrayType>("HullCode");
        Assert.Equal(WireArrayLayout.Fixed, hullCode.Layout);
        Assert.Equal(11, hullCode.FixedSize);
        Assert.Equal(WireAssumptions.None, hullCode.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void LengthlessArray_DynamicCardinality_TakesItsLengthFromTheBuffer() {
        var model = Ieee1516(
            Record("Pair", "A:HLAinteger16BE", "B:HLAinteger16BE"),
            ArrayType("Pairs", "Pair", "Dynamic", "RPRlengthlessArray"));

        var pairs = model.Type<WireArrayType>("Pairs");
        Assert.Equal(WireArrayLayout.LengthFromBuffer, pairs.Layout);
        Assert.Equal(0, pairs.FirstElementOffset);
        Assert.Equal(4, pairs.ElementStride);
        Assert.Null(pairs.FixedSize);
        Assert.Equal(0, pairs.MinimumSize);
        Assert.Equal(2, pairs.Boundary);
        Assert.Equal(WireAssumptions.LengthFromBuffer, pairs.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void LengthlessArray_WithoutACardinality_IsUnresolvedWithUnsupportedConstruct() {
        var model = Ieee1516(ArrayType("Pairs", "HLAoctet", null, "RPRlengthlessArray"));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Pairs");
    }

    [Fact]
    public void CustomEncodingOutsideTheRegistry_IsUnresolvedWithUnsupportedEncodingNeverLengthless() {
        var model = Ieee1516(ArrayType("Pairs", "HLAoctet", "Dynamic", "PackedArray"));

        var pairs = model.Type<WireUnresolvedType>("Pairs");
        Assert.Equal(WireFindingKind.UnsupportedEncoding, pairs.Reason);
        Assert.Contains("PackedArray", model.SingleFinding(WireFindingKind.UnsupportedEncoding, "Pairs").Message);
    }

    [Fact]
    public void ArrayOfLengthFromBufferElements_IsNotInTailPositionAndUnresolved() {
        var model = Ieee1516(
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            ArrayType("Rests", "Rest", "2", "HLAfixedArray"));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Rests").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Rests");
    }

    // ----------------------------------------------------------------- unresolved parts

    [Fact]
    public void Array_OfAnUndefinedElement_KeepsItsLayoutWithAnUnresolvedElement() {
        var model = Ieee1516(ArrayType("Samples", "Fathoms", "Dynamic", "HLAvariableArray"));

        var samples = model.Type<WireArrayType>("Samples");
        Assert.False(samples.IsResolved);
        Assert.Equal(WireFindingKind.UndefinedDataType, Assert.IsType<WireUnresolvedType>(samples.ElementType).Reason);
        Assert.Null(samples.ElementStride);
        Assert.Equal(4, samples.Boundary);
        model.SingleFinding(WireFindingKind.UndefinedDataType, "Fathoms");
        Assert.True(model.HasErrors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("NA")]
    public void Array_WithoutAnElementDatatype_IsUnresolvedWithUnsupportedConstruct(string? element) {
        var model = Ieee1516(ArrayType("Samples", element, "Dynamic", "HLAvariableArray"));

        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Samples");
        Assert.IsType<WireUnresolvedType>(model.Type("Samples"));
    }

    [Fact]
    public void FixedArray_LargerThanIntMaxValue_IsUnresolvedWithUnsupportedConstruct() {
        var model = Ieee1516(ArrayType("Huge", "HLAfloat64BE", "2147483647", "HLAfixedArray"));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Huge").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Huge");
    }

    [Fact]
    public void FixedArray_OfExactlyIntMaxValueOctets_IsLaidOut() {
        // 2048 elements of 1,048,575 octets on a 1,048,576-octet boundary (R2a): 2047 strides and the last element.
        var model = Ieee1516(Basic("Chunk", "8388600", "Big"), ArrayType("Large", "Chunk", "2048", "HLAfixedArray"));

        Assert.Equal(int.MaxValue, model.Type<WireArrayType>("Large").FixedSize);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void FixedArray_OfMoreItemsThanADecoderWalks_IsUnresolvedWithUnsupportedConstruct() {
        var model = Ieee1516(ArrayType("AtLimit", "HLAtoken", "1048576", "HLAfixedArray"), ArrayType("PastLimit", "HLAtoken", "1048577", "HLAfixedArray"));

        Assert.Equal(0, model.Type<WireArrayType>("AtLimit").FixedSize);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("PastLimit").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "PastLimit");
    }

    [Fact]
    public void Array_OfAnHla13PrimitiveWithNoEncodingRule_RaisesThatFindingOnlyWhenUsed() {
        var unused = Hla13();
        var used = Hla13(ArrayType("Words", "wstring", "3", "HLAfixedArray"));

        Assert.Empty(unused.Findings);
        var finding = used.SingleFinding(WireFindingKind.UnsupportedConstruct, "wstring");
        Assert.False(used.Type("Words").IsResolved);
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
    }

    [Fact]
    public void MimArraysAndRecords_AreAllResolvedWithoutFindings() {
        var model = Ieee1516();

        var aggregates = model.Types.Where(t => t.Kind is WireTypeKind.Array or WireTypeKind.CharacterString or WireTypeKind.Record).ToList();
        Assert.Equal(17 + 4, aggregates.Count);
        Assert.All(aggregates, type => Assert.True(type.IsResolved, type.Name));
        Assert.Empty(model.Findings);
    }
}
