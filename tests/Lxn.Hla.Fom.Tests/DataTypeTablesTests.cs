using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The datatype base (<see cref="FomDataType.Kind"/>, <see cref="FomDataType.Origin"/>) and the
/// tables' walk and case-insensitive lookup.
/// </summary>
public sealed class DataTypeTablesTests {
    [Fact]
    public void EveryDataTypeKind_IsReportedByItsType() {
        Assert.Equal(FomDataTypeKind.Basic, new BasicDataType().Kind);
        Assert.Equal(FomDataTypeKind.Simple, new SimpleDataType().Kind);
        Assert.Equal(FomDataTypeKind.Enumerated, new EnumeratedDataType().Kind);
        Assert.Equal(FomDataTypeKind.Array, new ArrayDataType().Kind);
        Assert.Equal(FomDataTypeKind.FixedRecord, new FixedRecordDataType().Kind);
        Assert.Equal(FomDataTypeKind.VariantRecord, new VariantRecordDataType().Kind);
    }

    [Fact]
    public void FomDataType_CannotBeDerivedOutsideTheLibrary() {
        Assert.Empty(typeof(FomDataType).GetConstructors());
        Assert.DoesNotContain(
            typeof(FomDataType).GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
            constructor => constructor.IsFamily || constructor.IsFamilyOrAssembly);
    }

    [Fact]
    public void LoadedDataTypes_ComeFromTheDocument() {
        var document = FomLoader.Load(TestFiles.Path("Completeness", "harbour-moorings.xml")).Document;

        Assert.NotEmpty(document.DataTypes.AllDataTypes());
        Assert.All(document.DataTypes.AllDataTypes(), dataType => Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin));
    }

    [Fact]
    public void AllDataTypes_IsInTableOrderThenDeclarationOrder() {
        var tables = SealedTables(out var basic, out var simple1, out var simple2, out var enumerated, out var array, out var record, out var variant);

        Assert.Equal(new FomDataType[] { basic, simple1, simple2, enumerated, array, record, variant }, tables.AllDataTypes());
    }

    [Fact]
    public void AllDataTypes_OnASealedDocument_IsBuiltOnce() {
        var tables = SealedTables(out _, out _, out _, out _, out _, out _, out _);

        Assert.Same(tables.AllDataTypes(), tables.AllDataTypes());
        Assert.Equal(7, tables.AllDataTypes().Count);
    }

    [Fact]
    public void AllDataTypes_OnALoadedDocument_HoldsEveryTable() {
        var tables = FomLoader.Load(TestFiles.Path("Completeness", "harbour-moorings.xml")).Document.DataTypes;

        var expected = tables.BasicDataRepresentations.Cast<FomDataType>()
            .Concat(tables.SimpleDataTypes)
            .Concat(tables.EnumeratedDataTypes)
            .Concat(tables.ArrayDataTypes)
            .Concat(tables.FixedRecordDataTypes)
            .Concat(tables.VariantRecordDataTypes);
        Assert.Equal(expected, tables.AllDataTypes());
    }

    [Theory]
    [InlineData("Speed")]
    [InlineData("speed")]
    [InlineData("SPEED")]
    public void TryGetDataType_IgnoresCase(string name) {
        var tables = SealedTables(out _, out var simple1, out _, out _, out _, out _, out _);

        Assert.True(tables.TryGetDataType(name, out var found));
        Assert.Same(simple1, found);
    }

    [Fact]
    public void TryGetDataType_FindsEveryKind() {
        var tables = SealedTables(out var basic, out var simple1, out var simple2, out var enumerated, out var array, out var record, out var variant);

        foreach (var dataType in new FomDataType[] { basic, simple1, simple2, enumerated, array, record, variant }) {
            Assert.True(tables.TryGetDataType(dataType.Name, out var found), dataType.Name);
            Assert.Same(dataType, found);
        }
    }

    [Fact]
    public void TryGetDataType_ARepeatedName_FindsTheFirstByTableThenDeclarationOrder() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var laterTable = new SimpleDataType { Name = "Metres" };
        var firstBasic = new BasicDataType { Name = "metres" };
        var secondBasic = new BasicDataType { Name = "METRES" };
        document.DataTypes.SimpleDataTypes.Add(laterTable);
        document.DataTypes.BasicDataRepresentations.Add(firstBasic);
        document.DataTypes.BasicDataRepresentations.Add(secondBasic);
        document.Seal();

        Assert.True(document.DataTypes.TryGetDataType("Metres", out var found));
        Assert.Same(firstBasic, found);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("")]
    [InlineData(" Speed")]
    public void TryGetDataType_AnUnknownName_ReturnsFalse(string name) {
        var tables = SealedTables(out _, out _, out _, out _, out _, out _, out _);

        Assert.False(tables.TryGetDataType(name, out var found));
        Assert.Null(found);
    }

    [Fact]
    public void TryGetDataType_ANullName_Throws() {
        var tables = SealedTables(out _, out _, out _, out _, out _, out _, out _);

        var error = Assert.Throws<ArgumentNullException>(() => tables.TryGetDataType(null!, out _));
        Assert.Equal("name", error.ParamName);
    }

    [Fact]
    public void TryGetDataType_BeforeSeal_SeesTheCurrentTables() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        Assert.False(document.DataTypes.TryGetDataType("Speed", out _));

        var speed = new SimpleDataType { Name = "Speed" };
        document.DataTypes.SimpleDataTypes.Add(speed);

        Assert.True(document.DataTypes.TryGetDataType("speed", out var found));
        Assert.Same(speed, found);
        Assert.Equal(new FomDataType[] { speed }, document.DataTypes.AllDataTypes());
    }

    [Fact]
    public void TryGetDataType_OnAnEmptyDocument_ReturnsFalse() {
        var document = new FomDocument { Standard = FomStandard.Hla13 };
        document.Seal();

        Assert.Empty(document.DataTypes.AllDataTypes());
        Assert.False(document.DataTypes.TryGetDataType("float", out _));
    }

    private static FomDataTypeTables SealedTables(
        out BasicDataType basic,
        out SimpleDataType simple1,
        out SimpleDataType simple2,
        out EnumeratedDataType enumerated,
        out ArrayDataType array,
        out FixedRecordDataType record,
        out VariantRecordDataType variant) {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        basic = new BasicDataType { Name = "Word16" };
        simple1 = new SimpleDataType { Name = "Speed" };
        simple2 = new SimpleDataType { Name = "Heading" };
        enumerated = new EnumeratedDataType { Name = "QuaySide" };
        array = new ArrayDataType { Name = "Loads" };
        record = new FixedRecordDataType { Name = "Line" };
        variant = new VariantRecordDataType { Name = "LineState" };

        // Added out of table order: the walk and the lookup follow the tables, not insertion.
        document.DataTypes.VariantRecordDataTypes.Add(variant);
        document.DataTypes.FixedRecordDataTypes.Add(record);
        document.DataTypes.ArrayDataTypes.Add(array);
        document.DataTypes.EnumeratedDataTypes.Add(enumerated);
        document.DataTypes.SimpleDataTypes.Add(simple1);
        document.DataTypes.SimpleDataTypes.Add(simple2);
        document.DataTypes.BasicDataRepresentations.Add(basic);
        document.Seal();
        return document.DataTypes;
    }
}
