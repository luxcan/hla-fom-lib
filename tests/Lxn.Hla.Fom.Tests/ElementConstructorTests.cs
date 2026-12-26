using System;
using System.Collections.Generic;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// The public element constructors: values kept as given, typed companions parsed at once, and
/// child lists copied in order with one owner per child.
/// </summary>
public sealed class ElementConstructorTests {
    // ---- values and typed companions -----------------------------------------------------------

    [Fact]
    public void AnAttributeKeepsItsRawTextAndParsesItsTypedCompanions() {
        var attribute = new FomAttribute(
            "Draught",
            dataType: "Metres",
            updateType: "Conditional",
            updateCondition: "On change",
            ownership: "DivestAcquire",
            sharing: "PublishSubscribe",
            transportation: "best_effort",
            order: "timestamp",
            routingSpace: "Quay",
            cardinality: "[1..10]",
            units: "m",
            resolution: "0.1",
            accuracy: "0.5",
            accuracyCondition: "perfect",
            semantics: "Depth below the waterline.",
            notes: "N1",
            dimensions: new[] { "BerthZone" });

        Assert.Equal(("Draught", "Metres", "Conditional", "On change", "DivestAcquire", "PublishSubscribe"),
            (attribute.Name, attribute.DataType, attribute.UpdateType, attribute.UpdateCondition, attribute.Ownership, attribute.Sharing));
        Assert.Equal(("best_effort", "timestamp", "Quay", "m", "0.1", "0.5", "perfect"),
            (attribute.Transportation, attribute.Order, attribute.RoutingSpace, attribute.Units, attribute.Resolution, attribute.Accuracy, attribute.AccuracyCondition));
        Assert.Equal(("Depth below the waterline.", "N1"), (attribute.Semantics, attribute.Notes));
        Assert.Equal(FomTransportationKind.BestEffort, attribute.TransportationKind);
        Assert.Equal(FomOrderKind.TimeStamp, attribute.OrderKind);
        Assert.Equal(FomCardinalityKind.Range, attribute.Cardinality.Kind);
        Assert.Equal("[1..10]", attribute.Cardinality.Text);
        Assert.Equal(new[] { "BerthZone" }, attribute.Dimensions);
        Assert.Equal("", attribute.QualifiedName);
    }

    [Fact]
    public void OptionalValuesDefaultToNull() {
        var attribute = new FomAttribute("Draught");
        var parameter = new FomParameter("Berth");
        var time = new FomTime();

        Assert.Null(attribute.DataType);
        Assert.Equal(FomCardinalityKind.Unspecified, attribute.Cardinality.Kind);
        Assert.Equal(FomTransportationKind.Unspecified, attribute.TransportationKind);
        Assert.Empty(attribute.Dimensions);
        Assert.Null(parameter.Cardinality.Text);
        Assert.True(time.IsEmpty);
    }

    [Fact]
    public void DataTypeConstructorsParseTheirTypedCompanions() {
        var basic = new BasicDataType("Word", "16", "unsigned", "Little", "two octets");
        var array = new ArrayDataType("Names", "HLAunicodeString", "3", "HLAfixedArray");
        var enumerator = new EnumeratorValue("Pair", "1, 2");
        var field = new RecordField("X", "HLAfloat64BE", "2", "m", null, null, null);
        var alternative = new VariantAlternative("Other", "Slack, HLAother", "HLAoctet");
        var interaction = new FomInteractionClass("BerthRequest", transportation: "HLAreliable", order: "Receive");

        Assert.Equal(16, basic.SizeInBits);
        Assert.Equal(Endianness.Little, basic.Endianness);
        Assert.Null(basic.PrimitiveKind);
        Assert.Equal(FomDataTypeKind.Basic, basic.Kind);
        Assert.Equal(FomDataTypeOrigin.Document, basic.Origin);
        Assert.Equal(FomCardinalityKind.Fixed, array.Cardinality.Kind);
        Assert.Equal(3, array.Cardinality.Maximum);
        Assert.Equal(FomEncodingKind.HlaFixedArray, array.EncodingKind);
        Assert.Equal(new long[] { 1, 2 }, enumerator.NumericValues);
        Assert.Equal(2, field.Cardinality.Minimum);
        Assert.Equal(new[] { "Slack", "HLAother" }, alternative.EnumeratorNames);
        Assert.True(alternative.IsOther);
        Assert.Equal(FomTransportationKind.Reliable, interaction.TransportationKind);
        Assert.Equal(FomOrderKind.Receive, interaction.OrderKind);
    }

