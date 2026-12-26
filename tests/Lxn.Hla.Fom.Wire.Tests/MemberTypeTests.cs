using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// WireModel.TryGetMemberType: attributes and parameters, HLA 1.3 member cardinality, NA and
/// missing datatypes, the order of member findings, determinism and foreign members.
/// </summary>
public class MemberTypeTests {
    private static readonly FomDocument Members = FomLoader.Load(Path("Wire", "members.omt")).Document;

    private static readonly WireModel MembersModel = WireModel.Create(Members);

    // ------------------------------------------------------------- the OMT fixture

    [Fact]
    public void Attribute_CardinalityOne_IsItsDatatype() {
        Assert.Same(MembersModel.Type("float"), MembersModel.MemberType(Members.AttributeOf("Vessel", "Draught")));
        Assert.Same(MembersModel.Type("GaugeSet"), MembersModel.MemberType(Members.AttributeOf("Vessel", "Moorings")));
    }

    [Fact]
    public void Attribute_NoCardinality_IsItsDatatype() {
        Assert.Same(MembersModel.Type("HullPlates"), MembersModel.MemberType(Members.AttributeOf("Vessel", "Hull")));
    }

    [Theory]
    [InlineData("Fenders", "short", "short[]", "i16be[*]", 2)]
    [InlineData("Holds", "unsigned long", "unsigned long[]", "u32be[*]", 4)]
    public void Attribute_ZeroOrOneOrMore_IsALengthFromBufferArrayOfItsDatatype(
        string attributeName, string elementName, string arrayName, string signature, int stride) {
        var array = Assert.IsType<WireArrayType>(MembersModel.MemberType(Members.AttributeOf("Vessel", attributeName)));

        Assert.Equal(arrayName, array.Name);
        Assert.Equal(WireTypeKind.Array, array.Kind);
        Assert.Null(array.DataType);
        Assert.Same(MembersModel.Type(elementName), array.ElementType);
        Assert.Equal(WireArrayLayout.LengthFromBuffer, array.Layout);
        Assert.Equal(FomCardinalityKind.Range, array.Cardinality.Kind);
        Assert.Null(array.FixedCount);
        Assert.Null(array.FixedSize);
        Assert.Equal(0, array.MinimumSize);
        Assert.Equal(0, array.FirstElementOffset);
        Assert.Equal(stride, array.ElementStride);
        Assert.Equal(stride, array.Boundary);
        Assert.Equal(signature, array.Signature);
        Assert.Equal(WireAssumptions.LengthFromBuffer | WireAssumptions.ByteOrderAssumed, array.Assumptions);
        Assert.True(array.IsResolved);
    }

    [Fact]
    public void Attribute_OneOrMore_KeepsItsLowerBoundForTheDecoder() {
        var array = Assert.IsType<WireArrayType>(MembersModel.MemberType(Members.AttributeOf("Vessel", "Holds")));

        Assert.Equal(1, array.Cardinality.Minimum);
        Assert.Null(array.Cardinality.Maximum);
    }

    [Fact]
    public void Attribute_FixedCountAboveOne_IsAFixedArrayWithHla13Cardinality() {
        var array = Assert.IsType<WireArrayType>(MembersModel.MemberType(Members.AttributeOf("Vessel", "MastHeights")));

        Assert.Equal("double[4]", array.Name);
        Assert.Equal(WireArrayLayout.Fixed, array.Layout);
        Assert.Equal(4, array.FixedCount);
        Assert.Equal(32, array.FixedSize);
        Assert.Equal(32, array.MinimumSize);
        Assert.Equal(8, array.Boundary);
        Assert.Equal(8, array.ElementStride);
        Assert.Equal("f64be[4]", array.Signature);
        Assert.Equal(WireAssumptions.Hla13Cardinality | WireAssumptions.ByteOrderAssumed, array.Assumptions);
    }

