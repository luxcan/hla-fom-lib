using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>The HLA 1.3 primitives, as an HLA 1.3 document sees them.</summary>
public class Hla13PrimitiveTests {
    private static readonly WireModel Model = Hla13();

    public static TheoryData<string, int, PrimitiveKind> SizedPrimitives() => new() {
        { "octet", 1, PrimitiveKind.Octet },
        { "unsigned char", 1, PrimitiveKind.UnsignedInteger },
        { "char", 1, PrimitiveKind.Character },
        { "boolean", 1, PrimitiveKind.Boolean },
        { "bool", 1, PrimitiveKind.Boolean },
        { "short", 2, PrimitiveKind.SignedInteger },
        { "unsigned short", 2, PrimitiveKind.UnsignedInteger },
        { "long", 4, PrimitiveKind.SignedInteger },
        { "int", 4, PrimitiveKind.SignedInteger },
        { "unsigned long", 4, PrimitiveKind.UnsignedInteger },
        { "unsigned int", 4, PrimitiveKind.UnsignedInteger },
        { "long long", 8, PrimitiveKind.SignedInteger },
        { "unsigned long long", 8, PrimitiveKind.UnsignedInteger },
        { "float", 4, PrimitiveKind.FloatingPoint },
        { "double", 8, PrimitiveKind.FloatingPoint },
        { "wchar", 2, PrimitiveKind.Character },
    };

    [Theory]
    [MemberData(nameof(SizedPrimitives))]
    public void Hla13Primitive_UnverifiedRuleR2_IsBigEndianByConventionWhenWiderThanAnOctet(string name, int octets, PrimitiveKind kind) {
        var type = Model.Type<WireScalarType>(name);

        Assert.Equal(octets, type.FixedSize);
        Assert.Equal(octets, type.Boundary);
        Assert.Equal(kind, type.PrimitiveKind);
        Assert.Equal(octets > 1 ? Endianness.Big : Endianness.Unspecified, type.Endianness);
        Assert.Equal(octets > 1 ? WireAssumptions.ByteOrderAssumed : WireAssumptions.None, type.Assumptions);
        Assert.Equal(FomDataTypeOrigin.Hla13Primitive, type.DataType!.Origin);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("wstring")]
    [InlineData("long double")]
    public void Hla13Primitive_WithoutAKnownEncoding_IsUnresolvedButRaisesNothingWhileUnused(string name) {
        var type = Model.Type<WireUnresolvedType>(name);

        Assert.Equal(WireFindingKind.UnsupportedConstruct, type.Reason);
        Assert.Empty(Model.Findings);
        Assert.False(Model.HasErrors);
    }

    [Fact]
    public void Hla13Primitive_WithoutAKnownEncoding_IsReportedOnceADocumentTypeUsesIt() {
        var model = Hla13(Simple("CallSign", "string"), Simple("Motto", "string"));

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "string");
        Assert.Equal(DiagnosticSeverity.Error, finding.Severity);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("CallSign").Reason);
        Assert.True(model.HasErrors);
    }

    [Fact]
    public void EmptyHla13Document_ListsTheMimThenTheHla13PrimitivesWithoutFindings() {
        var names = Model.Types.Select(t => t.Name).ToList();

        // The MIM: 32 scalars and enumerations, 17 arrays and 4 records; then the 19 primitives.
        Assert.Equal(53 + 19, names.Count);
        Assert.Equal("HLAinteger16BE", names[0]);
        Assert.Equal("octet", names[53]);
        Assert.Equal("wstring", names[71]);
        Assert.Empty(Model.Findings);
    }

    [Fact]
    public void Ieee1516Document_DoesNotListTheHla13Primitives() {
        var model = Ieee1516();

        Assert.False(model.TryGetType("unsigned long", out _));
        Assert.DoesNotContain(model.Types, t => t.DataType!.Origin == FomDataTypeOrigin.Hla13Primitive);
    }

    [Fact]
    public void Hla13Document_FindsAPrimitiveWhateverItsInnerWhiteSpace() {
        Assert.Same(Model.Type("unsigned long"), Model.Type("  unsigned \t long "));
    }
}