    [Fact]
    public void TableRowConstructorsKeepTheirValues() {
        var dimension = new FomDimension("BerthZone", "BerthIndex", "12", "linear", "[0..12)", "Berths.", "N1");

        Assert.Equal(("BerthZone", "BerthIndex", "12", "linear", "[0..12)", "Berths.", "N1"),
            (dimension.Name, dimension.DataType, dimension.UpperBound, dimension.Normalization, dimension.Value, dimension.Semantics, dimension.Notes));
    }

    [Fact]
    public void FomTimeKeepsItsFourValues() {
        var time = new FomTime("HLAfloat64Time", "Seconds", "HLAfloat64Interval", "Lookahead");

        Assert.Equal(("HLAfloat64Time", "Seconds", "HLAfloat64Interval", "Lookahead"),
            (time.TimeStampDataType, time.TimeStampSemantics, time.LookaheadDataType, time.LookaheadSemantics));
        Assert.False(time.IsEmpty);
        Assert.False(new FomTime(lookaheadSemantics: "Lookahead").IsEmpty);
    }

    [Fact]
    public void FomTimeWithOnlyEmptyStringsIsEmpty() {
        Assert.True(new FomTime("", "", "", "").IsEmpty);
        Assert.False(new FomTime(timeStampDataType: "HLAfloat64Time").IsEmpty);
    }

    public static TheoryData<Action> NullNames => new() {
        () => _ = new FomObjectClass(null!),
        () => _ = new FomAttribute(null!),
        () => _ = new FomInteractionClass(null!),
        () => _ = new FomParameter(null!),
        () => _ = new FomDimension(null!),
        () => _ = new FomRoutingSpace(null!),
        () => _ = new FomTransportation(null!),
        () => _ = new FomSynchronization(null!),
        () => _ = new FomUpdateRate(null!),
        () => _ = new FomSwitch(null!),
        () => _ = new FomTag(null!),
        () => _ = new FomNote(null!),
        () => _ = new BasicDataType(null!, null, null, null, null),
        () => _ = new SimpleDataType(null!, null, null, null, null),
        () => _ = new EnumeratedDataType(null!, null),
        () => _ = new EnumeratorValue(null!, null),
        () => _ = new ArrayDataType(null!, null, null, null),
        () => _ = new FixedRecordDataType(null!, null, null),
        () => _ = new RecordField(null!, null, null, null, null, null, null),
        () => _ = new VariantRecordDataType(null!, null, null, null),
        () => _ = new VariantAlternative(null!, null, null),
    };

    [Theory]
    [MemberData(nameof(NullNames))]
    public void ANullNameIsRejected(Action create) =>
        Assert.Throws<ArgumentNullException>("name", create);

    // ---- child lists ---------------------------------------------------------------------------

    [Fact]
    public void ChildListsKeepTheirOrder() {
        var attributes = new[] { new FomAttribute("C"), new FomAttribute("A"), new FomAttribute("B") };
        var enumerators = new[] { new EnumeratorValue("Z", "0"), new EnumeratorValue("Y", "1") };
        var fields = new[] { new RecordField("Y", null, null, null, null, null, null), new RecordField("X", null, null, null, null, null, null) };
        var alternatives = new[] { new VariantAlternative("B", null, null), new VariantAlternative("A", null, null) };
        var parameters = new[] { new FomParameter("Second"), new FomParameter("First") };

        Assert.Equal(attributes, new FomObjectClass("Vessel", attributes: attributes).Attributes);
        Assert.Equal(enumerators, new EnumeratedDataType("State", null, enumerators: enumerators).Enumerators);
        Assert.Equal(fields, new FixedRecordDataType("Position", null, null, fields: fields).Fields);
        Assert.Equal(alternatives, new VariantRecordDataType("Choice", null, null, null, alternatives: alternatives).Alternatives);
        Assert.Equal(parameters, new FomInteractionClass("Request", parameters: parameters, dimensions: new[] { "Z", "A" }).Parameters);
        Assert.Equal(new[] { "Z", "A" }, new FomInteractionClass("Request", dimensions: new[] { "Z", "A" }).Dimensions);
    }

    [Fact]
    public void TheCallersListIsCopied() {
        var attributes = new List<FomAttribute> { new("Draught") };
        var dimensions = new List<string> { "BerthZone" };

        var vessel = new FomObjectClass("Vessel", attributes: attributes);
        var space = new FomRoutingSpace("Quay", dimensions: dimensions);
        attributes.Add(new FomAttribute("Late"));
        attributes.RemoveAt(0);
        dimensions.Clear();

        Assert.Equal("Draught", Assert.Single(vessel.Attributes).Name);
        Assert.Equal("BerthZone", Assert.Single(space.Dimensions));
    }

