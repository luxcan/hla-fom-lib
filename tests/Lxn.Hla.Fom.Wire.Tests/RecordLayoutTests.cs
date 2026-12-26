using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Fixed records and HLA 1.3 complex types: field offsets and padding (R6), encodings, the tail rule.</summary>
public class RecordLayoutTests {
    [Fact]
    public void SpatialFPStruct_UnverifiedRuleR6_Is52OctetsWithBoundary8AndNoTrailingPadding() {
        var model = RprFixtures.SpatialModel();

        var spatial = model.Type<WireRecordType>("SpatialFPStruct");
        Assert.Equal(WireTypeKind.Record, spatial.Kind);
        Assert.Equal(52, spatial.FixedSize);
        Assert.Equal(52, spatial.MinimumSize);
        Assert.Equal(8, spatial.Boundary);
        Assert.Equal(new int?[] { 0, 24, 28, 40 }, spatial.Fields.Select(f => f.Offset));
        Assert.Equal(new[] { "WorldLocation", "IsFrozen", "Orientation", "VelocityVector" }, spatial.Fields.Select(f => f.Name));
        Assert.Same(model.Type("RPRboolean"), spatial.Fields[1].Type);
        Assert.True(spatial.IsResolved);
        Assert.Equal(WireAssumptions.None, spatial.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Record_UnverifiedRulesR1AndR6_PadsEachFieldToItsOwnBoundaryFromTheStartOfTheValue() {
        var model = Ieee1516(Record("Mixed", "Flag:HLAoctet", "Count:HLAinteger16BE", "Value:HLAfloat64BE", "Tail:HLAoctet"));

        var mixed = model.Type<WireRecordType>("Mixed");
        Assert.Equal(new int?[] { 0, 2, 8, 16 }, mixed.Fields.Select(f => f.Offset));
        Assert.Equal(17, mixed.FixedSize);
        Assert.Equal(8, mixed.Boundary);
    }

    [Fact]
    public void EmptyRecord_HasSizeZeroAndBoundaryOne() {
        var empty = Ieee1516(Record("Nothing")).Type<WireRecordType>("Nothing");

        Assert.Empty(empty.Fields);
        Assert.Equal(0, empty.FixedSize);
        Assert.Equal(1, empty.Boundary);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData(" hlaFIXEDrecord ")]
    public void Record_BlankOrStandardEncoding_IsLaidOut(string? encoding) {
        var model = Ieee1516(RecordEncoded("Pair", encoding, "A:HLAinteger16BE", "B:HLAinteger16BE"));

        Assert.Equal(4, model.Type<WireRecordType>("Pair").FixedSize);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Record_OtherEncoding_IsUnresolvedWithUnsupportedEncoding() {
        var model = Ieee1516(RecordEncoded("Pair", "PackedRecord", "A:HLAinteger16BE"));

        Assert.Equal(WireFindingKind.UnsupportedEncoding, model.Type<WireUnresolvedType>("Pair").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedEncoding, "Pair");
    }

    [Fact]
    public void Record_WithInclude_IsUnresolvedWithUnsupportedConstruct() {
        var model = Ieee1516(new FixedRecordDataType("Child", "HLAfixedRecord", "Parent", fields: new[] { new RecordField("A", "HLAoctet", null, null, null, null, null) }));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Child").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Child");
    }

    [Theory]
    [InlineData("")]
    [InlineData("NA")]
    public void Record_FieldWithoutDatatype_IsUnresolvedWithTheFieldPath(string dataType) {
        var model = Ieee1516(Record("Pair", "A:HLAoctet", "B:" + dataType));

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Pair");
        Assert.Equal("B", finding.FieldPath);
        Assert.IsType<WireUnresolvedType>(model.Type("Pair"));
    }

    [Fact]
    public void Record_AfterAVariableSizeField_HasNoOffsetsOrFixedSizeButAMinimum() {
        var model = Ieee1516(Record("Named", "Id:HLAinteger16BE", "Name:HLAunicodeString", "Value:HLAfloat64BE"));

        var named = model.Type<WireRecordType>("Named");
        Assert.Equal(new int?[] { 0, 4, null }, named.Fields.Select(f => f.Offset));
        Assert.Null(named.FixedSize);
        Assert.Equal(16, named.MinimumSize);
        Assert.Equal(8, named.Boundary);
    }

    [Fact]
    public void Record_WithAnUndefinedFieldType_KeepsItsFieldsAndIsNotResolved() {
        var model = Ieee1516(Record("Pair", "A:HLAinteger32BE", "B:Fathoms", "C:HLAinteger32BE"));

        var pair = model.Type<WireRecordType>("Pair");
        Assert.False(pair.IsResolved);
        Assert.Equal(new int?[] { 0, 4, null }, pair.Fields.Select(f => f.Offset));
        Assert.Equal("{i32be,?,i32be}", pair.Signature);
        model.SingleFinding(WireFindingKind.UndefinedDataType, "Fathoms");
    }

    [Fact]
    public void TryGetField_IgnoresCaseAndRejectsUnknownNames() {
        var spatial = RprFixtures.SpatialModel().Type<WireRecordType>("SpatialFPStruct");

        Assert.True(spatial.TryGetField("isfrozen", out var field));
        Assert.Equal(24, field!.Offset);
        Assert.False(spatial.TryGetField("Altitude", out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void TryGetField_NullName_Throws() {
        var spatial = RprFixtures.SpatialModel().Type<WireRecordType>("SpatialFPStruct");

        var exception = Assert.Throws<ArgumentNullException>(() => spatial.TryGetField(null!, out _));
        Assert.Equal("name", exception.ParamName);
    }

    // -------------------------------------------------------------------- tail position

    [Fact]
    public void Record_LengthFromBufferArrayAsTheLastField_IsInTailPosition() {
        var model = Ieee1516(
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Record("Message", "Kind:HLAinteger16BE", "Body:Rest"));

        var message = model.Type<WireRecordType>("Message");
        Assert.Equal(new int?[] { 0, 2 }, message.Fields.Select(f => f.Offset));
        Assert.Null(message.FixedSize);
        Assert.Equal(2, message.MinimumSize);
        Assert.Equal(WireAssumptions.LengthFromBuffer, message.Assumptions);
        Assert.Empty(model.Findings);
    }

    [Fact]
    public void Record_LengthFromBufferArrayBeforeTheLastField_IsUnresolvedWithTheFieldPath() {
        var model = Ieee1516(
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Record("Message", "Body:Rest", "Kind:HLAinteger16BE"));

        var finding = model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Message");
        Assert.Equal("Body", finding.FieldPath);
        Assert.IsType<WireUnresolvedType>(model.Type("Message"));
    }

    [Fact]
    public void Record_EndingInARecordInTailPosition_IsInTailPositionToo() {
        var model = Ieee1516(
            ArrayType("Rest", "HLAoctet", "Dynamic", "RPRlengthlessArray"),
            Record("Inner", "Kind:HLAoctet", "Body:Rest"),
            Record("Outer", "Inner:Inner"),
            Record("Wrong", "Inner:Inner", "After:HLAoctet"));

        Assert.IsType<WireRecordType>(model.Type("Outer"));
        Assert.IsType<WireUnresolvedType>(model.Type("Wrong"));
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Wrong");
    }

    // ------------------------------------------------------------------ 64-bit and cycles

    [Fact]
    public void Record_LargerThanIntMaxValueOnlyInTotal_IsUnresolvedBecauseSizesAre64Bit() {
        var model = Ieee1516(
            Basic("Mebi", "8388608", "Big"),
            ArrayType("Half", "Mebi", "1500", "HLAfixedArray"),
            Record("Whole", "A:Half", "B:Half"));

        Assert.Equal(1_572_864_000, model.Type("Half").FixedSize);
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Whole").Reason);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "Whole");
    }

    [Fact]
    public void Record_ThatContainsItselfThroughAnArray_IsReportedOnceAsRecursive() {
        var model = Ieee1516(
            Record("Node", "Value:HLAinteger32BE", "Children:NodeList"),
            ArrayType("NodeList", "Node", "Dynamic", "HLAvariableArray"));

        // Arrays are listed before records, so the walk starts at NodeList and the cycle comes back to it.
        var finding = model.SingleFinding(WireFindingKind.RecursiveType, "NodeList");
        Assert.Contains("NodeList -> Node -> NodeList", finding.Message);
        Assert.False(model.Type("Node").IsResolved);
        Assert.False(model.Type("NodeList").IsResolved);
        Assert.True(model.HasErrors);
    }

    [Fact]
    public void Record_NestedDeeperThan32Levels_IsUnresolved() {
        var types = Enumerable.Range(0, 33)
            .Select(level => (FomDataType)Record("Level" + level, "Inner:" + (level == 0 ? "HLAoctet" : "Level" + (level - 1))))
            .Reverse()
            .ToArray();
        var model = Ieee1516(types);

        Assert.IsType<WireRecordType>(model.Type("Level30"));
        Assert.Equal(WireFindingKind.UnsupportedConstruct, model.Type<WireUnresolvedType>("Level32").Reason);
        Assert.Contains(model.Findings, f => f.TypeName == "Level32" && f.Kind == WireFindingKind.UnsupportedConstruct);
    }

    // ----------------------------------------------------------------- HLA 1.3 and assumptions

    [Fact]
    public void Hla13ComplexType_IsPackedExactlyAsListed() {
        var model = Hla13(RecordEncoded("Position", null, "Valid:octet", "X:double"));

        var position = model.Type<WireRecordType>("Position");
        Assert.Equal(new int?[] { 0, 1 }, position.Fields.Select(f => f.Offset));
        Assert.Equal(9, position.FixedSize);
        Assert.Equal(WireAssumptions.Hla13ExactPacking | WireAssumptions.ByteOrderAssumed, position.Assumptions);
    }

    [Fact]
    public void Assumptions_PropagateUpwardsThroughRecordsArraysAndVariants() {
        var model = Ieee1516(
            Basic("Gauge", "16", null),
            ArrayType("Gauges", "Gauge", "2", null),
            Record("Reading", "Values:Gauges"),
            Record("Outer", "Reading:Reading", "Flag:HLAoctet"),
            Enumerated("Mode", "HLAoctet", "Off=0", "On=1"),
            Variant("Measured", "Mode", "Mode", "Idle=Off:", "Taken=On:Reading"));

        Assert.Equal(WireAssumptions.ByteOrderAssumed | WireAssumptions.ArrayEncodingInferred, model.Type("Reading").Assumptions);
        Assert.Equal(WireAssumptions.ByteOrderAssumed | WireAssumptions.ArrayEncodingInferred, model.Type("Outer").Assumptions);
        Assert.Equal(
            WireAssumptions.ByteOrderAssumed | WireAssumptions.ArrayEncodingInferred | WireAssumptions.UnverifiedLayoutRule,
            model.Type("Measured").Assumptions);
        Assert.Equal(WireAssumptions.None, model.Type("HLAoctet").Assumptions);
    }
}
