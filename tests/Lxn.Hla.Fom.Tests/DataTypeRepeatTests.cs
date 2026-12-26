using System;
using System.IO;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>FOM2004: a datatype name defined twice in one IEEE 1516 file.</summary>
public sealed class DataTypeRepeatTests {
    [Fact]
    public void Load_NameInTwoTables_WarnsAtTheSecondDefinitionAndKeepsTheFirst() {
        var result = Load(Module(
            "<simpleDataTypes><simpleData><name>Depth</name><representation>HLAfloat64BE</representation></simpleData></simpleDataTypes>",
            "<enumeratedDataTypes><enumeratedData><name>Depth</name><representation>HLAinteger32BE</representation>" +
            "<enumerator><name>Shallow</name><value>0</value></enumerator></enumeratedData></enumeratedDataTypes>"));

        var warning = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(FomDiagnosticCategory.Content, warning.Category);
        Assert.Contains("<enumeratedDataTypes>", warning.Message);
        Assert.Contains("<simpleDataTypes>", warning.Message);
        Assert.NotNull(warning.Line);
        Assert.True(result.Document.DataTypes.TryGetDataType("Depth", out var kept));
        Assert.Equal(FomDataTypeKind.Simple, kept!.Kind);
    }

    [Fact]
    public void Load_NameRepeatedInOneTable_Warns() {
        var result = Load(Module(
            "<simpleDataTypes>" +
            "<simpleData><name>Depth</name><representation>HLAfloat64BE</representation></simpleData>" +
            "<simpleData><name>Depth</name><representation>HLAfloat32BE</representation></simpleData>" +
            "</simpleDataTypes>"));

        var warning = Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
        Assert.Contains("earlier in <simpleDataTypes>", warning.Message);
    }

    /// <summary>Datatype lookups ignore case, so names differing only in case are one name.</summary>
    [Fact]
    public void Load_NameRepeatedInADifferentCase_Warns() {
        var result = Load(Module(
            "<simpleDataTypes>" +
            "<simpleData><name>Depth</name><representation>HLAfloat64BE</representation></simpleData>" +
            "<simpleData><name>DEPTH</name><representation>HLAfloat64BE</representation></simpleData>" +
            "</simpleDataTypes>"));

        Assert.Single(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
    }

    [Fact]
    public void Load_DistinctNames_DoNotWarn() {
        var result = Load(Module(
            "<simpleDataTypes>" +
            "<simpleData><name>Depth</name><representation>HLAfloat64BE</representation></simpleData>" +
            "<simpleData><name>Draught</name><representation>HLAfloat64BE</representation></simpleData>" +
            "</simpleDataTypes>"));

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
    }

    /// <summary>Unnamed entries already get FOM2003 each; they are not also repeats of one another.</summary>
    [Fact]
    public void Load_TwoUnnamedDataTypes_AreNotReportedAsRepeats() {
        var result = Load(Module(
            "<simpleDataTypes>" +
            "<simpleData><representation>HLAfloat64BE</representation></simpleData>" +
            "<simpleData><representation>HLAfloat64BE</representation></simpleData>" +
            "</simpleDataTypes>"));

        Assert.Equal(2, result.Diagnostics.Count(d => d.Code == FomDiagnosticCodes.XmlElementUnnamed));
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
    }

    /// <summary>A name two modules define is a merge matter (FOM5001), not a repeat inside one file.</summary>
    [Fact]
    public void Load_SameNameInTwoModules_IsNotARepeat() {
        var directory = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-repeat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            var depth = "<simpleDataTypes><simpleData><name>Depth</name><representation>HLAfloat64BE</representation></simpleData></simpleDataTypes>";
            var first = Path.Combine(directory, "first.xml");
            var second = Path.Combine(directory, "second.xml");
            File.WriteAllText(first, Module(depth), new UTF8Encoding(false));
            File.WriteAllText(second, Module(depth), new UTF8Encoding(false));

            var result = FomLoader.Load(first, second);

            Assert.DoesNotContain(result.Diagnostics, d => d.Code == FomDiagnosticCodes.XmlDataTypeRepeated);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static FomLoadResult Load(string xml) {
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(xml));
        return FomLoader.Load(stream, "module.xml");
    }

    private static string Module(params string[] tables) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\">\n" +
        "<modelIdentification><name>Harbour</name><type>FOM</type><version>1.0</version></modelIdentification>\n" +
        "<dataTypes>\n" + string.Join("\n", tables) + "\n</dataTypes>\n" +
        "</objectModel>\n";
}
