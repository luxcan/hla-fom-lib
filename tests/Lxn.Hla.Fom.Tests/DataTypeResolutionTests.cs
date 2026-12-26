using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// <see cref="FomDocument.TryResolveDataType"/>: the document first, then the standard MIM, then
/// the HLA 1.3 primitives for HLA 1.3 and unknown documents only, ignoring case.
/// </summary>
public sealed class DataTypeResolutionTests {
    // ---- order and origin --------------------------------------------------------------------

    [Fact]
    public void ADocumentType_IsFoundFirst_WithOriginDocument() {
        var document = Sealed(FomStandard.Ieee1516_2010, new SimpleDataType { Name = "Knots", Representation = "HLAfloat32BE" });

        Assert.True(document.TryResolveDataType("Knots", out var dataType));

        Assert.Same(document.DataTypes.SimpleDataTypes[0], dataType);
        Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin);
    }

    [Fact]
    public void AMimType_TheDocumentLacks_IsFoundInTheMim_WithOriginStandardMim() {
        var document = Sealed(FomStandard.Ieee1516_2010);

        Assert.True(document.TryResolveDataType("HLAboolean", out var dataType));

        Assert.Same(MimEntry("HLAboolean"), dataType);
        Assert.Equal(FomDataTypeOrigin.StandardMim, dataType.Origin);
        Assert.Equal(FomDataTypeKind.Enumerated, dataType.Kind);
    }

    /// <summary>A document that redefines a MIM name (as a FOM that includes the MIM does) wins over the catalogue.</summary>
    [Fact]
    public void ADocumentType_ShadowsTheMimEntryOfTheSameName() {
        var restated = new EnumeratedDataType { Name = "HLAboolean", Representation = "HLAoctet" };
        var document = Sealed(FomStandard.Ieee1516_2010, restated);

        Assert.True(document.TryResolveDataType("HLAboolean", out var dataType));

        Assert.Same(restated, dataType);
        Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin);
    }

    [Theory]
    [InlineData(FomStandard.Hla13)]
    [InlineData(FomStandard.Unknown)]
    public void AnHla13Primitive_IsFoundForHla13AndUnknownDocuments_WithOriginHla13Primitive(FomStandard standard) {
        var document = Sealed(standard);

        Assert.True(document.TryResolveDataType("unsigned long", out var dataType));

        Assert.Equal("unsigned long", dataType.Name);
        Assert.Equal(FomDataTypeOrigin.Hla13Primitive, dataType.Origin);
        Assert.Equal(PrimitiveKind.UnsignedInteger, ((BasicDataType)dataType).PrimitiveKind);
    }

    [Theory]
    [InlineData(FomStandard.Ieee1516_2000)]
    [InlineData(FomStandard.Ieee1516_2010)]
    [InlineData(FomStandard.Ieee1516_2025)]
    public void AnHla13Primitive_IsNotFoundForIeee1516Documents(FomStandard standard) {
        var document = Sealed(standard);

        Assert.False(document.TryResolveDataType("unsigned long", out var dataType));
        Assert.Null(dataType);
    }

    [Fact]
    public void AnHla13Document_StillFindsItsOwnTypesAndTheMimFirst() {
        var own = new BasicDataType { Name = "long", Size = "64" };
        var document = Sealed(FomStandard.Hla13, own);

        Assert.True(document.TryResolveDataType("long", out var shadowing));
        Assert.True(document.TryResolveDataType("HLAinteger32BE", out var mim));

        Assert.Same(own, shadowing);
        Assert.Equal(FomDataTypeOrigin.StandardMim, mim.Origin);
    }

    [Theory]
    [InlineData("unsigned  long")]
    [InlineData("unsigned\tlong")]
    [InlineData(" unsigned \r\n long ")]
    [InlineData("UNSIGNED   LONG")]
    public void AnHla13Primitive_IsFoundAfterWhiteSpaceIsCollapsed(string spelling) {
        var document = Sealed(FomStandard.Hla13);

        Assert.True(document.TryResolveDataType(spelling, out var dataType));

        Assert.Equal("unsigned long", dataType.Name);
    }

    [Fact]
    public void WhiteSpace_IsNotCollapsedForTheDocumentOrTheMim() {
        var document = Sealed(FomStandard.Hla13, new SimpleDataType { Name = "Wind Speed" });

        Assert.False(document.TryResolveDataType("Wind  Speed", out _));
        Assert.False(document.TryResolveDataType(" HLAboolean", out _));
    }

    // ---- the case rule -----------------------------------------------------------------------

    [Theory]
    [InlineData("knots")]
    [InlineData("KNOTS")]
    public void ADocumentType_IsFoundIgnoringCase(string name) {
        var document = Sealed(FomStandard.Ieee1516_2010, new SimpleDataType { Name = "Knots" });

        Assert.True(document.TryResolveDataType(name, out var dataType));

        Assert.Equal("Knots", dataType.Name);
    }

    [Theory]
    [InlineData("hlaboolean", "HLAboolean")]
    [InlineData("HLAUNICODESTRING", "HLAunicodeString")]
    public void AMimType_IsFoundIgnoringCase(string name, string expected) {
        Assert.True(Sealed(FomStandard.Ieee1516_2010).TryResolveDataType(name, out var dataType));

        Assert.Equal(expected, dataType.Name);
    }

    [Fact]
    public void AnHla13Primitive_IsFoundIgnoringCase() {
        Assert.True(Sealed(FomStandard.Hla13).TryResolveDataType("Double", out var dataType));

        Assert.Equal("double", dataType.Name);
    }

    // ---- misses and misuse -------------------------------------------------------------------

    [Theory]
    [InlineData("Metres")]
    [InlineData("")]
    [InlineData("HLAinteger32")]
    public void AnUnknownName_ReturnsFalseWithNullResult(string name) {
        var document = Sealed(FomStandard.Hla13, new SimpleDataType { Name = "Knots" });

        Assert.False(document.TryResolveDataType(name, out var dataType));
        Assert.Null(dataType);
    }

    [Fact]
    public void ANullName_Throws() {
        var error = Assert.Throws<ArgumentNullException>(() => Sealed(FomStandard.Ieee1516_2010).TryResolveDataType(null!, out _));

        Assert.Equal("name", error.ParamName);
    }

    [Fact]
    public void BeforeSeal_TheCurrentTablesAreSearched() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        Assert.False(document.TryResolveDataType("Knots", out _));

        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "Knots" });

        Assert.True(document.TryResolveDataType("Knots", out var dataType));
        Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin);
    }

    // ---- loaded documents --------------------------------------------------------------------

    [Fact]
    public void ALoadedModule_ResolvesItsOwnTypesAndTheMim() {
        var document = FomLoader.Load(TestFiles.Path("Completeness", "harbour-moorings.xml")).Document;

        Assert.True(document.TryResolveDataType("MooringKindEnum", out var own));
        Assert.True(document.TryResolveDataType("HLAunicodeString", out var mim));
        Assert.False(document.TryResolveDataType("Float32Harbour", out _));

        Assert.Equal(FomDataTypeOrigin.Document, own.Origin);
        Assert.Equal(FomDataTypeOrigin.StandardMim, mim.Origin);
    }

    [Fact]
    public void ALoadedHla13Federation_ResolvesAPrimitiveSpelling() {
        var document = FomLoader.Load(TestFiles.Path("Hla13Merge", "harbour.fed")).Document;
        Assert.Equal(FomStandard.Hla13, document.Standard);

        Assert.True(document.TryResolveDataType("short", out var dataType));

        Assert.Equal(FomDataTypeOrigin.Hla13Primitive, dataType.Origin);
        Assert.Equal(16, ((BasicDataType)dataType).SizeInBits);
    }

    [Fact]
    public void ParsedBasicTypes_HaveNoPrimitiveKind() {
        var document = Sealed(FomStandard.Ieee1516_2010, new BasicDataType { Name = "HLAinteger32BE", Size = "32", Endian = "Big" });

        Assert.True(document.TryResolveDataType("HLAinteger32BE", out var dataType));

        Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin);
        Assert.Null(((BasicDataType)dataType).PrimitiveKind);
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static FomDocument Sealed(FomStandard standard, params FomDataType[] dataTypes) {
        var document = new FomDocument { Standard = standard };
        foreach (var dataType in dataTypes) {
            switch (dataType) {
                case BasicDataType basic:
                    document.DataTypes.BasicDataRepresentations.Add(basic);
                    break;
                case SimpleDataType simple:
                    document.DataTypes.SimpleDataTypes.Add(simple);
                    break;
                case EnumeratedDataType enumerated:
                    document.DataTypes.EnumeratedDataTypes.Add(enumerated);
                    break;
                default:
                    throw new ArgumentException($"No table for {dataType.Kind} in this helper.", nameof(dataTypes));
            }
        }

        document.Seal();
        return document;
    }

    private static FomDataType MimEntry(string name) =>
        StandardDataTypes.Mim.AllDataTypes().Single(t => t.Name == name);
}
