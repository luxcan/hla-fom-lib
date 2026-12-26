using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Every basic, simple and enumerated type of the IEEE 1516-2010 standard MIM, as an empty 1516 document sees it.</summary>
public class MimScalarTests {
    private static readonly WireModel Model = TestFoms.Ieee1516();

    public static TheoryData<string, int, Endianness, PrimitiveKind> MimBasics() => new() {
        { "HLAinteger16BE", 2, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger16LE", 2, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAinteger32BE", 4, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger32LE", 4, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAinteger64BE", 8, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger64LE", 8, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAfloat32BE", 4, Endianness.Big, PrimitiveKind.FloatingPoint },
        { "HLAfloat32LE", 4, Endianness.Little, PrimitiveKind.FloatingPoint },
        { "HLAfloat64BE", 8, Endianness.Big, PrimitiveKind.FloatingPoint },
        { "HLAfloat64LE", 8, Endianness.Little, PrimitiveKind.FloatingPoint },
        { "HLAoctetPairBE", 2, Endianness.Big, PrimitiveKind.Octet },
        { "HLAoctetPairLE", 2, Endianness.Little, PrimitiveKind.Octet },
        { "HLAoctet", 1, Endianness.Big, PrimitiveKind.Octet },
    };

    public static TheoryData<string, int, PrimitiveKind> MimSimples() => new() {
        { "HLAbyte", 1, PrimitiveKind.Octet },
        { "HLAcount", 4, PrimitiveKind.SignedInteger },
        { "HLAseconds", 4, PrimitiveKind.SignedInteger },
        { "HLAmsec", 4, PrimitiveKind.SignedInteger },
        { "HLAnormalizedFederateHandle", 4, PrimitiveKind.SignedInteger },
        { "HLAindex", 4, PrimitiveKind.SignedInteger },
        { "HLAinteger64Time", 8, PrimitiveKind.SignedInteger },
        { "HLAfloat64Time", 8, PrimitiveKind.FloatingPoint },
    };

    private static readonly string[] MimEnumerationNames = {
        "HLAboolean", "HLAfederateState", "HLAtimeState", "HLAownership", "HLAresignAction",
        "HLAorderType", "HLAswitch", "HLAsynchPointStatus", "HLAnormalizedServiceGroup",
    };

    public static TheoryData<string> MimEnumerations() => new(MimEnumerationNames);

    [Theory]
    [MemberData(nameof(MimBasics))]
    public void MimBasicType_UnverifiedRuleR2_HasItsSizeAsBoundaryAndItsOwnByteOrder(string name, int octets, Endianness endianness, PrimitiveKind kind) {
        var type = Model.Type<WireScalarType>(name);

        Assert.Equal(WireTypeKind.Scalar, type.Kind);
        Assert.Equal(octets, type.FixedSize);
        Assert.Equal(octets, type.MinimumSize);
        Assert.Equal(octets, type.Boundary);
        Assert.Equal(endianness, type.Endianness);
        Assert.Equal(kind, type.PrimitiveKind);
        Assert.Equal(WireAssumptions.None, type.Assumptions);
        Assert.True(type.IsResolved);
        Assert.Same(StandardDataTypes.Mim.BasicDataRepresentations.Single(b => b.Name == name), type.DataType);
    }

    [Fact]
    public void HlaOctet_IsOneOctetDeclaredBigEndian() {
        var octet = Model.Type<WireScalarType>("HLAoctet");

        Assert.Equal(1, octet.FixedSize);
        Assert.Equal(Endianness.Big, octet.Endianness);
    }

    [Theory]
    [MemberData(nameof(MimSimples))]
    public void MimSimpleType_UnverifiedRuleR4_EncodesAsItsRepresentationUnderItsOwnName(string name, int octets, PrimitiveKind kind) {
        var type = Model.Type<WireScalarType>(name);

        Assert.Equal(name, type.Name);
        Assert.IsType<SimpleDataType>(type.DataType);
        Assert.Equal(octets, type.FixedSize);
        Assert.Equal(octets, type.Boundary);
        Assert.Equal(Endianness.Big, type.Endianness);
        Assert.Equal(kind, type.PrimitiveKind);
        Assert.Equal(WireAssumptions.None, type.Assumptions);
    }

    [Theory]
    [InlineData("HLAASCIIchar", 1)]
    [InlineData("HLAunicodeChar", 2)]
    public void MimCharacterType_IsACharacterByName(string name, int octets) {
        var type = Model.Type<WireScalarType>(name);

        Assert.Equal(PrimitiveKind.Character, type.PrimitiveKind);
        Assert.Equal(octets, type.FixedSize);
        Assert.Equal(Endianness.Big, type.Endianness);
        Assert.Equal(WireAssumptions.InterpretationFromName, type.Assumptions);
    }

    [Theory]
    [MemberData(nameof(MimEnumerations))]
    public void MimEnumeration_UnverifiedRuleR4_EncodesAsHlaInteger32BEWithKnownValues(string name) {
        var type = Model.Type<WireEnumType>(name);

        Assert.Equal(WireTypeKind.Enumerated, type.Kind);
        Assert.Same(Model.Type("HLAinteger32BE"), type.Representation);
        Assert.Equal(4, type.FixedSize);
        Assert.Equal(4, type.Boundary);
        Assert.True(type.HasKnownValues);
        Assert.Equal(((EnumeratedDataType)type.DataType!).Enumerators, type.Enumerators);
    }

    [Fact]
    public void HlaBoolean_IsFalseZeroAndTrueOne() {
        var boolean = Model.Type<WireEnumType>("HLAboolean");

        Assert.True(boolean.TryGetEnumerator(0, out var falseValue));
        Assert.Equal("HLAfalse", falseValue!.Name);
        Assert.True(boolean.TryGetEnumerator(1, out var trueValue));
        Assert.Equal("HLAtrue", trueValue!.Name);
        Assert.False(boolean.TryGetEnumerator(2, out _));
    }

    [Fact]
    public void EmptyIeee1516Document_ListsEveryMimScalarAndEnumerationWithoutFindings() {
        var expected = MimBasics().Select(row => (string)row[0])
            .Concat(new[] { "HLAASCIIchar", "HLAunicodeChar" })
            .Concat(MimSimples().Select(row => (string)row[0]))
            .Concat(MimEnumerationNames);

        Assert.Equal(expected.OrderBy(n => n, StringComparer.Ordinal), Model.Types.Where(t => t.Kind is WireTypeKind.Scalar or WireTypeKind.Enumerated).Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Empty(Model.Findings);
        Assert.False(Model.HasErrors);
    }
}
