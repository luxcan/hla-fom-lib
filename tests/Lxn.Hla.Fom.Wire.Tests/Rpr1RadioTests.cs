using System;
#if NET
using System.Collections.Generic;
#endif
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.Rpr1RecordTests;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The radio types of RPR FOM 1.0: the optional modulation record (note 52) and the spherical harmonic
/// antenna (note 12), alone and in a list of antenna patterns. Every expected octet is worked out by hand.
/// </summary>
public class Rpr1RadioTests {
    private const string Harmonic = "SphericalHarmonicAntennaStruct";
    private const string Modulation = "ModulationStruct";
    private const string Pattern = "AntennaPatternStruct";

    /// <summary>One SINCGARS record: 1, 2, 3, StartOfMessage, padding, 4, 5, 6; 15 octets.</summary>
    private const string Sincgars = "0001 0002 0003 01 00 00000004 0005 06";

    private static readonly WireModel Model = WireModel.Create(Rpr1Document());

    // ------------------------------------------------------------- modulation (note 52)

    [Fact]
    public void Modulation_IsAbsentOrOneRecord() {
        var type = Model.Type(Modulation);

        Assert.True(type.IsResolved);
        Assert.Equal(0, type.MinimumSize);
        type.AssertBothWays(new WireValueBuilder(type, null).Count("SINCGARModulation", 0), new OctetWriter());
        type.AssertBothWays(SetSincgars(new WireValueBuilder(type, null), "SINCGARModulation[0]"), new OctetWriter().Octets(Octets(Sincgars)));
    }

    [Theory]
    [InlineData("0+")]
    [InlineData("1+")]
    [InlineData("Dynamic")]
    public void ModulationList_HoldsOnlyRecordsThatArePresent(string cardinality) {
        var list = Member(Modulation, cardinality);

        Assert.Equal("ModulationStruct[]", list.Name);
        Assert.Equal((0, null), (list.Cardinality.Minimum, list.Cardinality.Maximum));
        Assert.Equal(15, list.ElementType.FixedSize);
        Assert.Equal("{{i16be*3,e(u8),x8,i32be,i16be,x8}}[~*]", list.Signature);
        list.AssertBothWays(new WireValueBuilder(list, "M").Count("M", 0), new OctetWriter());
        list.AssertBothWays(SetSincgars(new WireValueBuilder(list, "M"), "M[0].SINCGARModulation"), new OctetWriter().Octets(Octets(Sincgars)));

        var two = list.Decode(Octets(Sincgars + Sincgars), "M");
        Assert.Empty(two.Findings);
        Assert.Equal(2, two.Value.CountAsWritten);
        Assert.Equal(4, two.Value.Number("M[1].SINCGARModulation.FHSynchronizationTimeOffset"));
        Assert.Equal(17, list.Resolve("M", "M[1].SINCGARModulation.HopSetID").Offset);
        Assert.Equal(30, list.EncodedSize("M", WireChoices.Empty.WithCount("M", 2)));
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(14, 0)]
    [InlineData(16, 15)]
    public void ModulationList_WithARecordCutOff_IsAPartialElement(int length, int start) {
        var octets = Octets(Sincgars + Sincgars).Take(length).ToArray();

        Member(Modulation, "0+").Decode(octets, "M").Single(WireFindingKind.PartialElement).AssertAt(start, length - start, $"M[{start / 15}]");
    }

