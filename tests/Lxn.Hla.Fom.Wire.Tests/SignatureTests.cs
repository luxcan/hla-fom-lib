using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Layout;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireType.Signature: the grammar of docs/wire-design.md, "Signatures", name-blindness and stability.</summary>
public class SignatureTests {
    [Theory]
    [InlineData("HLAinteger32BE", "i32be")]
    [InlineData("HLAinteger16LE", "i16le")]
    [InlineData("HLAfloat64LE", "f64le")]
    [InlineData("HLAoctet", "x8")]
    [InlineData("HLAoctetPairBE", "x16be")]
    [InlineData("HLAASCIIchar", "c8")]
    [InlineData("HLAunicodeChar", "c16be")]
    [InlineData("HLAcount", "i32be")]
    [InlineData("HLAboolean", "e(i32be)")]
    [InlineData("HLAASCIIstring", "sa")]
    [InlineData("HLAunicodeString", "su")]
    [InlineData("HLAtransportationName", "su")]
    [InlineData("HLAopaqueData", "x8[#]")]
    [InlineData("HLAtoken", "x8[0]")]
    [InlineData("HLAhandleList", "x8[#][#]")]
    [InlineData("HLAinteractionSubscription", "{x8[#],e(i32be)}")]
    public void MimTypes_HaveTheDocumentedSignatures(string name, string signature) {
        Assert.Equal(signature, Ieee1516().Type(name).Signature);
    }

    [Theory]
    [InlineData("unsigned char", "u8")]
    [InlineData("boolean", "b8")]
    [InlineData("unsigned short", "u16be")]
    [InlineData("long long", "i64be")]
    [InlineData("string", "?")]
    public void Hla13Primitives_HaveTheDocumentedSignatures(string name, string signature) {
        Assert.Equal(signature, Hla13().Type(name).Signature);
    }

    [Fact]
    public void Scalars_WithoutAKnownInterpretation_AreOctetsAndRprUnsignedNamesAreUnsigned() {
        var model = Ieee1516(Basic("Raw24", "24", "Little"), Basic("RPRunsignedInteger16BE", "16", "Big"));

        Assert.Equal("x24le", model.Type("Raw24").Signature);
        Assert.Equal("u16be", model.Type("RPRunsignedInteger16BE").Signature);
    }

    [Fact]
    public void Enumeration_IsItsRepresentationInsideE() {
        var model = Ieee1516(Enumerated("Mode", "HLAoctet", "Off=0", "On=1"));

        Assert.Equal("e(x8)", model.Type("Mode").Signature);
    }

    [Fact]
    public void Arrays_WriteFixedCountedAndLengthFromBufferCounts() {
        var model = Ieee1516(
            ArrayType("Vector", "HLAfloat32BE", "3", "HLAfixedArray"),
            ArrayType("Samples", "HLAfloat64BE", "Dynamic", "HLAvariableArray"),
            Record("Pair", "A:HLAinteger16BE", "B:HLAinteger16BE"),
            ArrayType("Pairs", "Pair", "Dynamic", "RPRlengthlessArray"));

        Assert.Equal("f32be[3]", model.Type("Vector").Signature);
        Assert.Equal("f64be[#]", model.Type("Samples").Signature);
        Assert.Equal("{i16be*2}[*]", model.Type("Pairs").Signature);
    }

    [Fact]
    public void Records_StayNestedAndCollapseRunsOfIdenticalAdjacentFields() {
        var model = RprFixtures.SpatialModel();

        Assert.Equal("{f64be*3}", model.Type("WorldLocationStruct").Signature);
        Assert.Equal("{{f64be*3},e(x8),{f32be*3}*2}", model.Type("SpatialFPStruct").Signature);
    }

    [Fact]
    public void Record_RunsAreOnlyAdjacent() {
        var model = Ieee1516(Record("Mixed", "A:HLAoctet", "B:HLAinteger16BE", "C:HLAoctet", "D:HLAoctet"));

        Assert.Equal("{x8,i16be,x8*2}", model.Type("Mixed").Signature);
    }

