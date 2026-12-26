using System.IO;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>What IEEE 1516-2025 adds to the datatypes, and tables the library does not read.</summary>
public sealed class Ieee2025Tests {
    private const string Reference =
        "<referenceDataTypes><referenceDataType><name>TugReference</name><representation>HLAunicodeString</representation>" +
        "<referenceClass>HLAobjectRoot.Tug</referenceClass><referencedAttribute>Callsign</referencedAttribute>" +
        "<semantics>The tug at work</semantics></referenceDataType></referenceDataTypes>";

    [Fact]
    public void AReferenceDatatype_IsReadAsASimpleTypeOverItsRepresentation() {
        var result = Load("2025", Reference, "TugReference");

        Assert.Empty(result.Diagnostics);
        var reference = Assert.Single(result.Document.DataTypes.SimpleDataTypes);
        Assert.Equal(("TugReference", "HLAunicodeString"), (reference.Name, reference.Representation));
        Assert.Equal(
            "The tug at work (referenceClass=HLAobjectRoot.Tug; referencedAttribute=Callsign)", reference.Semantics);
    }

    [Theory]
    [InlineData("HLAunsignedInteger8", 8, Endianness.Little)]
    [InlineData("HLAunsignedInteger16BE", 16, Endianness.Big)]
    [InlineData("HLAunsignedInteger16LE", 16, Endianness.Little)]
    [InlineData("HLAunsignedInteger32BE", 32, Endianness.Big)]
    [InlineData("HLAunsignedInteger32LE", 32, Endianness.Little)]
    [InlineData("HLAunsignedInteger64BE", 64, Endianness.Big)]
    [InlineData("HLAunsignedInteger64LE", 64, Endianness.Little)]
    public void ANewBasicType_IsKnownToA2025DocumentOnly(string name, int bits, Endianness endianness) {
        var known = Load("2025", "", name);
        Assert.Empty(known.Diagnostics);
        Assert.True(known.Document.TryResolveDataType(name, out var dataType));
        var basic = Assert.IsType<BasicDataType>(dataType);
        Assert.Equal((bits, endianness, PrimitiveKind.UnsignedInteger), (basic.SizeInBits, basic.Endianness, basic.PrimitiveKind));
        Assert.Equal(FomDataTypeOrigin.StandardMim, basic.Origin);

        var unknown = Load("2010", "", name);
        Assert.Equal(FomDiagnosticCodes.DataTypeNotDefined, Assert.Single(unknown.Diagnostics).Code);
        Assert.False(unknown.Document.TryResolveDataType(name, out _));
    }

    [Fact]
    public void EveryTypeThe2025MimAdds_IsNewAndRefersOnlyToTypesA2025DocumentKnows() {
        var additions = StandardDataTypes.Mim2025Additions;

        Assert.Equal((7, 2, 10), (additions.BasicDataRepresentations.Count, additions.SimpleDataTypes.Count, additions.ArrayDataTypes.Count));
        Assert.All(additions.AllDataTypes(), added => Assert.False(StandardDataTypes.Mim.TryGetDataType(added.Name, out _)));
        Assert.All(
            additions.SimpleDataTypes.Select(simple => simple.Representation).Concat(additions.ArrayDataTypes.Select(array => array.DataType)),
            name => Assert.True(StandardDataTypes.TryGetMimDataType(name!, FomStandard.Ieee1516_2025, out _)));
    }

    [Fact]
    public void ADatatypeTableTheLibraryDoesNotRead_IsReportedOnce() {
        var result = Load("2025", "<knotDataTypes><knotData/></knotDataTypes><knotDataTypes/>", "HLAoctet");

        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal((FomDiagnosticCodes.XmlTableSkipped, DiagnosticSeverity.Warning), (warning.Code, warning.Severity));
        Assert.Contains("<knotDataTypes>", warning.Message);
        Assert.Equal("objectModel/dataTypes/knotDataTypes", warning.Path);
    }

    [Fact]
    public void AnotherTableTheLibraryDoesNotRead_IsAnInfo() {
        var result = Load("2010", "</dataTypes><serviceUtilization><connect/></serviceUtilization><dataTypes>", "HLAoctet");

        var info = Assert.Single(result.Diagnostics);
        Assert.Equal((FomDiagnosticCodes.XmlTableSkipped, DiagnosticSeverity.Info), (info.Code, info.Severity));
        Assert.Contains("<serviceUtilization>", info.Message);
    }

    /// <summary>Loads a FOM whose class Tug has one attribute of the given datatype.</summary>
    private static FomLoadResult Load(string edition, string dataTypes, string attributeType) {
        var xml = $"""
            <objectModel xmlns="http://standards.ieee.org/IEEE1516-{edition}">
              <objects><objectClass><name>HLAobjectRoot</name><objectClass><name>Tug</name>
                <attribute><name>Partner</name><dataType>{attributeType}</dataType></attribute>
              </objectClass></objectClass></objects>
              <dataTypes><basicDataRepresentations><basicData><name>Unused</name></basicData></basicDataRepresentations>{dataTypes}</dataTypes>
            </objectModel>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return FomLoader.Load(stream, "tugs.xml");
    }
}