    [Fact]
    public void AChildGivenToTwoOwnersIsRejected() {
        var draught = new FomAttribute("Draught");
        var free = new EnumeratorValue("Free", "0");
        var x = new RecordField("X", null, null, null, null, null, null);
        var other = new VariantAlternative("Other", "HLAother", null);
        var berth = new FomParameter("Berth");
        _ = new FomObjectClass("Vessel", attributes: new[] { draught });
        _ = new EnumeratedDataType("State", null, enumerators: new[] { free });
        _ = new FixedRecordDataType("Position", null, null, fields: new[] { x });
        _ = new VariantRecordDataType("Choice", null, null, null, alternatives: new[] { other });
        _ = new FomInteractionClass("Request", parameters: new[] { berth });

        Assert.Throws<ArgumentException>("attributes", () => new FomObjectClass("Tug", attributes: new[] { draught }));
        Assert.Throws<ArgumentException>("enumerators", () => new EnumeratedDataType("Other", null, enumerators: new[] { free }));
        Assert.Throws<ArgumentException>("fields", () => new FixedRecordDataType("Other", null, null, fields: new[] { x }));
        Assert.Throws<ArgumentException>("alternatives", () => new VariantRecordDataType("Other", null, null, null, alternatives: new[] { other }));
        Assert.Throws<ArgumentException>("parameters", () => new FomInteractionClass("Other", parameters: new[] { berth }));
    }

    [Fact]
    public void AChildListedTwiceIsRejected() {
        var draught = new FomAttribute("Draught");

        Assert.Throws<ArgumentException>("attributes", () => new FomObjectClass("Vessel", attributes: new[] { draught, draught }));
    }

    [Fact]
    public void AChildOfALoadedDocumentIsRejected() {
        var loaded = FomLoader.Load(TestFiles.Path("Loader", "harbour.fed")).Document;
        var attribute = loaded.AllObjectClasses()[1].Attributes[0];

        Assert.Throws<ArgumentException>("attributes", () => new FomObjectClass("Copy", attributes: new[] { attribute }));
    }

    [Fact]
    public void ARejectedListClaimsNone() {
        var free = new FomAttribute("Free");
        var taken = new FomAttribute("Taken");
        _ = new FomObjectClass("Owner", attributes: new[] { taken });

        Assert.Throws<ArgumentException>(() => new FomObjectClass("Vessel", attributes: new[] { free, taken }));
        var tug = new FomObjectClass("Tug", attributes: new[] { free });

        Assert.Same(free, Assert.Single(tug.Attributes));
    }

    [Fact]
    public void ANullChildIsRejected() {
        Assert.Throws<ArgumentException>("attributes", () => new FomObjectClass("Vessel", attributes: new FomAttribute[] { null! }));
        Assert.Throws<ArgumentException>("parameters", () => new FomInteractionClass("Request", parameters: new FomParameter[] { null! }));
        Assert.Throws<ArgumentException>("enumerators", () => new EnumeratedDataType("State", null, enumerators: new EnumeratorValue[] { null! }));
    }

    [Fact]
    public void ANullDimensionNameIsRejected() {
        Assert.Throws<ArgumentException>("dimensions", () => new FomAttribute("Draught", dimensions: new string[] { null! }));
        Assert.Throws<ArgumentException>("dimensions", () => new FomInteractionClass("Request", dimensions: new string[] { null! }));
        Assert.Throws<ArgumentException>("dimensions", () => new FomRoutingSpace("Quay", dimensions: new string[] { null! }));
    }

    [Fact]
    public void ARejectedDimensionNameLeavesTheParametersUnclaimed() {
        var parameters = new[] { new FomParameter("Berth"), new FomParameter("Tide") };

        Assert.Throws<ArgumentException>("dimensions", () =>
            new FomInteractionClass("Request", parameters: parameters, dimensions: new string[] { null! }));

        var retry = new FomInteractionClass("Other", parameters: parameters);
        Assert.Equal(parameters, retry.Parameters);
    }

    [Fact]
    public void TheSameDimensionNameMayBeGivenToSeveralOwners() {
        var names = new[] { "BerthZone" };

        var attribute = new FomAttribute("Draught", dimensions: names);
        var interaction = new FomInteractionClass("Request", dimensions: names);

        Assert.Equal(attribute.Dimensions, interaction.Dimensions);
    }
}
