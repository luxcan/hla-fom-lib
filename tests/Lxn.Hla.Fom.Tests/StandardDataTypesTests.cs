using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The catalogue of datatypes a FOM may use without declaring them: the IEEE 1516-2010 standard
/// MIM and the HLA 1.3 primitive spellings, both as sealed datatype tables.
/// </summary>
/// <remarks>
/// The expected rows are written out in full so that a changed width, byte order, element type or
/// value shows up as a failing row, and so that an entry added or removed shows up in the coverage
/// tests.
/// </remarks>
public sealed class StandardDataTypesTests {
    public static TheoryData<string, int, Endianness, PrimitiveKind> BasicEntries => new() {
        { "HLAinteger16BE", 16, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger16LE", 16, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAinteger32BE", 32, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger32LE", 32, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAinteger64BE", 64, Endianness.Big, PrimitiveKind.SignedInteger },
        { "HLAinteger64LE", 64, Endianness.Little, PrimitiveKind.SignedInteger },
        { "HLAfloat32BE", 32, Endianness.Big, PrimitiveKind.FloatingPoint },
        { "HLAfloat32LE", 32, Endianness.Little, PrimitiveKind.FloatingPoint },
        { "HLAfloat64BE", 64, Endianness.Big, PrimitiveKind.FloatingPoint },
        { "HLAfloat64LE", 64, Endianness.Little, PrimitiveKind.FloatingPoint },
        { "HLAoctetPairBE", 16, Endianness.Big, PrimitiveKind.Octet },
        { "HLAoctetPairLE", 16, Endianness.Little, PrimitiveKind.Octet },
        { "HLAoctet", 8, Endianness.Big, PrimitiveKind.Octet },
    };

    public static TheoryData<string, string> SimpleEntries => new() {
        { "HLAASCIIchar", "HLAoctet" },
        { "HLAunicodeChar", "HLAoctetPairBE" },
        { "HLAbyte", "HLAoctet" },
        { "HLAcount", "HLAinteger32BE" },
        { "HLAseconds", "HLAinteger32BE" },
        { "HLAmsec", "HLAinteger32BE" },
        { "HLAnormalizedFederateHandle", "HLAinteger32BE" },
        { "HLAindex", "HLAinteger32BE" },
        { "HLAinteger64Time", "HLAinteger64BE" },
        { "HLAfloat64Time", "HLAfloat64BE" },
    };

    /// <summary>Each enumeration with its enumerators written as <c>name=value</c>, in declaration order.</summary>
    public static TheoryData<string, string> EnumeratedEntries => new() {
        { "HLAboolean", "HLAfalse=0 HLAtrue=1" },
        { "HLAfederateState", "ActiveFederate=1 FederateSaveInProgress=3 FederateRestoreInProgress=5" },
        { "HLAtimeState", "TimeGranted=0 TimeAdvancing=1" },
        { "HLAownership", "Unowned=0 Owned=1" },
        {
            "HLAresignAction",
            "DivestOwnership=1 DeleteObjectInstances=2 CancelPendingAcquisitions=3 " +
            "DeleteObjectInstancesThenDivestOwnership=4 CancelPendingAcquisitionsThenDeleteObjectInstancesThenDivestOwnership=5 NoAction=6"
        },
        { "HLAorderType", "Receive=0 TimeStamp=1" },
        { "HLAswitch", "Enabled=1 Disabled=0" },
        {
            "HLAsynchPointStatus",
            "NoActivity=0 AttemptingToRegisterSynchPoint=1 MovingToSynchPoint=2 WaitingForRestOfFederation=3"
        },
        {
            "HLAnormalizedServiceGroup",
            "FederationManagement=0 DeclarationManagement=1 ObjectManagement=2 OwnershipManagement=3 " +
            "TimeManagement=4 DataDistributionManagement=5 SupportServices=6"
        },
    };