    [Fact]
    public void Variant_ListsAlternativesBySmallestValueWithHlaOtherLast() {
        var model = Ieee1516(
            Enumerated("Kind", "HLAoctet", "None=1", "Point=2", "Line=3", "Area=4"),
            Record("Location", "X:HLAfloat64BE", "Y:HLAfloat64BE", "Z:HLAfloat64BE"),
            Variant("Shape", "Kind", "Kind", "Rest=HLAother:", "Geometry=Line, Point:Location", "Empty=None:"));

        Assert.Equal("<e(x8)|1:-;2/3:{f64be*3};*:->", model.Type("Shape").Signature);
    }

    [Fact]
    public void Spatial_SignatureNamesEveryValueThatSelectsAnAlternative() {
        Assert.Equal(
            "<e(x8)|1:{{f64be*3},e(x8),{f32be*3}};2:{{f64be*3},e(x8),{f32be*3}*2};3:{{f64be*3},e(x8),{f32be*3}*3};4:{{f64be*3},e(x8),{f32be*3}*4};5:{{f64be*3},e(x8),{f32be*3}*3};6:{{f64be*3},e(x8),{f32be*3}*2};7:{{f64be*3},e(x8),{f32be*3}*3};8:{{f64be*3},e(x8),{f32be*3}*4};9:{{f64be*3},e(x8),{f32be*3}*3}>",
            RprFixtures.SpatialModel().Type("SpatialVariantStruct").Signature);
    }

