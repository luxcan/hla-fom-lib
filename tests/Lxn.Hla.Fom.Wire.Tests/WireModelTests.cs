using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireModel: creation, the Types list, TryGetType and the order of the findings.</summary>
public class WireModelTests {
    [Fact]
    public void Create_NullDocument_Throws() {
        var exception = Assert.Throws<ArgumentNullException>(() => WireModel.Create(null!));

        Assert.Equal("document", exception.ParamName);
    }

    [Fact]
    public void Types_ListTheDocumentsTypesFirstThenTheMimSkippingHiddenNames() {
        var model = Ieee1516(Basic("Raw16", "16", "Big"), Basic("HLAoctet", "8", null), Simple("Metres", "Raw16"));

        var names = model.Types.Select(t => t.Name).ToList();
        Assert.Equal(new[] { "Raw16", "HLAoctet", "Metres" }, names.Take(3));
        Assert.Single(names, name => string.Equals(name, "HLAoctet", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("HLAinteger16BE", names[3]);
    }

    [Fact]
    public void Types_RepeatedDocumentName_KeepsTheFirstDefinition() {
        var first = Basic("Gauge", "16", "Big");
        var model = Ieee1516(first, Basic("GAUGE", "32", "Big"));

        Assert.Same(first, Assert.Single(model.Types, t => NameIs(t, "Gauge")).DataType);
        Assert.Same(first, model.Type("gauge").DataType);
    }

    [Fact]
    public void TryGetType_IgnoresCase() {
        var model = Ieee1516();

        Assert.Same(model.Type("HLAfloat64BE"), model.Type("hlaFLOAT64be"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("NA")]
    [InlineData("n/a")]
    [InlineData("Nowhere")]
    [InlineData("HLAfloat64BE[]")]
    public void TryGetType_EmptyNotApplicableUndefinedOrSynthesisedName_IsFalse(string name) {
        var model = Ieee1516();

        Assert.False(model.TryGetType(name, out var type));
        Assert.Null(type);
    }

    [Fact]
    public void TryGetType_NotApplicableEvenWhenADocumentTypeIsNamedSo_IsFalse() {
        var model = Ieee1516(Basic("NA", "8", null));

        Assert.False(model.TryGetType("NA", out _));
    }

    [Fact]
    public void TryGetType_DefinedButUnresolvable_ReturnsTheUnresolvedType() {
        var model = Ieee1516(Basic("Gauge", "12", "Big"));

        Assert.True(model.TryGetType("Gauge", out var type));
        Assert.Equal(WireTypeKind.Unresolved, type!.Kind);
    }

    [Fact]
    public void TryGetType_NullName_Throws() {
        var exception = Assert.Throws<ArgumentNullException>(() => Ieee1516().TryGetType(null!, out _));

        Assert.Equal("dataTypeName", exception.ParamName);
    }

    [Fact]
    public void Findings_AreInTypesOrderEvenWhenRaisedWhileResolvingALaterType() {
        // Resolving Flag (a simple type, listed before enumerations) resolves Berth first, so Berth's
        // finding is raised first; it is still listed after Flag's.
        var model = Ieee1516(
            Simple("Flag", "Berth"),
            Simple("Depth", "Fathoms"),
            Enumerated("Berth", "HLAoctet", "Free", "Taken=1"));

        Assert.Equal(
            new[] { ("Flag", WireFindingKind.InvalidRepresentation), ("Fathoms", WireFindingKind.UndefinedDataType), ("Berth", WireFindingKind.EnumeratorValuesUnknown) },
            model.Findings.Select(f => (f.TypeName!, f.Kind)));
    }

    [Fact]
    public void Findings_AreModelFindingsWithoutOffsetsOrChoices() {
        var model = Ieee1516(Simple("Depth", "Fathoms"));

        var finding = Assert.Single(model.Findings);
        Assert.Null(finding.Offset);
        Assert.Null(finding.Length);
        Assert.Equal("", finding.FieldPath);
        Assert.Empty(finding.Choices);
    }

    [Fact]
    public void HasErrors_OnlyWarnings_IsFalse() {
        var model = Ieee1516(Basic("Gauge", "32", null), Enumerated("Berth", "HLAoctet", "Free"));

        Assert.Equal(2, model.Findings.Count);
        Assert.False(model.HasErrors);
    }

    [Fact]
    public void Create_SameDocumentTwice_GivesTheSameTypesAndFindings() {
        var document = Document(
            FomStandard.Ieee1516_2010,
            Basic("Gauge", "32", null),
            Simple("Loop", "Loop"),
            Simple("Depth", "Fathoms"),
            Enumerated("Berth", "HLAoctet", "Free"));

        var first = WireModel.Create(document);
        var second = WireModel.Create(document);

        Assert.Equal(first.Types.Select(Describe), second.Types.Select(Describe));
        Assert.Equal(first.Findings.Select(f => f.ToString()), second.Findings.Select(f => f.ToString()));
        Assert.NotSame(first.Type("Gauge"), second.Type("Gauge"));
    }

    [Fact]
    public void Types_AreReadOnly() {
        var model = Ieee1516();

        Assert.False(model.Types is WireType[]);
        Assert.False(model.Findings is WireFinding[]);
    }

    private static string Describe(WireType type) => $"{type} {type.FixedSize} {type.Assumptions} {type.IsResolved}";

    private static bool NameIs(WireType type, string name) => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase);
}
