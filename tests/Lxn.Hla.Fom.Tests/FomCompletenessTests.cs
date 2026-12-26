using System.Linq;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// Whether a FOM stands on its own, judged on the datatypes it reaches for.
/// </summary>
public sealed class FomCompletenessTests {
    [Fact]
    public void ADocumentThatDefinesEverythingItUsesIsComplete() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Moored", DataType = "HarbourFlag" });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "HarbourFlag" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// A module compiled without its base names types nothing defines.
    /// </summary>
    /// <remarks>
    /// This is the shape of an extension module on its own: no datatype table, every type it carries
    /// defined in a module that was not included. The check reports the names, which
    /// is what tells somebody which module to go and add.
    /// </remarks>
    [Fact]
    public void AModuleWithoutItsBaseReportsTheTypesItCannotResolve() {
        var document = Module();
        var vessel = Vessel(document);
        vessel.Attributes.Add(new FomAttribute { Name = "BerthId", DataType = "BerthIdArray" });
        vessel.Attributes.Add(new FomAttribute { Name = "MooringStatus", DataType = "MooringStatusEnum8" });

        var missing = FomCompleteness.Check(document);

        // Used once each, so ordered by name.
        Assert.Equal(new[] { "BerthIdArray", "MooringStatusEnum8" }, missing.Select(m => m.Subject));
        Assert.All(missing, m => Assert.Equal(FomDiagnosticCategory.Completeness, m.Category));
    }

    /// <summary>The most used missing type comes first, so the worst gap heads the list.</summary>
    [Fact]
    public void TheMostUsedMissingTypeComesFirst() {
        var document = Module();
        var vessel = Vessel(document);
        vessel.Attributes.Add(new FomAttribute { Name = "Alpha", DataType = "Zulu" });
        vessel.Attributes.Add(new FomAttribute { Name = "Bravo", DataType = "Yankee" });
        vessel.Attributes.Add(new FomAttribute { Name = "Charlie", DataType = "Yankee" });

        Assert.Equal(new[] { "Yankee", "Zulu" }, FomCompleteness.Check(document).Select(m => m.Subject));
    }