    [Fact]
    public void Variant_AlternativeNoValueSelectsButWithData_IsWrittenSoTheWiderPayloadTellsTheVariantsApart() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1"),
            Variant("Narrow", "Mode", "Mode", "Small=A:HLAinteger16BE"),
            Variant("Widened", "Mode", "Mode", "Small=A:HLAinteger16BE", "Wide=Bogus:HLAfloat64BE"));

        var narrow = model.Type<WireVariantType>("Narrow");
        var widened = model.Type<WireVariantType>("Widened");
        Assert.Equal("<e(x8)|1:i16be>", narrow.Signature);
        Assert.Equal("<e(x8)|1:i16be;:f64be>", widened.Signature);
        Assert.Equal(2, narrow.Alternatives[0].PayloadOffset);
        Assert.Equal(8, widened.Alternatives[0].PayloadOffset);
        model.SingleFinding(WireFindingKind.InconsistentDefinition, "Widened");
    }

    [Fact]
    public void Variant_SecondHlaOtherWithData_IsWrittenBeforeTheDefault() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1", "B=2"),
            Variant("Tagged", "Mode", "Mode", "Rest=HLAother:", "Short=B:HLAinteger16BE", "More=HLAother:HLAfloat64BE"));

        Assert.Equal("<e(x8)|2:i16be;:f64be;*:->", model.Type("Tagged").Signature);
    }

    [Fact]
    public void Variant_AlternativeNeitherSelectedNorCarryingData_IsLeftOut() {
        var model = Ieee1516(
            Enumerated("Mode", "HLAoctet", "A=1"),
            Variant("Plain", "Mode", "Mode", "Small=A:HLAinteger16BE"),
            Variant("WithEmpty", "Mode", "Mode", "Small=A:HLAinteger16BE", "Nothing=Bogus:"));

        Assert.Equal(model.Type("Plain").Signature, model.Type("WithEmpty").Signature);
    }

    [Fact]
    public void Signature_DoublingAtEveryLevel_StopsAtTheLimitWithUnsupportedConstructAndKeepsLowerTypes() {
        // L0 = {x8}; Ln = {L(n-1), x8, L(n-1)}: the signature is 10 * 2^n - 6 characters, so L12 is
        // 40,954 and L13 (81,914) is the first above the limit; 24 levels would be about 168 million.
        var types = new List<FomDataType> { Record("L0", "A:HLAoctet") };
        for (var level = 1; level < 24; level++) {
            types.Add(Record($"L{level}", $"Low:L{level - 1}", "Mid:HLAoctet", $"High:L{level - 1}"));
        }

        var watch = Stopwatch.StartNew();
        var model = Ieee1516(types.ToArray());
        watch.Stop();

        Assert.True(watch.Elapsed.TotalSeconds < 10, $"Create took {watch.Elapsed}.");
        Assert.Equal(40954, model.Type<WireRecordType>("L12").Signature.Length);
        Assert.True(model.Type("L12").IsResolved);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("L13").Reason);
        Assert.Equal("{?,x8,?}", model.Type<WireRecordType>("L14").Signature);
        Assert.False(model.Type<WireRecordType>("L23").IsResolved);
        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "L13");
        Assert.Contains("signature", finding.Message);
    }

    [Fact]
    public void Signature_AtTheLimit_IsKeptAndOneCharacterMoreIsUnsupportedConstruct() {
        // Alternating fields never form a run: {x8,i16be,...,x8,i16be,x8*2} is 9 * pairs + 6 characters.
        const int pairs = 7281;
        var fields = Enumerable.Range(0, pairs)
            .SelectMany(pair => new[] { $"A{pair}:HLAoctet", $"B{pair}:HLAinteger16BE" })
            .Concat(new[] { "Y:HLAoctet", "Z:HLAoctet" })
            .ToArray();
        var model = Ieee1516(
            Record("Wide", fields),
            ArrayType("Wides", "Wide", "1", "HLAfixedArray"));

        Assert.Equal(TypeSignature.MaxLength - 1, model.Type<WireRecordType>("Wide").Signature.Length);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Wides").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Wides");
    }

    [Fact]
    public void Signature_OfAVariantAboveTheLimit_IsUnsupportedConstruct() {
        var types = new List<FomDataType> { Record("L0", "A:HLAoctet"), Enumerated("Mode", "HLAoctet", "A=1", "B=2") };
        for (var level = 1; level <= 12; level++) {
            types.Add(Record($"L{level}", $"Low:L{level - 1}", "Mid:HLAoctet", $"High:L{level - 1}"));
        }

        types.Add(Variant("Choice", "Mode", "Mode", "First=A:L12", "Second=B:L12"));
        var model = Ieee1516(types.ToArray());

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Choice").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Choice");
    }

    [Fact]
    public void Signatures_AreNameBlind() {
        var model = Ieee1516(
            Record("Position", "North:HLAfloat64BE", "East:HLAfloat64BE"),
            Record("Velocity", "Forward:HLAfloat64BE", "Right:HLAfloat64BE"),
            Simple("Metres", "HLAfloat64BE"));

        Assert.Equal(model.Type("Position").Signature, model.Type("Velocity").Signature);
        Assert.Equal(model.Type("HLAfloat64BE").Signature, model.Type("Metres").Signature);
    }

    [Fact]
    public void Signatures_TellByteOrderAndNestingApart() {
        var model = Ieee1516(
            Record("Big", "A:HLAfloat32BE", "B:HLAfloat32BE", "C:HLAfloat32BE"),
            Record("Little", "A:HLAfloat32LE", "B:HLAfloat32LE", "C:HLAfloat32LE"),
            ArrayType("Triple", "HLAfloat32BE", "3", "HLAfixedArray"),
            Record("Inner", "A:HLAoctet"),
            Record("Nested", "Inner:Inner", "B:HLAinteger32BE"),
            Record("Flat", "A:HLAoctet", "B:HLAinteger32BE"));

        Assert.NotEqual(model.Type("Big").Signature, model.Type("Little").Signature);
        Assert.NotEqual(model.Type("Big").Signature, model.Type("Triple").Signature);
        Assert.Equal("{{x8},i32be}", model.Type("Nested").Signature);
        Assert.NotEqual(model.Type("Nested").Signature, model.Type("Flat").Signature);
    }

    [Fact]
    public void Signatures_AreStableAcrossModelsOfTheSameDocument() {
        var document = Document(FomStandard.Ieee1516_2010, RprFixtures.SpatialTypes());

        var first = WireModel.Create(document).Types.Select(t => t.Name + "=" + t.Signature);
        var second = WireModel.Create(document).Types.Select(t => t.Name + "=" + t.Signature);

        Assert.Equal(first, second);
    }
}