    public static TheoryData<string, string, string, FomEncodingKind> ArrayEntries => new() {
        { "HLAASCIIstring", "HLAASCIIchar", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAunicodeString", "HLAunicodeChar", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAopaqueData", "HLAbyte", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAtoken", "HLAbyte", "0", FomEncodingKind.HlaFixedArray },
        { "HLAhandle", "HLAbyte", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAtransportationName", "HLAunicodeChar", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAupdateRateName", "HLAunicodeChar", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAlogicalTime", "HLAbyte", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAtimeInterval", "HLAbyte", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAhandleList", "HLAhandle", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAinteractionSubList", "HLAinteractionSubscription", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAargumentList", "HLAunicodeString", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAobjectClassBasedCounts", "HLAobjectClassBasedCount", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAinteractionCounts", "HLAinteractionCount", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAsynchPointList", "HLAunicodeString", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAsynchPointFederateList", "HLAsynchPointFederate", "Dynamic", FomEncodingKind.HlaVariableArray },
        { "HLAmoduleDesignatorList", "HLAunicodeString", "Dynamic", FomEncodingKind.HlaVariableArray },
    };

    /// <summary>Each record with its fields written as <c>name:type</c>, in declaration order.</summary>
    public static TheoryData<string, string> RecordEntries => new() {
        { "HLAinteractionSubscription", "HLAinteractionClass:HLAhandle HLAactive:HLAboolean" },
        { "HLAobjectClassBasedCount", "HLAobjectClass:HLAhandle HLAcount:HLAcount" },
        { "HLAinteractionCount", "HLAinteractionClass:HLAhandle HLAinteractionCount:HLAcount" },
        { "HLAsynchPointFederate", "HLAfederate:HLAhandle HLAfederateSynchStatus:HLAsynchPointStatus" },
    };

    public static TheoryData<string, PrimitiveKind, int?> Hla13Entries => new() {
        { "octet", PrimitiveKind.Octet, 8 },
        { "unsigned char", PrimitiveKind.UnsignedInteger, 8 },
        { "char", PrimitiveKind.Character, 8 },
        { "boolean", PrimitiveKind.Boolean, 8 },
        { "bool", PrimitiveKind.Boolean, 8 },
        { "short", PrimitiveKind.SignedInteger, 16 },
        { "unsigned short", PrimitiveKind.UnsignedInteger, 16 },
        { "long", PrimitiveKind.SignedInteger, 32 },
        { "int", PrimitiveKind.SignedInteger, 32 },
        { "unsigned long", PrimitiveKind.UnsignedInteger, 32 },
        { "unsigned int", PrimitiveKind.UnsignedInteger, 32 },
        { "long long", PrimitiveKind.SignedInteger, 64 },
        { "unsigned long long", PrimitiveKind.UnsignedInteger, 64 },
        { "float", PrimitiveKind.FloatingPoint, 32 },
        { "double", PrimitiveKind.FloatingPoint, 64 },
        { "long double", PrimitiveKind.FloatingPoint, null },
        { "wchar", PrimitiveKind.Character, 16 },
        { "string", PrimitiveKind.CharacterString, null },
        { "wstring", PrimitiveKind.CharacterString, null },
    };

    // ---- every catalogue entry ---------------------------------------------------------------

    [Theory]
    [MemberData(nameof(BasicEntries))]
    public void Mim_BasicEntry_HasItsSizeByteOrderAndKind(string name, int bits, Endianness endianness, PrimitiveKind kind) {
        var basic = Assert.IsType<BasicDataType>(MimEntry(name));

        Assert.Equal(bits, basic.SizeInBits);
        Assert.Equal(bits.ToString(System.Globalization.CultureInfo.InvariantCulture), basic.Size);
        Assert.Equal(endianness, basic.Endianness);
        Assert.Equal(endianness.ToString(), basic.Endian);
        Assert.Equal(kind, basic.PrimitiveKind);
    }

    [Theory]
    [MemberData(nameof(SimpleEntries))]
    public void Mim_SimpleEntry_HasItsRepresentation(string name, string representation) {
        var simple = Assert.IsType<SimpleDataType>(MimEntry(name));

        Assert.Equal(representation, simple.Representation);
    }

    [Theory]
    [MemberData(nameof(EnumeratedEntries))]
    public void Mim_EnumeratedEntry_HasItsEnumeratorsAndValues(string name, string enumerators) {
        var enumerated = Assert.IsType<EnumeratedDataType>(MimEntry(name));

        Assert.Equal("HLAinteger32BE", enumerated.Representation);
        Assert.Equal(
            enumerators.Split(' '),
            enumerated.Enumerators.Select(e => e.Name + "=" + Assert.Single(e.NumericValues).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.All(enumerated.Enumerators, e => Assert.Equal(name + "." + e.Name, e.QualifiedName));
    }

    [Theory]
    [MemberData(nameof(ArrayEntries))]
    public void Mim_ArrayEntry_HasItsElementCardinalityAndEncoding(string name, string elementType, string cardinality, FomEncodingKind encoding) {
        var array = Assert.IsType<ArrayDataType>(MimEntry(name));

        Assert.Equal(elementType, array.DataType);
        Assert.Equal(cardinality, array.Cardinality.Text);
        Assert.Equal(cardinality == "Dynamic" ? FomCardinalityKind.Dynamic : FomCardinalityKind.Fixed, array.Cardinality.Kind);
        Assert.Equal(encoding, array.EncodingKind);
        Assert.Equal(encoding == FomEncodingKind.HlaFixedArray ? "HLAfixedArray" : "HLAvariableArray", array.Encoding);
    }

    [Theory]
    [MemberData(nameof(RecordEntries))]
    public void Mim_RecordEntry_HasItsFieldsAndEncoding(string name, string fields) {
        var record = Assert.IsType<FixedRecordDataType>(MimEntry(name));

        Assert.Equal("HLAfixedRecord", record.Encoding);
        Assert.Equal(fields.Split(' '), record.Fields.Select(f => f.Name + ":" + f.DataType));
        Assert.All(record.Fields, f => Assert.Equal(name + "." + f.Name, f.QualifiedName));
    }

    [Theory]
    [MemberData(nameof(Hla13Entries))]
    public void Hla13Primitives_Entry_HasItsKindAndSize(string name, PrimitiveKind kind, int? bits) {
        Assert.True(StandardDataTypes.Hla13Primitives.TryGetDataType(name, out var dataType));

        var basic = Assert.IsType<BasicDataType>(dataType);
        Assert.Equal(name, basic.Name);
        Assert.Equal(FomDataTypeOrigin.Hla13Primitive, basic.Origin);
        Assert.Equal(kind, basic.PrimitiveKind);
        Assert.Equal(bits, basic.SizeInBits);
        Assert.Equal(Endianness.Unspecified, basic.Endianness);
    }

    // ---- coverage ----------------------------------------------------------------------------

    [Fact]
    public void Mim_TablesListExactlyTheExpectedEntries_InOrder() {
        var mim = StandardDataTypes.Mim;

        Assert.Equal(NamesOf(BasicEntries), mim.BasicDataRepresentations.Select(t => t.Name));
        Assert.Equal(NamesOf(SimpleEntries), mim.SimpleDataTypes.Select(t => t.Name));
        Assert.Equal(NamesOf(EnumeratedEntries), mim.EnumeratedDataTypes.Select(t => t.Name));
        Assert.Equal(NamesOf(ArrayEntries), mim.ArrayDataTypes.Select(t => t.Name));
        Assert.Equal(NamesOf(RecordEntries), mim.FixedRecordDataTypes.Select(t => t.Name));
        Assert.Empty(mim.VariantRecordDataTypes);
        Assert.Equal(53, mim.AllDataTypes().Count);
    }

    [Fact]
    public void Hla13Primitives_ListsExactlyTheNineteenSpellings_AsBasicTypes_InOrder() {
        var primitives = StandardDataTypes.Hla13Primitives;

        Assert.Equal(NamesOf(Hla13Entries), primitives.BasicDataRepresentations.Select(t => t.Name));
        Assert.Equal(19, primitives.AllDataTypes().Count);
    }

    [Fact]
    public void Mim_EveryEntry_IsFromTheStandardMim_WithoutCopiedProse() {
        Assert.All(StandardDataTypes.Mim.AllDataTypes(), dataType => {
            Assert.Equal(FomDataTypeOrigin.StandardMim, dataType.Origin);
            Assert.Equal(dataType.Name, dataType.QualifiedName);
            Assert.Null(dataType.Semantics);
        });
    }

    [Fact]
    public void Mim_EveryBasicEntry_HasAPrimitiveKind() {
        Assert.All(StandardDataTypes.Mim.BasicDataRepresentations, basic => Assert.NotNull(basic.PrimitiveKind));
    }

    [Fact]
    public void Mim_EveryReferenceInside_ResolvesWithinTheMim() {
        var mim = StandardDataTypes.Mim;
        var references = mim.SimpleDataTypes.Select(t => t.Representation)
            .Concat(mim.EnumeratedDataTypes.Select(t => t.Representation))
            .Concat(mim.ArrayDataTypes.Select(t => t.DataType))
            .Concat(mim.FixedRecordDataTypes.SelectMany(t => t.Fields).Select(f => f.DataType));

        Assert.All(references, reference => Assert.True(mim.TryGetDataType(reference!, out _), $"'{reference}' is not in the MIM."));
    }

    [Fact]
    public void Catalogues_NoNameAppearsTwice_IgnoringCase() {
        var names = StandardDataTypes.Mim.AllDataTypes().Concat(StandardDataTypes.Hla13Primitives.AllDataTypes())
            .Select(t => t.Name)
            .ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Catalogues_AreSealed_SoTheirListsCannotChange() {
        Assert.Same(StandardDataTypes.Mim.AllDataTypes(), StandardDataTypes.Mim.AllDataTypes());
        Assert.Throws<InvalidOperationException>(() => StandardDataTypes.Mim.BasicDataRepresentations.Add(new BasicDataType { Name = "Extra" }));
        Assert.Throws<InvalidOperationException>(() => StandardDataTypes.Hla13Primitives.BasicDataRepresentations.Add(new BasicDataType { Name = "Extra" }));

        var boolean = Assert.IsType<EnumeratedDataType>(MimEntry("HLAboolean"));
        Assert.Throws<InvalidOperationException>(() => boolean.Enumerators.Add(new EnumeratorValue { Name = "HLAmaybe" }));
    }

    [Fact]
    public void Catalogues_ReadFromManyThreads_GiveTheSameEntries() {
        var expected = StandardDataTypes.Mim.AllDataTypes().Select(t => t.Name).ToList();
        var failures = 0;

        System.Threading.Tasks.Parallel.For(0, 64, _ => {
            if (!StandardDataTypes.Mim.TryGetDataType("hlaBoolean", out var boolean) || boolean.Name != "HLAboolean" ||
                !StandardDataTypes.Mim.AllDataTypes().Select(t => t.Name).SequenceEqual(expected)) {
                System.Threading.Interlocked.Increment(ref failures);
            }
        });

        Assert.Equal(0, failures);
    }

    // ---- lookups -----------------------------------------------------------------------------

    [Theory]
    [InlineData("hlaOCTET", "HLAoctet")]
    [InlineData("HLAOCTET", "HLAoctet")]
    [InlineData("hlacount", "HLAcount")]
    [InlineData("HLABOOLEAN", "HLAboolean")]
    [InlineData("hlaasciistring", "HLAASCIIstring")]
    [InlineData("hlasynchpointfederate", "HLAsynchPointFederate")]
    public void Mim_DifferentCase_FindsTheStandardSpelling(string spelling, string name) {
        Assert.True(StandardDataTypes.Mim.TryGetDataType(spelling, out var dataType));

        Assert.Equal(name, dataType.Name);
    }

    [Fact]
    public void Hla13Primitives_DifferentCase_FindsTheSpelling() {
        Assert.True(StandardDataTypes.Hla13Primitives.TryGetDataType("UNSIGNED Long", out var dataType));

        Assert.Equal("unsigned long", dataType.Name);
    }

    [Theory]
    [InlineData("BerthIndex")]
    [InlineData("")]
    [InlineData("HLAinteger32")]
    [InlineData("unsigned")]
    [InlineData("unsigned  long")]
    public void Catalogues_UnknownName_ReturnsFalseWithNullResult(string name) {
        Assert.False(StandardDataTypes.Mim.TryGetDataType(name, out var mimEntry));
        Assert.False(StandardDataTypes.Hla13Primitives.TryGetDataType(name, out var primitive));

        Assert.Null(mimEntry);
        Assert.Null(primitive);
    }

    [Fact]
    public void Catalogues_KeepTheirSpellingsApart() {
        Assert.False(StandardDataTypes.Mim.TryGetDataType("long", out _));
        Assert.False(StandardDataTypes.Mim.TryGetDataType("octet", out _));
        Assert.False(StandardDataTypes.Hla13Primitives.TryGetDataType("HLAinteger32BE", out _));
    }

    [Fact]
    public void Catalogues_NullName_Throws() {
        Assert.Throws<ArgumentNullException>(() => StandardDataTypes.Mim.TryGetDataType(null!, out _));
        Assert.Throws<ArgumentNullException>(() => StandardDataTypes.Hla13Primitives.TryGetDataType(null!, out _));
    }

    // ---- not applicable ----------------------------------------------------------------------

    [Theory]
    [InlineData("NA")]
    [InlineData("na")]
    [InlineData("N/A")]
    [InlineData("n/a")]
    public void IsNotApplicable_NaOrNSlashA_ReturnsTrue(string dataType) {
        Assert.True(StandardDataTypes.IsNotApplicable(dataType));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("none")]
    [InlineData("-")]
    [InlineData("n.a.")]
    [InlineData(" NA")]
    [InlineData("NAN")]
    [InlineData("HLAboolean")]
    public void IsNotApplicable_AnythingElse_ReturnsFalse(string? dataType) {
        Assert.False(StandardDataTypes.IsNotApplicable(dataType));
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static FomDataType MimEntry(string name) {
        Assert.True(StandardDataTypes.Mim.TryGetDataType(name, out var dataType), $"'{name}' is not in the MIM.");
        Assert.Equal(name, dataType.Name);
        Assert.Equal(FomDataTypeOrigin.StandardMim, dataType.Origin);
        return dataType;
    }

    private static string[] NamesOf(TheoryData rows) =>
        rows.Select(row => (string)row[0]!).ToArray();
}
