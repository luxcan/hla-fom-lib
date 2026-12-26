using System;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// <see cref="FomDocumentBuilder"/>: linking classes by instance, the documented exceptions, the
/// ordering rules, and that <c>Build</c> seals the document the way a load does.
/// </summary>
public sealed class FomDocumentBuilderTests {
    // ---- linking and qualified names -----------------------------------------------------------

    [Fact]
    public void Build_LinksClassesAndComputesEveryQualifiedName() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        var vessel = new FomObjectClass("Vessel", attributes: new[] { new FomAttribute("Draught", "Metres") });
        var request = new FomInteractionClass("BerthRequest", parameters: new[] { new FomParameter("Berth") });
        var interactionRoot = new FomInteractionClass("HLAinteractionRoot");
        var state = new EnumeratedDataType("BerthState", "HLAinteger32BE", enumerators: new[] { new EnumeratorValue("Free", "0") });
        builder.AddObjectClass(root);
        builder.AddObjectClass(vessel, root);
        builder.AddInteractionClass(interactionRoot);
        builder.AddInteractionClass(request, interactionRoot);
        builder.AddDataType(state);
        builder.AddDimension(new FomDimension("BerthZone"));

        var document = builder.Build();

        Assert.Equal("HLAobjectRoot", root.QualifiedName);
        Assert.Equal("HLAobjectRoot.Vessel", vessel.QualifiedName);
        Assert.Equal("HLAobjectRoot.Vessel.Draught", vessel.Attributes[0].QualifiedName);
        Assert.Equal("HLAinteractionRoot.BerthRequest", request.QualifiedName);
        Assert.Equal("HLAinteractionRoot.BerthRequest.Berth", request.Parameters[0].QualifiedName);
        Assert.Equal("BerthState", state.QualifiedName);
        Assert.Equal("BerthState.Free", state.Enumerators[0].QualifiedName);
        Assert.Equal("BerthZone", document.Dimensions[0].QualifiedName);
        Assert.Same(root, vessel.Parent);
        Assert.Equal(new[] { vessel }, root.Children);
        Assert.Equal(1, vessel.Depth);
    }

    [Fact]
    public void Build_SealsTheDocumentLikeALoad() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        var vessel = new FomObjectClass("Vessel", attributes: new[] { new FomAttribute("Draught", cardinality: "3") });
        builder.AddObjectClass(root);
        builder.AddObjectClass(vessel, root);

        var document = builder.Build();

        Assert.True(document.IsSealed);
        Assert.Equal(1, document.AttributeCount);
        Assert.False(document.IsEmpty);
        Assert.True(document.TryGetObjectClass("Vessel", out var found));
        Assert.Same(vessel, found);
        Assert.True(found.TryGetAttribute("Draught", out var draught));
        Assert.Same(vessel, draught.DeclaredBy);
        Assert.Throws<InvalidOperationException>(() => document.ObjectClasses.Add(new FomObjectClass("Late")));
        Assert.Throws<InvalidOperationException>(() => vessel.Attributes.Add(new FomAttribute("Late")));
    }

    [Fact]
    public void AnEmptyBuilderBuildsAnEmptySealedDocument() {
        var document = new FomDocumentBuilder(FomStandard.Hla13).Build();

        Assert.True(document.IsSealed);
        Assert.True(document.IsEmpty);
        Assert.False(document.HasErrors);
        Assert.Equal(FomStandard.Hla13, document.Standard);
        Assert.True(document.Time.IsEmpty);
        Assert.Null(document.Identification.Name);
        Assert.Empty(document.Identification.References);
    }

    [Fact]
    public void TheDocumentTakesTheBuildersStandardSourceIdentificationAndTime() {
        var identification = new ModelIdentificationBuilder { Name = "Harbour" }.Build();
        var time = new FomTime("HLAfloat64Time");
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2025) {
            SourcePath = "harbour.xml",
            SourceNamespace = "urn:harbour",
            Identification = identification,
            Time = time,
        };

        var document = builder.Build();

        Assert.Equal(FomStandard.Ieee1516_2025, document.Standard);
        Assert.Equal("harbour.xml", document.SourcePath);
        Assert.Equal("urn:harbour", document.SourceNamespace);
        Assert.Same(identification, document.Identification);
        Assert.Same(time, document.Time);
    }

    [Fact]
    public void AParentAddedAfterItsChildStillLinks() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        var vessel = new FomObjectClass("Vessel");
        var tug = new FomObjectClass("Tug");
        builder.AddObjectClass(tug, vessel);
        builder.AddObjectClass(vessel, root);
        builder.AddObjectClass(root);

        var document = builder.Build();

        Assert.Equal(new[] { root, vessel, tug }, document.AllObjectClasses());
        Assert.Equal("HLAobjectRoot.Vessel.Tug", tug.QualifiedName);
        Assert.Equal(2, tug.Depth);
        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public void RootsAndSiblingsKeepTheOrderOfTheAddCalls() {
        var builder = new FomDocumentBuilder(FomStandard.Hla13);
        var second = new FomObjectClass("Second");
        var first = new FomObjectClass("First");
        var c = new FomObjectClass("C");
        var a = new FomObjectClass("A");
        var b = new FomObjectClass("B");
        builder.AddObjectClass(second);
        builder.AddObjectClass(c, first);
        builder.AddObjectClass(first);
        builder.AddObjectClass(a, first);
        builder.AddObjectClass(b, first);

        var document = builder.Build();

        Assert.Equal(new[] { second, first }, document.ObjectClasses);
        Assert.Equal(new[] { c, a, b }, first.Children);
    }

    [Fact]
    public void DataTypesGoToTheTableForTheirKindInCallOrder() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var basic = new BasicDataType("Octet", "8", null, "Big", null);
        var simple = new SimpleDataType("Metres", "HLAfloat64BE", "m", null, null);
        var enumerated = new EnumeratedDataType("State", "HLAinteger32BE");
        var array = new ArrayDataType("Names", "HLAunicodeString", "Dynamic", "HLAvariableArray");
        var record = new FixedRecordDataType("Position", "HLAfixedRecord", null);
        var variant = new VariantRecordDataType("Choice", "Kind", "State", "HLAvariantRecord");
        var secondBasic = new BasicDataType("Word", "16", null, "Little", null);
        builder.AddDataType(variant);
        builder.AddDataType(record);
        builder.AddDataType(array);
        builder.AddDataType(enumerated);
        builder.AddDataType(simple);
        builder.AddDataType(basic);
        builder.AddDataType(secondBasic);

        var tables = builder.Build().DataTypes;

        Assert.Equal(new[] { basic, secondBasic }, tables.BasicDataRepresentations);
        Assert.Equal(new[] { simple }, tables.SimpleDataTypes);
        Assert.Equal(new[] { enumerated }, tables.EnumeratedDataTypes);
        Assert.Equal(new[] { array }, tables.ArrayDataTypes);
        Assert.Equal(new[] { record }, tables.FixedRecordDataTypes);
        Assert.Equal(new[] { variant }, tables.VariantRecordDataTypes);
        Assert.All(tables.AllDataTypes(), dataType => Assert.Equal(FomDataTypeOrigin.Document, dataType.Origin));
        Assert.True(tables.TryGetDataType("metres", out var found));
        Assert.Same(simple, found);
    }

    [Fact]
    public void TableRowsKeepTheirCallOrder() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var rows = new[] { new FomTag("SendReceiveTag"), new FomTag("UpdateReflectTag") };
        builder.AddTag(rows[1]);
        builder.AddTag(rows[0]);
        builder.AddRoutingSpace(new FomRoutingSpace("Quay", dimensions: new[] { "BerthZone", "Depth" }));
        builder.AddTransportation(new FomTransportation("Radio", "No"));
        builder.AddSynchronization(new FomSynchronization("HighTide", "Register", "TideHeight"));
        builder.AddUpdateRate(new FomUpdateRate("Gauge", "1"));
        builder.AddSwitch(new FomSwitch("AutoProvide", "Enabled", "No"));
        builder.AddNote(new FomNote("N1", "Tide", "Tides follow the moon."));

        var document = builder.Build();

        Assert.Equal(new[] { rows[1], rows[0] }, document.Tags);
        Assert.Equal(new[] { "BerthZone", "Depth" }, document.RoutingSpaces[0].Dimensions);
        Assert.Equal("No", document.Transportations[0].Reliable);
        Assert.Equal(("Register", "TideHeight"), (document.Synchronizations[0].Capability, document.Synchronizations[0].DataType));
        Assert.Equal("1", document.UpdateRates[0].Rate);
        Assert.Equal(("Enabled", "No"), (document.Switches[0].IsEnabled, document.Switches[0].ResignSwitch));
        Assert.Equal(("Tide", "Tides follow the moon."), (document.Notes[0].Label, document.Notes[0].Text));
    }

    // ---- diagnostics ---------------------------------------------------------------------------

    [Fact]
    public void AddedDiagnosticsKeepCallOrderBeforeBuildsOwn() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var completeness = new FomDiagnostic(DiagnosticSeverity.Warning, FomDiagnosticCategory.Completeness, "Datatype 'Metres' is used by 1 element but defined nowhere.", code: "FOM8001", subject: "Metres");
        var reading = new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Reading, "stored");
        var a = new FomObjectClass("A");
        var b = new FomObjectClass("B");
        builder.AddDiagnostic(completeness);
        builder.AddDiagnostic(reading);
        builder.AddObjectClass(a, b);
        builder.AddObjectClass(b, a);

        var document = builder.Build();

        Assert.Equal(3, document.Diagnostics.Count);
        Assert.Same(completeness, document.Diagnostics[0]);
        Assert.Same(reading, document.Diagnostics[1]);
        Assert.Equal(FomDiagnosticCategory.Structure, document.Diagnostics[2].Category);
    }

    [Fact]
    public void BuildDoesNotRunTheCompletenessCheck() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddObjectClass(new FomObjectClass("HLAobjectRoot", attributes: new[] { new FomAttribute("Draught", "UndefinedMetres") }));

        var document = builder.Build();

        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public void AStoredErrorDiagnosticMakesTheDocumentHaveErrors() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddDiagnostic(new FomDiagnostic(DiagnosticSeverity.Error, FomDiagnosticCategory.Content, "stored"));

        Assert.True(builder.Build().HasErrors);
    }

    // ---- parent loops --------------------------------------------------------------------------

    [Fact]
    public void AParentLoopIsBrokenAtTheClosingLinkAndReportedAsFom7002() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var a = new FomObjectClass("A");
        var b = new FomObjectClass("B");
        var c = new FomObjectClass("C");
        builder.AddObjectClass(a, b);
        builder.AddObjectClass(b, c);
        builder.AddObjectClass(c, a);

        var document = builder.Build();

        // Linking C under A would close the loop A -> B -> C -> A, so C becomes a root.
        Assert.Equal(new[] { c }, document.ObjectClasses);
        Assert.Equal(new[] { c, b, a }, document.AllObjectClasses());
        Assert.Null(c.Parent);
        Assert.Empty(a.Children);
        Assert.Equal("C.B.A", a.QualifiedName);
        var error = Assert.Single(document.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal(FomDiagnosticCategory.Structure, error.Category);
        Assert.Equal("FOM7002", error.Code);
        Assert.Equal("C", error.Subject);
        Assert.Equal(new[] { "C.B.A" }, error.RelatedElements);
        Assert.True(document.HasErrors);
    }

    [Fact]
    public void AClassGivenAsItsOwnParentBecomesARootWithFom7002() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var interaction = new FomInteractionClass("Loop");
        builder.AddInteractionClass(interaction, interaction);

        var document = builder.Build();

        Assert.Equal(new[] { interaction }, document.InteractionClasses);
        Assert.Empty(interaction.Children);
        Assert.Null(interaction.Parent);
        Assert.Equal("FOM7002", Assert.Single(document.Diagnostics).Code);
    }

    [Fact]
    public void ALoopBelowARootKeepsTheRestOfTheTree() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        var a = new FomObjectClass("A");
        var b = new FomObjectClass("B");
        var leaf = new FomObjectClass("Leaf");
        builder.AddObjectClass(root);
        builder.AddObjectClass(a, b);
        builder.AddObjectClass(leaf, a);
        builder.AddObjectClass(b, a);

        var document = builder.Build();

        Assert.Equal(new[] { root, b }, document.ObjectClasses);
        Assert.Equal("B.A.Leaf", leaf.QualifiedName);
        Assert.Equal("FOM7002", Assert.Single(document.Diagnostics).Code);
    }

    // ---- documented exceptions -----------------------------------------------------------------

    [Fact]
    public void AnUndefinedStandardIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>("standard", () => new FomDocumentBuilder((FomStandard)99));

    [Fact]
    public void NullIdentificationOrTimeIsRejected() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);

        Assert.Throws<ArgumentNullException>("value", () => builder.Identification = null!);
        Assert.Throws<ArgumentNullException>("value", () => builder.Time = null!);
    }

    public static TheoryData<string, Action<FomDocumentBuilder>> NullAdds => new() {
        { "objectClass", builder => builder.AddObjectClass(null!) },
        { "interactionClass", builder => builder.AddInteractionClass(null!) },
        { "dataType", builder => builder.AddDataType(null!) },
        { "dimension", builder => builder.AddDimension(null!) },
        { "routingSpace", builder => builder.AddRoutingSpace(null!) },
        { "transportation", builder => builder.AddTransportation(null!) },
        { "synchronization", builder => builder.AddSynchronization(null!) },
        { "updateRate", builder => builder.AddUpdateRate(null!) },
        { "value", builder => builder.AddSwitch(null!) },
        { "tag", builder => builder.AddTag(null!) },
        { "note", builder => builder.AddNote(null!) },
        { "diagnostic", builder => builder.AddDiagnostic(null!) },
    };

    [Theory]
    [MemberData(nameof(NullAdds))]
    public void ANullArgumentIsRejected(string parameter, Action<FomDocumentBuilder> add) =>
        Assert.Throws<ArgumentNullException>(parameter, () => add(new FomDocumentBuilder(FomStandard.Ieee1516_2010)));

    [Fact]
    public void ANodeAddedTwiceToTheSameBuilderIsRejected() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var vessel = new FomObjectClass("Vessel");
        var dimension = new FomDimension("BerthZone");
        builder.AddObjectClass(vessel);
        builder.AddDimension(dimension);

        Assert.Throws<ArgumentException>("objectClass", () => builder.AddObjectClass(vessel));
        Assert.Throws<ArgumentException>("dimension", () => builder.AddDimension(dimension));
    }

    [Fact]
    public void ANodeAddedToAnotherBuilderIsRejected() {
        var request = new FomInteractionClass("BerthRequest");
        var note = new FomNote("N1");
        var first = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        first.AddInteractionClass(request);
        first.AddNote(note);
        var second = new FomDocumentBuilder(FomStandard.Ieee1516_2010);

        Assert.Throws<ArgumentException>("interactionClass", () => second.AddInteractionClass(request));
        Assert.Throws<ArgumentException>("note", () => second.AddNote(note));
    }

    [Fact]
    public void ANodeOfALoadedDocumentIsRejected() {
        var loaded = FomLoader.Load(TestFiles.Path("Loader", "harbour-base.xml")).Document;
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);

        Assert.Throws<ArgumentException>("objectClass", () => builder.AddObjectClass(loaded.ObjectClasses[0]));
        Assert.Throws<ArgumentException>("dataType", () => builder.AddDataType(loaded.DataTypes.AllDataTypes()[0]));
    }

    [Fact]
    public void ACatalogueDataTypeIsRejected() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);

        Assert.Throws<ArgumentException>("dataType", () => builder.AddDataType(StandardDataTypes.Mim.AllDataTypes()[0]));
        Assert.Throws<ArgumentException>("dataType", () => builder.AddDataType(StandardDataTypes.Hla13Primitives.AllDataTypes()[0]));
    }

    [Fact]
    public void ARejectedAddLeavesTheBuilderUnchanged() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var vessel = new FomObjectClass("Vessel");
        builder.AddObjectClass(vessel);
        Assert.Throws<ArgumentException>(() => builder.AddObjectClass(vessel));

        var document = builder.Build();

        Assert.Equal(new[] { vessel }, document.ObjectClasses);
    }

    [Fact]
    public void ANamedParentThatWasNeverAddedThrowsAtBuild() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        builder.AddObjectClass(new FomObjectClass("Vessel"), root);

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains("'HLAobjectRoot'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'Vessel'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANamedInteractionParentThatWasNeverAddedThrowsAtBuild() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddInteractionClass(new FomInteractionClass("BerthRequest"), new FomInteractionClass("HLAinteractionRoot"));

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void AParentFromAnotherDocumentThrowsAtBuild() {
        var loaded = FomLoader.Load(TestFiles.Path("Loader", "harbour-base.xml")).Document;
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddObjectClass(new FomObjectClass("Vessel"), loaded.ObjectClasses[0]);

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void AfterAMissingParentFailureTheBuilderStaysUsable() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var root = new FomObjectClass("HLAobjectRoot");
        var vessel = new FomObjectClass("Vessel");
        builder.AddObjectClass(vessel, root);
        Assert.Throws<InvalidOperationException>(() => builder.Build());
        builder.AddObjectClass(root);

        var document = builder.Build();

        Assert.Equal("HLAobjectRoot.Vessel", vessel.QualifiedName);
        Assert.Equal(new[] { root, vessel }, document.AllObjectClasses());
    }

    public static TheoryData<string, Action<FomDocumentBuilder>> CallsAfterBuild => new() {
        { "Build", builder => builder.Build() },
        { "AddObjectClass", builder => builder.AddObjectClass(new FomObjectClass("Late")) },
        { "AddInteractionClass", builder => builder.AddInteractionClass(new FomInteractionClass("Late")) },
        { "AddDataType", builder => builder.AddDataType(new SimpleDataType("Late", null, null, null, null)) },
        { "AddDimension", builder => builder.AddDimension(new FomDimension("Late")) },
        { "AddRoutingSpace", builder => builder.AddRoutingSpace(new FomRoutingSpace("Late")) },
        { "AddTransportation", builder => builder.AddTransportation(new FomTransportation("Late")) },
        { "AddSynchronization", builder => builder.AddSynchronization(new FomSynchronization("Late")) },
        { "AddUpdateRate", builder => builder.AddUpdateRate(new FomUpdateRate("Late")) },
        { "AddSwitch", builder => builder.AddSwitch(new FomSwitch("Late")) },
        { "AddTag", builder => builder.AddTag(new FomTag("Late")) },
        { "AddNote", builder => builder.AddNote(new FomNote("Late")) },
        { "AddDiagnostic", builder => builder.AddDiagnostic(new FomDiagnostic(DiagnosticSeverity.Info, FomDiagnosticCategory.Content, "late")) },
        { "SourcePath", builder => builder.SourcePath = "late.xml" },
        { "SourceNamespace", builder => builder.SourceNamespace = "urn:late" },
        { "Identification", builder => builder.Identification = new ModelIdentificationBuilder().Build() },
        { "Time", builder => builder.Time = new FomTime() },
    };

    [Theory]
    [MemberData(nameof(CallsAfterBuild))]
    public void AnyCallAfterBuildThrows(string call, Action<FomDocumentBuilder> act) {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        var document = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() => act(builder));

        Assert.False(string.IsNullOrEmpty(error.Message), call);
        Assert.True(document.IsEmpty);
    }

    [Fact]
    public void AnAddAfterBuildThrowsBeforeItLooksAtTheArgument() =>
        Assert.Throws<InvalidOperationException>(() => {
            var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
            builder.Build();
            builder.AddTag(null!);
        });

    [Fact]
    public void AClassRejectedAfterBuildIsStillFreeForAnotherBuilder() {
        var built = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        built.Build();
        var vessel = new FomObjectClass("Vessel");
        Assert.Throws<InvalidOperationException>(() => built.AddObjectClass(vessel));
        var other = new FomDocumentBuilder(FomStandard.Ieee1516_2010);

        other.AddObjectClass(vessel);

        Assert.Equal(new[] { vessel }, other.Build().ObjectClasses);
    }
}