    [Fact]
    public void Attribute_NotApplicable_IsUnresolvedWithReasonNotApplicableAndNoFinding() {
        var type = Assert.IsType<WireUnresolvedType>(MembersModel.MemberType(Members.AttributeOf("Vessel", "Pennant")));

        Assert.Equal(WireFindingKind.NotApplicable, type.Reason);
        Assert.Equal("N/A", type.Name);
        Assert.Null(type.DataType);
        Assert.Equal("?", type.Signature);
        Assert.Contains("Vessel.Pennant", type.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(MembersModel.Findings, f => f.FieldPath == "Pennant");
    }

    [Fact]
    public void Attribute_FixedCountOverATypeThatTakesTheRemainder_IsUnresolvedWithAMemberFinding() {
        var type = Assert.IsType<WireUnresolvedType>(MembersModel.MemberType(Members.AttributeOf("Vessel.Tug", "TowLines")));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, type.Reason);
        var finding = Assert.Single(MembersModel.Findings, f => f.FieldPath == "TowLines");
        Assert.Equal(WireFindingKind.UnsupportedConstruct, finding.Kind);
        Assert.Equal("GaugeSet", finding.TypeName);
        Assert.Equal(finding.Message, type.Message);
        Assert.Contains("Tug.TowLines", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Attribute_MultiDimensionalCardinality_IsUnresolvedWithUnsupportedConstruct() {
        var type = Assert.IsType<WireUnresolvedType>(MembersModel.MemberType(Members.AttributeOf("Crane", "Grid")));

        Assert.Equal(WireFindingKind.UnsupportedConstruct, type.Reason);
        var finding = Assert.Single(MembersModel.Findings, f => f.FieldPath == "Grid");
        Assert.Equal("short", finding.TypeName);
        Assert.Contains("'2,3'", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parameters_FollowTheSameRules() {
        Assert.Same(MembersModel.Type("short"), MembersModel.MemberType(Members.ParameterOf("BerthRequest", "Berth")));

        var slots = Assert.IsType<WireArrayType>(MembersModel.MemberType(Members.ParameterOf("BerthRequest", "Slots")));
        Assert.Equal("octet[]", slots.Name);
        Assert.Equal(WireArrayLayout.LengthFromBuffer, slots.Layout);

        var remark = Assert.IsType<WireUnresolvedType>(MembersModel.MemberType(Members.ParameterOf("BerthRequest", "Remark")));
        Assert.Equal(WireFindingKind.NotApplicable, remark.Reason);
    }

    [Fact]
    public void Findings_ListTypesFirstThenMembersInClassPreOrderAndDeclarationOrder() {
        // TideLog is a type; Tug (a subclass of Vessel) comes before Crane in pre-order.
        Assert.Equal(
            new[] { ("TideLog", "Readings"), ("GaugeSet", "TowLines"), ("short", "Grid") },
            MembersModel.Findings.Select(f => (f.TypeName!, f.FieldPath)));
        Assert.All(MembersModel.Findings, f => Assert.Equal(WireFindingKind.UnsupportedConstruct, f.Kind));
        Assert.True(MembersModel.HasErrors);
    }

    [Fact]
    public void SynthesisedMemberTypes_AreNotListedOrFoundByName() {
        Assert.All(MembersModel.Types, t => Assert.NotNull(t.DataType));
        Assert.False(MembersModel.TryGetType("short[]", out _));
        Assert.False(MembersModel.TryGetType("double[4]", out _));
    }

    [Fact]
    public void Create_SameDocumentTwice_GivesEqualMemberTypesAndFindings() {
        var first = WireModel.Create(Members);
        var second = WireModel.Create(Members);

        Assert.Equal(Dump(first), Dump(second));
        Assert.Equal(first.Findings.Select(f => f.ToString()), second.Findings.Select(f => f.ToString()));
        Assert.NotSame(first.MemberType(Members.AttributeOf("Vessel", "Fenders")), second.MemberType(Members.AttributeOf("Vessel", "Fenders")));
    }

    // ------------------------------------------------------------- .fed only

    [Fact]
    public void FedOnlyDocument_EveryMemberIsUnresolvedWithReasonNoTypeInformationAndNoFinding() {
        var document = FomLoader.Load(Path("Wire", "members.fed")).Document;
        var model = WireModel.Create(document);

        var attributes = document.AllObjectClasses().SelectMany(c => c.Attributes).ToList();
        var parameters = document.AllInteractionClasses().SelectMany(c => c.Parameters).ToList();
        Assert.Contains(attributes, a => a.Name == "TowLines");
        Assert.Contains(parameters, p => p.Name == "Slots");
        Assert.All(attributes.Select(model.MemberType).Concat(parameters.Select(model.MemberType)), type => {
            var unresolved = Assert.IsType<WireUnresolvedType>(type);
            Assert.Equal(WireFindingKind.NoTypeInformation, unresolved.Reason);
            Assert.Equal("", unresolved.Name);
        });
        Assert.Empty(model.Findings);
        Assert.False(model.HasErrors);
    }

    // ------------------------------------------------------------- hand-built documents

    [Theory]
    [InlineData(FomStandard.Ieee1516_2010, "NA")]
    [InlineData(FomStandard.Hla13, "na")]
    [InlineData(FomStandard.Hla13, "N/A")]
    public void Attribute_NotApplicableInAnySpelling_HasReasonNotApplicableEvenWithACardinality(FomStandard standard, string dataType) {
        var document = ShipDocument(standard, new[] { Attribute("Flag", dataType, "0+") });

        var type = Assert.IsType<WireUnresolvedType>(WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Flag")));

        Assert.Equal(WireFindingKind.NotApplicable, type.Reason);
        Assert.Equal(dataType, type.Name);
    }

    [Theory]
    [InlineData(FomStandard.Hla13, null)]
    [InlineData(FomStandard.Hla13, "")]
    [InlineData(FomStandard.Hla13, "  ")]
    [InlineData(FomStandard.Ieee1516_2010, null)]
    [InlineData(FomStandard.Unknown, "")]
    public void Attribute_BlankDatatype_HasReasonNoTypeInformation(FomStandard standard, string? dataType) {
        var document = ShipDocument(standard, new[] { Attribute("Flag", dataType, "1+") });
        var model = WireModel.Create(document);

        var type = Assert.IsType<WireUnresolvedType>(model.MemberType(document.AttributeOf("Ship", "Flag")));

        Assert.Equal(WireFindingKind.NoTypeInformation, type.Reason);
        Assert.Equal("", type.Name);
        Assert.False(type.IsResolved);
        Assert.Empty(model.Findings);
        Assert.Equal(standard == FomStandard.Hla13, type.Message.Contains(".fed"));
    }

    [Fact]
    public void Ieee1516Document_IgnoresAMemberCardinality() {
        var document = ShipDocument(FomStandard.Ieee1516_2010, new[] { Attribute("Heading", "HLAfloat32BE", "0+") });
        var model = WireModel.Create(document);

        Assert.Same(model.Type("HLAfloat32BE"), model.MemberType(document.AttributeOf("Ship", "Heading")));
    }

    [Fact]
    public void UnknownStandardDocument_AppliesTheHla13MemberCardinality() {
        var document = ShipDocument(FomStandard.Unknown, new[] { Attribute("Heading", "float", "3") });

        Assert.Equal("float[3]", WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Heading")).Name);
    }

    [Theory]
    [InlineData("Dynamic", "short[]", WireArrayLayout.LengthFromBuffer, null)]
    [InlineData("[1..5]", "short[]", WireArrayLayout.LengthFromBuffer, null)]
    [InlineData("2+", "short[]", WireArrayLayout.LengthFromBuffer, null)]
    [InlineData("[2..2]", "short[2]", WireArrayLayout.Fixed, 4)]
    [InlineData("0", "short[0]", WireArrayLayout.Fixed, 0)]
    public void Attribute_OtherCardinalities_GiveTheMatchingArray(string cardinality, string name, WireArrayLayout layout, int? fixedSize) {
        var document = ShipDocument(FomStandard.Hla13, new[] { Attribute("Fenders", "short", cardinality) });

        var array = Assert.IsType<WireArrayType>(WireModel.Create(document).MemberType(document.AttributeOf("Ship", "Fenders")));

        Assert.Equal(name, array.Name);
        Assert.Equal(layout, array.Layout);
        Assert.Equal(fixedSize, array.FixedSize);
        Assert.Equal(cardinality, array.Cardinality.Text);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("[1..1]")]
    public void Attribute_ExactlyOne_IsItsDatatype(string cardinality) {
        var document = ShipDocument(FomStandard.Hla13, new[] { Attribute("Speed", "float", cardinality) });
        var model = WireModel.Create(document);

        Assert.Same(model.Type("float"), model.MemberType(document.AttributeOf("Ship", "Speed")));
    }

    [Fact]
    public void Attribute_UndefinedDatatype_IsReportedOnceAmongTheMemberFindings() {
        var document = ShipDocument(
            FomStandard.Hla13,
            new[] { Attribute("Cargo", "Manifest"), Attribute("Ballast", "manifest", "0+") },
            Simple("Heading", "Bearing"));
        var model = WireModel.Create(document);

        Assert.Equal(
            new[] { (WireFindingKind.UndefinedDataType, "Bearing"), (WireFindingKind.UndefinedDataType, "Manifest") },
            model.Findings.Select(f => (f.Kind, f.TypeName!)));
        Assert.Contains("Ship.Cargo", model.Findings[1].Message, StringComparison.Ordinal);
        var cargo = Assert.IsType<WireUnresolvedType>(model.MemberType(document.AttributeOf("Ship", "Cargo")));
        Assert.Equal(WireFindingKind.UndefinedDataType, cargo.Reason);
        var ballast = Assert.IsType<WireArrayType>(model.MemberType(document.AttributeOf("Ship", "Ballast")));
        Assert.Same(cargo, ballast.ElementType);
        Assert.False(ballast.IsResolved);
    }

    [Fact]
    public void Attribute_UndefinedDatatypeATypeAlsoNames_IsReportedOnlyWithTheType() {
        var document = ShipDocument(FomStandard.Hla13, new[] { Attribute("Heading", "Bearing") }, Simple("Course", "Bearing"));

        WireModel.Create(document).SingleFinding(WireFindingKind.UndefinedDataType, "Bearing");
    }

    [Fact]
    public void Attribute_CatalogueTypeWithoutAnEncoding_RaisesItsFindingOnceAMemberUsesIt() {
        var unused = WireModel.Create(ShipDocument(FomStandard.Hla13, new[] { Attribute("Callsign", "short") }));
        var document = ShipDocument(FomStandard.Hla13, new[] { Attribute("Callsign", "string"), Attribute("Motto", "string", "0+") });
        var model = WireModel.Create(document);

        Assert.Empty(unused.Findings);
        model.SingleFinding(WireFindingKind.UnsupportedConstruct, "string");
        Assert.True(model.HasErrors);
        Assert.Same(model.Type("string"), model.MemberType(document.AttributeOf("Ship", "Callsign")));
        var motto = Assert.IsType<WireArrayType>(model.MemberType(document.AttributeOf("Ship", "Motto")));
        Assert.Equal("string[]", motto.Name);
        Assert.False(motto.IsResolved);
    }

    [Fact]
    public void Attribute_ArrayOverATypeThirtyTwoLevelsDeep_IsUnresolvedButTheTypeItselfIsNot() {
        // Level k (1-based) is a simple type over level k + 1; level 32 is the basic type, so Level1 nests 32 deep.
        var dataTypes = new FomDataType[32];
        dataTypes[0] = Basic("Level32", "16", "Big");
        for (var level = 1; level <= 31; level++) {
            dataTypes[level] = Simple("Level" + level, "Level" + (level + 1));
        }

        var document = ShipDocument(FomStandard.Hla13, new[] { Attribute("Single", "Level1"), Attribute("Many", "Level1", "2"), Attribute("Fewer", "Level2", "2") }, dataTypes);
        var model = WireModel.Create(document);

        Assert.Same(model.Type("Level1"), model.MemberType(document.AttributeOf("Ship", "Single")));
        Assert.Equal(WireFindingKind.UnsupportedConstruct, Assert.IsType<WireUnresolvedType>(model.MemberType(document.AttributeOf("Ship", "Many"))).Reason);
        Assert.Equal("Level2[2]", model.MemberType(document.AttributeOf("Ship", "Fewer")).Name);
        var finding = Assert.Single(model.Findings);
        Assert.Equal("Many", finding.FieldPath);
        Assert.Contains("32", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MemberFindings_FollowTypeFindingsAndParametersFollowAttributes() {
        var builder = new FomDocumentBuilder(FomStandard.Hla13);
        builder.AddDataType(Simple("Course", "Bearing"));
        builder.AddInteractionClass(new FomInteractionClass("Hail", parameters: new[] { new FomParameter("Words", "Speech") }));
        var ship = new FomObjectClass("Ship", attributes: new[] { Attribute("Grid", "short", "2,3") });
        builder.AddObjectClass(ship);
        builder.AddObjectClass(new FomObjectClass("Ferry", attributes: new[] { Attribute("Decks", "Deck") }), ship);
        var model = WireModel.Create(builder.Build());

        Assert.Equal(new[] { "Bearing", "short", "Deck", "Speech" }, model.Findings.Select(f => f.TypeName));
        // An undefined name is a finding about that name, as it is for types, so it names no member field.
        Assert.Equal(new[] { "", "Grid", "", "" }, model.Findings.Select(f => f.FieldPath));
        Assert.Contains("Ship.Ferry.Decks", model.Findings[2].Message, StringComparison.Ordinal);
        Assert.Contains("Hail.Words", model.Findings[3].Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------- foreign members and arguments

    [Fact]
    public void TryGetMemberType_AMemberOfAnotherLoadOfTheSameFom_IsFalse() {
        var other = FomLoader.Load(Path("Wire", "members.omt")).Document;

        Assert.False(MembersModel.TryGetMemberType(other.AttributeOf("Vessel", "Draught"), out var attributeType));
        Assert.Null(attributeType);
        Assert.False(MembersModel.TryGetMemberType(other.ParameterOf("BerthRequest", "Berth"), out var parameterType));
        Assert.Null(parameterType);
    }

    [Fact]
    public void TryGetMemberType_AMemberOfNoDocument_IsFalse() {
        Assert.False(MembersModel.TryGetMemberType(Attribute("Draught", "float"), out _));
        Assert.False(MembersModel.TryGetMemberType(new FomParameter("Berth", "short"), out _));
    }

    [Fact]
    public void TryGetMemberType_NullAttribute_Throws() {
        var exception = Assert.Throws<ArgumentNullException>(() => MembersModel.TryGetMemberType((FomAttribute)null!, out _));

        Assert.Equal("attribute", exception.ParamName);
    }

    [Fact]
    public void TryGetMemberType_NullParameter_Throws() {
        var exception = Assert.Throws<ArgumentNullException>(() => MembersModel.TryGetMemberType((FomParameter)null!, out _));

        Assert.Equal("parameter", exception.ParamName);
    }

    /// <summary>Every member's type as text, in class pre-order and declaration order.</summary>
    private static string[] Dump(WireModel model) =>
        Members.AllObjectClasses().SelectMany(c => c.Attributes).Select(model.MemberType)
            .Concat(Members.AllInteractionClasses().SelectMany(c => c.Parameters).Select(model.MemberType))
            .Select(t => $"{t.Name} {t.Kind} {t.FixedSize} {t.MinimumSize} {t.Boundary} {t.Signature} {t.Assumptions} {t.IsResolved}")
            .ToArray();
}