    /// <summary>With a stated number of them, or in a record, nothing says which are absent.</summary>
    [Theory]
    [InlineData("2")]
    [InlineData("0-1")]
    [InlineData("[0..3]")]
    [InlineData("1+ (Size)")]
    public void ModulationMember_OfAnyOtherCardinality_IsUnresolved(string cardinality) {
        var attribute = Attribute("M", Modulation, cardinality);
        var model = WireModel.Create(ShipDocument(FomStandard.Hla13, new[] { attribute }, Rpr1Types()));

        Assert.False(model.MemberType(attribute).IsResolved);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, Modulation);
    }

    [Fact]
    public void ListOfRecordsWithMoreThanAnOptionalField_IsUnresolved() {
        var attribute = Attribute("M", "Lamp", "0+");
        var model = WireModel.Create(ShipDocument(
            FomStandard.Hla13,
            new[] { attribute },
            ComplexType("Lamp", Component("Code", "short", "1"), Component("Depth", "short", "0-1"))));

        Assert.False(model.MemberType(attribute).IsResolved);
    }

    // ------------------------------------------------------------- spherical harmonic antenna (note 12)

    [Fact]
    public void Harmonic_IsLaidOutByItsOrder() {
        var record = Model.Type<WireRecordType>(Harmonic);

        Assert.Empty(Model.Findings);
        Assert.Equal("{u8,~f32be[=0h],e(u8)}", record.Signature);
        Assert.Equal(new int?[] { 0, 1, null }, record.Fields.Select(field => field.Offset));
        Assert.Null(record.FixedSize);
        Assert.True((record.Assumptions & WireAssumptions.RprEncoding) != 0);
        Assert.False(record.TakesRemainder);
    }

    [Theory]
    [InlineData(0, 1, 6)]
    [InlineData(1, 4, 18)]
    [InlineData(2, 9, 38)]
    [InlineData(255, 65536, 262146)]
    public void Harmonic_OfOrderN_HasTheSquareOfNPlusOneCoefficients(int order, int coefficients, int size) {
        var type = Model.Type(Harmonic);
        var builder = new WireValueBuilder(type, "H");
        var expected = new OctetWriter().Octet((byte)order);
        for (var index = 0; index < coefficients; index++) {
            builder.Set($"H.Coefficients[{index}]", 1.0);
            expected.Float32(1);
        }

        type.AssertBothWays(builder.Enumerator("H.ReferenceSystem", "WorldCoordinates"), expected.Octet(1));

        var choices = WireChoices.Empty.WithCount("H.Coefficients", coefficients);
        Assert.Equal(size, type.EncodedSize("H", choices));
        Assert.Equal(size - 5, type.Resolve("H", $"H.Coefficients[{coefficients - 1}]", choices).Offset);
        type.ResolveFails("H", "H.ReferenceSystem", choices, WireFindingKind.OffsetDependsOnData);
        var value = type.Decode(expected.ToArray(), "H").Value;
        Assert.Equal(order, value.Number("H.Order"));
        Assert.Equal(coefficients, value.Find("H.Coefficients").CountAsWritten);
    }

    [Theory]
    [InlineData("", WireFindingKind.TooShort, 0, 1, "H.Order")]
    [InlineData("00", WireFindingKind.CountExceedsRemaining, 1, 0, "H.Coefficients")]
    [InlineData("01 3F800000 3F800000 3F800000 01", WireFindingKind.CountExceedsRemaining, 1, 13, "H.Coefficients")]
    [InlineData("FF 3F800000", WireFindingKind.CountExceedsRemaining, 1, 4, "H.Coefficients")]
    [InlineData("00 3F800000", WireFindingKind.TooShort, 5, 1, "H.ReferenceSystem")]
    public void Harmonic_ThatIsCutOff(string octets, WireFindingKind kind, int offset, int length, string path) {
        Model.Type(Harmonic).Decode(Octets(octets), "H").Single(kind).AssertAt(offset, length, path);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Harmonic_WhoseCoefficientsAreNoSquare_HasNoOrder(int coefficients) {
        Builder().Enumerator("ReferenceSystem", "WorldCoordinates").Octets("Coefficients", new byte[4 * coefficients]).Build(out var unset);
        Builder().Enumerator("ReferenceSystem", "WorldCoordinates").Octets("Coefficients", new byte[4 * coefficients]).Set("Order", 1).Build(out var set);

        foreach (var finding in new[] { Assert.Single(unset), Assert.Single(set) }) {
            Assert.Equal(WireFindingKind.ValueOutOfRange, finding.Kind);
            Assert.Equal("a square number of elements", finding.Expected);
            finding.AssertAt(0, 1, "Order");
        }
    }

    [Fact]
    public void Harmonic_OrderMustFitItsOctetAndAgree() {
        var octets = Builder().Enumerator("ReferenceSystem", "WorldCoordinates").Octets("Coefficients", new byte[4 * 257 * 257]).Build(out var findings);
        Assert.Equal(0, octets[0]);
        Assert.Equal((WireFindingKind.ValueOutOfRange, "Order", "256"), Key(Assert.Single(findings)));

        octets = Builder().Enumerator("ReferenceSystem", "WorldCoordinates").Count("Coefficients", 4).Octets("Coefficients", new byte[16]).Set("Order", 2).Build(out findings);
        Assert.Equal(2, octets[0]);
        Assert.Equal((WireFindingKind.ValueOutOfRange, "Order", "2"), Key(Assert.Single(findings)));
        Assert.Equal("1", findings[0].Expected);

        static (WireFindingKind, string, string?) Key(WireFinding finding) => (finding.Kind, finding.FieldPath, finding.Actual);
    }

    [Theory]
    [InlineData("Order", "unsigned long", "1")]
    [InlineData("Order", "char", "2")]
    [InlineData("Coefficients", "double", "1+")]
    [InlineData("Coefficients", "float", "0+")]
    [InlineData("ReferenceSystem", "short", "1")]
    [InlineData("ReferenceSystem", "AntennaPatternTypeEnum32", "1")]
    public void Harmonic_OfAnotherShape_IsNotGuessed(string field, string dataType, string cardinality) {
        var changed = Rpr1Types().OfType<FixedRecordDataType>().Single(type => type.Name == Harmonic).Fields
            .Select(item => Component(item.Name, item.Name == field ? dataType : item.DataType!, item.Name == field ? cardinality : item.Cardinality.Text));
        var model = Hla13(
            Enumerated("ReferenceSystemEnum8", null, "WorldCoordinates=1"),
            Enumerated("AntennaPatternTypeEnum32", null, "Beam=1"),
            ComplexType(Harmonic, changed.ToArray()));

        Assert.Equal("Coefficients", model.SingleFinding(WireFindingKind.UnsupportedConstruct, Harmonic).FieldPath);
    }

    // ------------------------------------------------------------- antenna patterns

    [Fact]
    public void AntennaPatterns_OfEveryKindFollowOneAnother() {
        var list = Member(Pattern, "0+");
        var expected = new OctetWriter()
            .Int32(0)
            .Int32(2).Octet(0).Float32(1).Octet(1)
            .Int32(1).Float32(1).Float32(2).Float32(3).Float32(4).Float32(5).Octet(2).Octet(0).Int16(0).Float32(6).Float32(7).Float32(8);
        var builder = new WireValueBuilder(list, "P")
            .Choose("P[0]", "OmniDirectional")
            .Choose("P[1]", "SphericalHarmonic")
            .Set("P[1].Coefficients[0]", 1.0).Enumerator("P[1].ReferenceSystem", "WorldCoordinates")
            .Choose("P[2]", "Beam")
            .Set("P[2].BeamOrientation.Psi", 1.0).Set("P[2].BeamOrientation.Theta", 2.0).Set("P[2].BeamOrientation.Phi", 3.0)
            .Set("P[2].BeamAzimuthBeamwidth", 4.0).Set("P[2].BeamElevationBeamwidth", 5.0)
            .Enumerator("P[2].ReferenceSystem", "EntityCoordinates").Octets("P[2].Padding1", 0).Set("P[2].Padding2", 0)
            .Set("P[2].Ez", 6.0).Set("P[2].Ex", 7.0).Set("P[2].BeamPhaseAngle", 8.0);

        list.AssertBothWays(builder, expected);

        var value = list.Decode(expected.ToArray(), "P").Value;
        Assert.Equal(new[] { 0, 4, 14 }, value.Children.Select(child => child.Offset));
        Assert.Equal(1, value.Number("P[1].Coefficients[0]"));
        Assert.Equal(8, value.Number("P[2].BeamPhaseAngle"));
        var choices = WireChoices.Empty.WithCount("P", 3)
            .WithAlternative("P[0]", "OmniDirectional").WithAlternative("P[1]", "SphericalHarmonic").WithAlternative("P[2]", "Beam")
            .WithCount("P[1].Coefficients", 1);
        Assert.Equal(54, list.EncodedSize("P", choices));
        Assert.Equal(5, list.ElementType.Resolve("A", "A.Coefficients[0]", WireChoices.Empty.WithAlternative("A", "SphericalHarmonic")).Offset);
    }

    // ------------------------------------------------------------- hostile octets and allocation

    [Fact]
    public void RandomOctets_NeverThrow() {
        var random = new Random(20261228);
        foreach (var type in new[] { Model.Type(Harmonic), Model.Type(Modulation), Member(Modulation, "0+"), Member(Pattern, "0+") }) {
            for (var trial = 0; trial < 300; trial++) {
                var octets = new byte[random.Next(0, 60)];
                for (var index = 0; index < octets.Length; index++) {
                    octets[index] = (byte)(random.Next(4) == 0 ? random.Next(256) : random.Next(3));
                }

                type.Decode(octets);
            }
        }
    }

#if NET
    [Theory]
    [InlineData(Pattern, "00000000 00000002 01 3F800000 3F800000 3F800000 3F800000 01")]
    [InlineData(Modulation, Sincgars)]
    public void Validate_AllocatesNothingOnWellFormedInput(string name, string text) {
        var type = Member(name, "0+");
        var octets = Octets(text);
        var findings = new List<WireFinding>();
        for (var warmUp = 0; warmUp < 3; warmUp++) {
            Assert.True(WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings));
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        WireDecoder.Validate(type, octets, 0, octets.Length, "Root", findings);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Empty(findings);
    }
#endif

    private static WireValueBuilder Builder() => new(Model.Type(Harmonic), null);

    private static WireValueBuilder SetSincgars(WireValueBuilder builder, string path) => builder
        .Set(path + ".FHNetID", 1).Set(path + ".HopSetID", 2).Set(path + ".LockoutSetID", 3)
        .Enumerator(path + ".StartOfMessage", "StartOfMessage").Octets(path + ".Padding", 0)
        .Set(path + ".FHSynchronizationTimeOffset", 4).Set(path + ".TransmissionSecurityKey", 5).Octets(path + ".ClearChannel", 6);

    private static WireArrayType Member(string typeName, string cardinality) {
        var attribute = Attribute("V", typeName, cardinality);
        return Assert.IsType<WireArrayType>(WireModel.Create(ShipDocument(FomStandard.Hla13, new[] { attribute }, Rpr1Types())).MemberType(attribute));
    }
}