    /// <summary>The report names who reaches for a missing type, not merely that something does.</summary>
    [Fact]
    public void AMissingTypeCarriesTheElementsThatUseIt() {
        var document = Module();
        var vessel = Vessel(document);
        vessel.Attributes.Add(new FomAttribute { Name = "BerthId", DataType = "BerthIdArray" });
        vessel.Attributes.Add(new FomAttribute { Name = "OtherId", DataType = "BerthIdArray" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("BerthIdArray", missing.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.Vessel.BerthId", "HLAobjectRoot.Vessel.OtherId" }, missing.RelatedElements);
        Assert.Equal("Datatype 'BerthIdArray' is used by 2 elements but defined nowhere.", missing.Message);
    }

    /// <summary>
    /// A record field typed by a missing definition counts.
    /// </summary>
    /// <remarks>
    /// A module can define a record whose fields are typed by something only another module defines.
    /// Checking attributes alone would call that document complete while it could not be encoded.
    /// </remarks>
    [Fact]
    public void ARecordFieldReachingForAMissingTypeIsReported() {
        var document = Module();
        var record = new FixedRecordDataType { Name = "QuayPosition" };
        record.Fields.Add(new RecordField { Name = "X", DataType = "QuayMetres" });
        document.DataTypes.FixedRecordDataTypes.Add(record);

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("QuayMetres", missing.Subject);
        Assert.Contains("QuayPosition.X", missing.RelatedElements);
    }

    /// <summary>A base carrying types only its extensions use is not incomplete.</summary>
    [Fact]
    public void DefinitionsNothingUsesAreNotAProblem() {
        var document = Module();
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "NobodyUsesThis" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// HLA 1.3 is exempt, because it has no datatype table to check against.
    /// </summary>
    /// <remarks>
    /// A FED carries no definitions at all, so every type it names would report as missing — a
    /// verdict of "incomplete" that says nothing about whether the FOM is whole. The
    /// definitions of a 1.3 FOM are in its OMT, which a FED may be loaded without.
    /// </remarks>
    [Fact]
    public void AnHla13DocumentIsNotJudgedOnDatatypes() {
        var document = new FomDocument { Standard = FomStandard.Hla13 };
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Moored", DataType = "boolean" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// A FED loaded with its OMT is exempt too, although it has datatype tables.
    /// </summary>
    /// <remarks>
    /// Gating on "does this document have a datatype table" instead of on the standard would
    /// not do: an OMT contributes definitions, so the table is not empty, while the types the
    /// attributes name are the prose the OMT wrote rather than references to those definitions. Every
    /// one of them would report as missing.
    /// </remarks>
    [Fact]
    public void AnHla13PairThatCarriesDatatypesIsStillExempt() {
        var document = new FomDocument { Standard = FomStandard.Hla13 };
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Moored", DataType = "boolean" });

        // What an OMT contributes: definitions whose names are nothing like the prose above.
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "CrewSizeType" });

        Assert.False(document.DataTypes.IsEmpty);
        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>Merging the missing module makes the same document complete.</summary>
    [Fact]
    public void AddingTheMissingModuleClosesTheGap() {
        var module = Module();
        Vessel(module).Attributes.Add(new FomAttribute { Name = "MooringStatus", DataType = "MooringStatusEnum8" });
        Assert.Single(FomCompleteness.Check(module));

        var baseModule = Module();
        baseModule.DataTypes.EnumeratedDataTypes.Add(new EnumeratedDataType { Name = "MooringStatusEnum8" });

        var merged = FomModuleMerger.Merge(new[] { baseModule, module });

        Assert.Empty(FomCompleteness.Check(merged));
    }

    /// <summary>
    /// A type the MIM defines is never missing, because the RTI always loads the MIM.
    /// </summary>
    /// <remarks>
    /// Without this the check condemns almost every real FOM: HLAunicodeString is the normal way to
    /// carry a string, and an author who uses one would be told to go and find a module the RTI was
    /// always going to supply. The check asks the MIM catalogue, so every kind of MIM type counts.
    /// </remarks>
    [Theory]
    [InlineData("HLAunicodeString")]
    [InlineData("HLAinteger32BE")]
    [InlineData("HLAcount")]
    [InlineData("HLAboolean")]
    [InlineData("HLAsynchPointFederate")]
    public void TypesTheMimProvidesAreNotMissing(string mimType) {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "BerthName", DataType = mimType });

        Assert.Empty(FomCompleteness.Check(document));
    }

    // ---- names and case ------------------------------------------------------------------------

    /// <summary>
    /// An <c>HLA</c> prefix alone does not pass: a name the MIM does not define is missing,
    /// whatever it starts with.
    /// </summary>
    [Theory]
    [InlineData("HLAinteger32")]
    [InlineData("HLAfloat32")]
    [InlineData("HLAtimeStamp")]
    public void AnHlaPrefixedNameTheMimDoesNotDefine_IsMissing(string name) {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Value", DataType = name });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal(name, missing.Subject);
    }

    /// <summary>
    /// A MIM type written in another case resolves, by the case rule for datatype lookups.
    /// </summary>
    [Theory]
    [InlineData("hlaUnicodeString")]
    [InlineData("HLAUNICODESTRING")]
    public void AMimTypeInAnotherCase_IsNotMissing(string name) {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "BerthName", DataType = name });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// A document type referenced in another case resolves too: datatype names match ignoring
    /// case.
    /// </summary>
    [Fact]
    public void ADocumentTypeReferencedInAnotherCase_IsNotMissing() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Moored", DataType = "harbourFLAG" });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "HarbourFlag" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// A missing type spelled two ways is one missing type, as the case rule makes it: one warning,
    /// named by the spelling seen first, listing every element in either spelling.
    /// </summary>
    [Fact]
    public void AMissingTypeSpelledInTwoCases_IsOneWarning() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "MooringStatus", DataType = "Foo" });
        Report(document).Parameters.Add(new FomParameter { Name = "MooringStatus", DataType = "foo" });

        var missing = Assert.Single(FomCompleteness.Check(document));

        Assert.Equal("Foo", missing.Subject);
        Assert.Equal(new[] { "HLAobjectRoot.Vessel.MooringStatus", "HLAinteractionRoot.Report.MooringStatus" }, missing.RelatedElements);
    }

    /// <summary>One module defining the type in either case clears both spellings.</summary>
    [Fact]
    public void DefiningAMissingTypeInOneCase_ClearsEverySpelling() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "MooringStatus", DataType = "Foo" });
        Report(document).Parameters.Add(new FomParameter { Name = "MooringStatus", DataType = "foo" });
        document.DataTypes.SimpleDataTypes.Add(new SimpleDataType { Name = "FOO" });

        Assert.Empty(FomCompleteness.Check(document));
    }

    /// <summary>
    /// The HLA 1.3 primitive spellings are not part of what an IEEE 1516 document may leave
    /// undefined: only the document and the MIM count.
    /// </summary>
    [Fact]
    public void AnHla13PrimitiveSpelling_InAnIeee1516Document_IsMissing() {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Count", DataType = "unsigned long" });

        Assert.Equal("unsigned long", Assert.Single(FomCompleteness.Check(document)).Subject);
    }

    /// <summary>
    /// A placeholder in the dataType field is not a type name.
    /// </summary>
    /// <remarks>
    /// Real FOMs write NA where the field does not apply;
    /// read as a type name, it would report a module called NA as missing.
    /// </remarks>
    [Theory]
    [InlineData("NA")]
    [InlineData("na")]
    [InlineData("N/A")]
    [InlineData("-")]
    [InlineData("--")]
    [InlineData("none")]
    [InlineData("N.A.")]
    public void APlaceholderDatatypeIsNotTreatedAsAMissingType(string placeholder) {
        var document = Module();
        Vessel(document).Attributes.Add(new FomAttribute { Name = "Unused", DataType = placeholder });

        Assert.Empty(FomCompleteness.Check(document));
    }

    // ---- builders ----------------------------------------------------------------------------

    private static FomDocument Module() => new() { Standard = FomStandard.Ieee1516_2010 };

    private static FomObjectClass Vessel(FomDocument document) {
        var root = new FomObjectClass { Name = "HLAobjectRoot", QualifiedName = "HLAobjectRoot" };
        var vessel = new FomObjectClass {
            Name = "Vessel",
            QualifiedName = "HLAobjectRoot.Vessel",
            Parent = root,
        };

        root.Children.Add(vessel);
        document.ObjectClasses.Add(root);
        return vessel;
    }

    private static FomInteractionClass Report(FomDocument document) {
        var root = new FomInteractionClass { Name = "HLAinteractionRoot", QualifiedName = "HLAinteractionRoot" };
        var report = new FomInteractionClass {
            Name = "Report",
            QualifiedName = "HLAinteractionRoot.Report",
            Parent = root,
        };

        root.Children.Add(report);
        document.InteractionClasses.Add(root);
        return report;
    }
}
