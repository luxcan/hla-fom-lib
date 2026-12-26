using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Merging;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Parsing;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// HLA 1.3 parsing details: backslash escapes in quoted strings, the line and column the reader gives
/// each expression, superclass pointers given by name instead of ID, and the measurement columns of an
/// OMT <c>ComplexComponent</c>.
/// </summary>
/// <remarks>The files under <c>TestData/Hla13Parsing</c> describe a small invented harbour.</remarks>
public sealed class Hla13ParsingTests {
    private const string Folder = "Hla13Parsing";

    // ------------------------------------------------------------------ escapes

    [Fact]
    public void SExpressionReader_EscapedQuote_StaysInsideTheString() {
        var document = SExpressionReader.ParseText(@"(Description ""say \""hello\"" (twice)"")");

        Assert.Empty(document.Problems);
        var expression = Assert.Single(document.Expressions);
        Assert.Equal(@"say ""hello"" (twice)", Assert.Single(expression.Atoms));
    }

    [Fact]
    public void SExpressionReader_EscapedBackslash_BecomesOneBackslash() {
        var document = SExpressionReader.ParseText(@"(Path ""logs\\daily"" ""ends\\"")");

        Assert.Empty(document.Problems);
        Assert.Equal(new[] { @"logs\daily", @"ends\" }, Assert.Single(document.Expressions).Atoms);
    }

    [Fact]
    public void SExpressionReader_OtherBackslashSequences_AreKeptAsWritten() {
        var document = SExpressionReader.ParseText(@"(Text ""a\tb\nc\d"")");

        Assert.Empty(document.Problems);
        Assert.Equal(@"a\tb\nc\d", Assert.Single(Assert.Single(document.Expressions).Atoms));
    }

    [Fact]
    public void SExpressionReader_BackslashesOutsideQuotes_AreOrdinaryAtomCharacters() {
        var document = SExpressionReader.ParseText(@"(Path logs\\daily a\""b)");

        var expression = Assert.Single(document.Expressions);

        // A bare atom ends at a quote, so a\"b is the atom a\ followed by the string "b)".
        Assert.Equal(@"logs\\daily", expression.Atom(0));
        Assert.Equal(@"a\", expression.Atom(1));
    }

    [Fact]
    public void SExpressionReader_BackslashQuoteWithNoLaterQuoteOnTheLine_ClosesTheString() {
        var document = SExpressionReader.ParseText(@"(Text ""open \"")");

        Assert.Empty(document.Problems);
        Assert.Equal(@"open \", Assert.Single(Assert.Single(document.Expressions).Atoms));
    }

    [Fact]
    public void SExpressionReader_LoneBackslashAtEndOfFile_IsKept() {
        var document = SExpressionReader.ParseText("(Text \"open \\");

        Assert.Contains(document.Problems, p => p.Message.IndexOf("Unterminated", StringComparison.Ordinal) >= 0);
        Assert.Equal("open \\", Assert.Single(Assert.Single(document.Expressions).Atoms));
    }

    [Fact]
    public void ParseFile_OmtWithEscapes_ReadsAsAWholeAndUnescapesValues() {
        var omt = FomFileParser.ParseFile(TestFiles.Path(Folder, "escapes.omt"));

        Assert.DoesNotContain(omt.Diagnostics, d => d.Severity != DiagnosticSeverity.Info);
        Assert.Equal(@"Checks ""quoted"" text and logs\daily folders", omt.Identification.Purpose);

        var vessel = Assert.Single(omt.ObjectClasses);
        Assert.Equal(@"Known on the quay as the ""(big) one""; \t and \n stay as written", vessel.Semantics);
        Assert.Equal(@"Ends with a backslash \", Assert.Single(vessel.Attributes).Semantics);
        Assert.Equal("Vessel.Tug", Assert.Single(vessel.Children).QualifiedName);
    }

    [Fact]
    public void ParseFile_OmtInRecoveryMode_HonoursEscapedQuotes() {
        var omt = FomFileParser.ParseFile(TestFiles.Path(Folder, "escapes-recovery.omt"));

        Assert.Contains(omt.Diagnostics, d => d.Message.IndexOf("could not be read as a whole", StringComparison.Ordinal) >= 0);

        // The escaped quote in Purpose does not open a string, so the broken clause is named correctly.
        Assert.Contains(omt.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Warning
            && d.Message.IndexOf("'(Name …)' is missing its closing quote", StringComparison.Ordinal) >= 0);
        Assert.DoesNotContain(omt.Diagnostics, d => d.Message.IndexOf("'(Purpose …)'", StringComparison.Ordinal) >= 0);
        Assert.DoesNotContain(omt.Diagnostics, d => d.Message.IndexOf("'(VersionNumber …)'", StringComparison.Ordinal) >= 0);

        Assert.Equal(@"Uses one "" mark", omt.Identification.Purpose);
        Assert.Equal(@"v1\", omt.Identification.Version);

        // A value ending in one unescaped backslash, as a tool that never escaped would write a path,
        // still closes at its quote in recovery mode.
        Assert.Equal(@"C:\logs\", omt.Identification.ApplicationDomain);
        Assert.DoesNotContain(omt.Diagnostics, d => d.Message.IndexOf("'(ApplicationDomain …)'", StringComparison.Ordinal) >= 0);
        Assert.Equal("HarbourEscapesBroken", omt.Identification.Name);

        // The ')' inside the escaped quotes does not end the class block.
        var vessel = Assert.Single(omt.ObjectClasses);
        Assert.Equal(@"A ""hull)"" in quotes", vessel.Semantics);
        Assert.Equal("Vessel.Tug", Assert.Single(vessel.Children).QualifiedName);
    }

    [Fact]
    public void FedParser_QuotedNameWithEscapes_IsUnescaped() {
        const string fed = """
            (FED
              (Federation "Harbour \"North\" Ops")
              (FEDversion v1.3)
              (objects
                (class ObjectRoot
                  (attribute privilegeToDelete reliable timestamp)
                  (class Vessel
                    (attribute Callsign reliable receive))))
              (interactions
                (class InteractionRoot reliable timestamp)))
            """;

        var document = new FedParser().Parse(new StringReader(fed));

        Assert.False(document.HasErrors, Describe(document.Diagnostics));
        Assert.Equal(@"Harbour ""North"" Ops", document.Identification.Name);
        Assert.Contains(document.AllObjectClasses(), c => c.QualifiedName == "ObjectRoot.Vessel");
    }

    // ------------------------------------------------------- parents given by name

    [Fact]
    public void ParseFile_SuperClassGivenByQuotedOrBareName_ResolvesWithAWarning() {
        var omt = ParseParentNames();

        var tug = FindClass(omt, "Vessel.Tug");
        Assert.Same(FindClass(omt, "Vessel"), tug.Parent);
        Assert.Equal("Vessel.Tug.Pilot", FindClass(omt, "Vessel.Tug.Pilot").QualifiedName);

        AssertWarning(omt, "Tug", "expects a numeric ID");
        AssertWarning(omt, "Pilot", "expects a numeric ID");
    }

    [Fact]
    public void ParseFile_SuperInteractionGivenByName_ResolvesWithAWarning() {
        var omt = ParseParentNames();

        var harbourEvent = Assert.Single(omt.InteractionClasses);
        Assert.Equal("HarbourEvent", harbourEvent.QualifiedName);
        Assert.Equal(
            new[] { "HarbourEvent.Arrival", "HarbourEvent.Departure" },
            harbourEvent.Children.Select(c => c.QualifiedName));

        AssertWarning(omt, "Arrival", "expects a numeric ID");
        Assert.DoesNotContain(omt.Diagnostics, d =>
            d.Message.IndexOf("'Departure'", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void ParseFile_SuperClassNamingNoClass_IsRootedWithAWarning() {
        var omt = ParseParentNames();

        Assert.Null(FindClass(omt, "Barge").Parent);
        AssertWarning(omt, "Barge", "(SuperClass Raft)");
        AssertWarning(omt, "Barge", "neither an ID nor the name");
    }

    [Fact]
    public void ParseFile_SuperClassNamesMatchExactly_SoADifferentCaseIsNotAMatch() {
        var omt = ParseParentNames();

        Assert.Null(FindClass(omt, "Dredger").Parent);
        AssertWarning(omt, "Dredger", "(SuperClass vessel)");
    }

    [Fact]
    public void ParseFile_SuperClassNamingItself_IsRootedWithAWarning() {
        var omt = ParseParentNames();

        Assert.Null(FindClass(omt, "Ferry").Parent);
        AssertWarning(omt, "Ferry", "its own");
    }

    [Fact]
    public void ParseFile_CycleThroughANameAndAnId_IsBroken() {
        var omt = ParseParentNames();

        // Skiff -> (ID 8) Dinghy -> (name) Skiff: the cycle is broken at Skiff, as for ID-only cycles.
        var skiff = FindClass(omt, "Skiff");
        Assert.Null(skiff.Parent);
        Assert.Equal("Skiff.Dinghy", Assert.Single(skiff.Children).QualifiedName);
        AssertWarning(omt, "Skiff", "cycle");
    }

    [Fact]
    public void Parse_DuplicateClassNames_ResolveANamedParentToTheFirst() {
        const string text = """
            (DIF HLA-OMT v1.3 (TYPE Single))
            (ObjectModel
              (Name "HarbourTwins")
              (Class (ID 1) (Name "Vessel") (PSCapabilities PS))
              (Class (ID 2) (Name "Vessel") (PSCapabilities S))
              (Class (ID 3) (Name "Tug") (PSCapabilities PS) (SuperClass "Vessel")))
            """;

        var omt = new OmtDifParser().Parse(new StringReader(text));

        var first = omt.ObjectClasses[0];
        Assert.Equal("PublishSubscribe", first.Sharing);
        Assert.Equal("Tug", Assert.Single(first.Children).Name);
        Assert.Empty(omt.ObjectClasses[1].Children);
        AssertWarning(omt, "Tug", "expects a numeric ID");
    }

    // ---------------------------------------------------------- record field columns

    [Fact]
    public void ParseFile_ComplexComponent_KeepsTheMeasurementColumnsAsFields() {
        var tension = ParseRecord().Fields[0];

        Assert.Equal("Tension", tension.Name);
        Assert.Equal("float", tension.DataType);
        Assert.Equal("3", tension.CardinalityText);
        Assert.Equal("kN", tension.Units);
        Assert.Equal("0.5", tension.Resolution);
        Assert.Equal("1", tension.Accuracy);
        Assert.Equal("when the line is taut", tension.AccuracyCondition);
        Assert.Equal("Load on the line at each of three gauges", tension.Semantics);
    }

    [Fact]
    public void ParseFile_ComplexComponentWithoutADescription_HasNoSemantics() {
        var bollard = ParseRecord().Fields[1];

        Assert.Equal("1", bollard.CardinalityText);
        Assert.Equal("N/A", bollard.Units);
        Assert.Null(bollard.Resolution);
        Assert.Null(bollard.Accuracy);
        Assert.Null(bollard.AccuracyCondition);
        Assert.Null(bollard.Semantics);
    }

    [Fact]
    public void ParseFile_ComplexComponentWithoutColumns_LeavesThemNull() {
        var colour = ParseRecord().Fields[2];

        Assert.Null(colour.CardinalityText);
        Assert.Null(colour.Units);
        Assert.Null(colour.Resolution);
        Assert.Null(colour.Accuracy);
        Assert.Null(colour.AccuracyCondition);
        Assert.Equal("Paint colour of the line", colour.Semantics);
    }

    [Fact]
    public void Hla13Merge_CopiesTheRecordFieldColumns() {
        var fed = FomFileParser.ParseFile(TestFiles.Path("Hla13Merge", "harbour.fed"));
        var omt = FomFileParser.ParseFile(TestFiles.Path(Folder, "records.omt"));

        var merged = Hla13FomMerger.Merge(fed, omt);

        var source = Assert.Single(omt.DataTypes.FixedRecordDataTypes).Fields[0];
        var copy = Assert.Single(merged.DataTypes.FixedRecordDataTypes).Fields[0];
        Assert.NotSame(source, copy);
        Assert.Equal("3", copy.CardinalityText);
        Assert.Equal("kN", copy.Units);
        Assert.Equal("0.5", copy.Resolution);
        Assert.Equal("1", copy.Accuracy);
        Assert.Equal("when the line is taut", copy.AccuracyCondition);
        Assert.Equal("Load on the line at each of three gauges", copy.Semantics);
    }

    // ------------------------------------------- unescaped trailing backslashes

    [Fact]
    public void SExpressionReader_EscapedQuoteMidString_StillEscapes() {
        var document = SExpressionReader.ParseText(@"(Text ""a \""b\"" c"")");

        Assert.Empty(document.Problems);
        Assert.Equal(@"a ""b"" c", Assert.Single(Assert.Single(document.Expressions).Atoms));
    }

    [Fact]
    public void SExpressionReader_PathEndingInASingleBackslash_ClosesAtItsQuote() {
        const string text = "(Path \"logs\\daily\\\")\n(Note \"kept\")";

        var document = SExpressionReader.ParseText(text);

        Assert.Empty(document.Problems);
        Assert.Equal(2, document.Expressions.Count);
        Assert.Equal(@"logs\daily\", Assert.Single(document.Expressions[0].Atoms));
        Assert.Equal("kept", Assert.Single(document.Expressions[1].Atoms));
    }

    [Fact]
    public void Parse_OmtValueEndingInASingleBackslash_ReadsAsAWhole() {
        const string text = """
            (DIF HLA-OMT v1.3 (TYPE Single))
            (ObjectModel
              (Name "HarbourPaths")
              (Class (ID 1) (Name "Vessel") (PSCapabilities PS)
                (Description "Logs under quay\daily\"))
              (Class (ID 2) (Name "Tug") (PSCapabilities PS) (SuperClass 1)))
            """;

        var omt = new OmtDifParser().Parse(new StringReader(text));

        Assert.DoesNotContain(omt.Diagnostics, d => d.Severity != DiagnosticSeverity.Info);
        var vessel = Assert.Single(omt.ObjectClasses);
        Assert.Equal(@"Logs under quay\daily\", vessel.Semantics);
        Assert.Equal("Vessel.Tug", Assert.Single(vessel.Children).QualifiedName);
    }

    // ------------------------------------------------- entries without an ID or a name

    [Fact]
    public void Parse_ClassWithoutAnIdReachedByName_IsNotReportedAsUninheritable() {
        const string text = """
            (DIF HLA-OMT v1.3 (TYPE Single))
            (ObjectModel
              (Name "HarbourNoIds")
              (Class (Name "Vessel") (PSCapabilities PS))
              (Class (ID 2) (Name "Tug") (PSCapabilities PS) (SuperClass "Vessel"))
              (Class (Name "Buoy") (PSCapabilities PS)))
            """;

        var omt = new OmtDifParser().Parse(new StringReader(text));

        Assert.Equal("Vessel.Tug", FindClass(omt, "Vessel.Tug").QualifiedName);
        Assert.DoesNotContain(omt.Diagnostics, d =>
            d.Message.IndexOf("'Vessel' declares no '(ID", StringComparison.Ordinal) >= 0);
        AssertWarning(omt, "Buoy", "nothing can inherit from it");
    }

    [Fact]
    public void Parse_SuperClassNamingAnUnnamedClassByItsStandInName_IsRooted() {
        const string text = """
            (DIF HLA-OMT v1.3 (TYPE Single))
            (ObjectModel
              (Name "HarbourUnnamed")
              (Class (ID 7) (PSCapabilities PS))
              (Class (ID 8) (Name "Tug") (PSCapabilities PS) (SuperClass Class7))
              (Interaction (ID 1) (ISRType IS))
              (Interaction (ID 2) (Name "Arrival") (ISRType IS) (SuperInteraction Interaction1)))
            """;

        var omt = new OmtDifParser().Parse(new StringReader(text));

        Assert.Null(FindClass(omt, "Tug").Parent);
        AssertWarning(omt, "Tug", "neither an ID nor the name");
        Assert.Contains(omt.InteractionClasses, c => c.QualifiedName == "Arrival");
        AssertWarning(omt, "Arrival", "neither an ID nor the name");
    }

    // ---------------------------------------------------------------- lines and columns

    [Fact]
    public void SExpressionReader_ParseTextOfAPiece_GivesItsFirstTokenTheFirstLineAndColumn() {
        var document = SExpressionReader.ParseText("(Class (ID 1)) Tail", firstLine: 5, firstColumn: 9);

        Assert.Empty(document.Problems);
        Assert.Equal(new[] { (5, 9), (5, 24) }, Positions(document));
        Assert.Equal((5, 16), (document.Expressions[0].Children[0].Line, document.Expressions[0].Children[0].Column));
    }

    [Fact]
    public void SExpressionReader_EachKindOfLineBreak_AdvancesOneLineAndRestartsTheColumn() {
        var document = SExpressionReader.ParseText("(a)\n (b)\r\n  (c)\r   d", firstLine: 10, firstColumn: 7);

        Assert.Empty(document.Problems);
        Assert.Equal(new[] { (10, 7), (11, 2), (12, 3), (13, 4) }, Positions(document));
    }

    [Fact]
    public void SExpressionReader_LineBreaksInsideAQuotedString_AreCountedForWhatFollows() {
        var document = SExpressionReader.ParseText("\"first\nsecond\" (a)\r\n  \"x\r\ny\" (b)\r\"p\rq\" (c)", firstLine: 4, firstColumn: 3);

        Assert.Empty(document.Problems);
        Assert.Equal(new[] { (4, 3), (5, 9), (6, 3), (7, 4), (8, 1), (9, 4) }, Positions(document));
        Assert.Equal("first\nsecond", document.Expressions[0].Atoms[0]);
        Assert.Equal("x\ny", document.Expressions[2].Atoms[0]);
    }

    [Fact]
    public void SExpressionReader_ProblemsInAPiece_ArePlacedInTheLargerText() {
        var document = SExpressionReader.ParseText(") (a)\r\n  (b", firstLine: 2, firstColumn: 5);

        Assert.Equal(new[] { (2, 5), (3, 3) }, document.Problems.Select(p => (p.Line, p.Column)));
    }

    [Fact]
    public void SExpressionReader_ParseTextWithoutAPlace_StartsAtLineOneColumnOne() {
        var document = SExpressionReader.ParseText("  (a)\n(b)");

        Assert.Equal(new[] { (1, 3), (2, 1) }, Positions(document));
    }

    // ---------------------------------------------------- auto-sequenced enumerators

    [Fact]
    public void Parse_AutoSequenceWithAStartValue_NumbersTheEnumeratorsFromIt() {
        var enumerated = ParseEnumeration("(AutoSequence Yes) (StartValue 1)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Slack))", "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { "1", "2", "3" }, enumerated.Enumerators.Select(e => e.Values));
        Assert.Equal(new long[] { 1, 2, 3 }, enumerated.Enumerators.SelectMany(e => e.NumericValues));
        Assert.All(enumerated.Enumerators, e => Assert.True(e.HasComputedValues));
    }

    [Fact]
    public void Parse_AutoSequenceWithoutAStartValue_StartsAtZero() {
        var enumerated = ParseEnumeration("(AutoSequence Yes)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { "0", "1" }, enumerated.Enumerators.Select(e => e.Values));
    }

    [Fact]
    public void Parse_AutoSequenceWithAnExplicitRepresentation_KeepsItAndLeavesTheOthersUnset() {
        var enumerated = ParseEnumeration(
            "(AutoSequence \"Yes\") (StartValue \"10\")",
            "(Enumeration (Enumerator Ebb))",
            "(Enumeration (Enumerator Slack) (Representation 99))",
            "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { null, "99", null }, enumerated.Enumerators.Select(e => e.Values));
        Assert.All(enumerated.Enumerators, e => Assert.False(e.HasComputedValues));
    }

    [Fact]
    public void Parse_EnumeratorsWithoutAutoSequence_HaveNoComputedValues() {
        var enumerated = ParseEnumeration("", "(Enumeration (Enumerator Ebb) (Representation 4))", "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { "4", null }, enumerated.Enumerators.Select(e => e.Values));
        Assert.All(enumerated.Enumerators, e => Assert.False(e.HasComputedValues));
    }

    /// <summary>Merges copy enumerators, so the flag has to travel with the copy.</summary>
    [Fact]
    public void CloneEnumerated_KeepsHasComputedValues() {
        var enumerated = ParseEnumeration("(AutoSequence Yes)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood) (Representation 7))");

        var clone = Lxn.Hla.Fom.Merging.FomCloner.CloneEnumerated(enumerated);

        Assert.Equal(enumerated.Enumerators.Select(e => e.HasComputedValues), clone.Enumerators.Select(e => e.HasComputedValues));
    }

    [Fact]
    public void EnumeratorValueConstructor_SetsHasComputedValues() {
        Assert.False(new EnumeratorValue("Ebb", "0").HasComputedValues);
        Assert.True(new EnumeratorValue("Ebb", "0", hasComputedValues: true).HasComputedValues);
    }

    /// <summary>Numbering by position would give Flood the 2 that Slack states, and numbering on from Slack is as much a guess.</summary>
    [Fact]
    public void Parse_AutoSequenceWithARepresentationThatAPositionWouldRepeat_GivesNoValueTwice() {
        var enumerated = ParseEnumeration(
            "(AutoSequence Yes) (StartValue 0)",
            "(Enumeration (Enumerator Ebb))",
            "(Enumeration (Enumerator Slack) (Representation \"2\"))",
            "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { null, "2", null }, enumerated.Enumerators.Select(e => e.Values));
        Assert.Equal(new long[] { 2 }, enumerated.Enumerators.SelectMany(e => e.NumericValues));
    }

    [Fact]
    public void Parse_AutoSequenceInAnyCaseWithANegativeStart_CountsUpFromIt() {
        var enumerated = ParseEnumeration("(AutoSequence yes) (StartValue -2)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood))");

        Assert.Equal(new long[] { -2, -1 }, enumerated.Enumerators.SelectMany(e => e.NumericValues));
    }

    [Fact]
    public void Parse_AutoSequenceSkippingAnEnumerationWithoutAName_GivesItNoPlace() {
        var omt = ParseEnumerationDocument("(AutoSequence Yes) (StartValue 5)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Representation 7))", "(Enumeration (Enumerator Flood))");

        var enumerated = Assert.Single(omt.DataTypes.EnumeratedDataTypes);
        Assert.Equal(new string?[] { "5", "6" }, enumerated.Enumerators.Select(e => e.Values));
        AssertWarning(omt, "TideEnum16", "declares no enumerator");
    }

    [Theory]
    [InlineData("(AutoSequence No) (StartValue 1)")]
    [InlineData("(StartValue 1)")]
    [InlineData("")]
    public void Parse_WithoutAutoSequenceYes_LeavesMissingValuesUnset(string clauses) {
        var enumerated = ParseEnumeration(clauses, "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood) (Representation 4))");

        Assert.Equal(new string?[] { null, "4" }, enumerated.Enumerators.Select(e => e.Values));
        Assert.Empty(enumerated.Enumerators[0].NumericValues);
    }

    [Theory]
    [InlineData("(AutoSequence Yes) (StartValue first)")]
    [InlineData("(AutoSequence Yes) (StartValue 1.5)")]
    [InlineData("(AutoSequence Yes) (StartValue 99999999999999999999)")]
    public void Parse_AutoSequenceWithAnUnreadableStartValue_LeavesMissingValuesUnset(string clauses) {
        var enumerated = ParseEnumeration(clauses, "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood) (Representation 4))");

        Assert.Equal(new string?[] { null, "4" }, enumerated.Enumerators.Select(e => e.Values));
    }

    [Fact]
    public void Parse_AutoSequencePastTheLargestInteger_LeavesTheValuesThatDoNotFitUnset() {
        var enumerated = ParseEnumeration("(AutoSequence Yes) (StartValue 9223372036854775807)", "(Enumeration (Enumerator Ebb))", "(Enumeration (Enumerator Flood))");

        Assert.Equal(new string?[] { "9223372036854775807", null }, enumerated.Enumerators.Select(e => e.Values));
    }

    [Fact]
    public void Parse_AutoSequence_StillSummarisesTheClausesInTheSemantics() {
        var enumerated = ParseEnumeration("(AutoSequence Yes) (StartValue 1)", "(Enumeration (Enumerator Ebb))");

        Assert.Equal("Tide states (AutoSequence=Yes; StartValue=1)", enumerated.Semantics);
    }

    // ------------------------------------------------------------------- detection

    /// <summary>
    /// The escaped quote does not close the string, as in parsing, so the string ends where the
    /// parser ends it and the <c>;</c> line after it is a comment whose FED marker does not count.
    /// </summary>
    [Fact]
    public void DetectStandardFromContent_EscapedQuoteBeforeAComment_KeepsTheCommentOut() {
        const string head = "(objects (class Barge (attribute \"Draught 7\\\" max\" reliable receive)))\n"
            + "; was (FEDversion v1.3)\n";

        Assert.Equal(FomStandard.Unknown, FomFileParser.DetectStandardFromContent(head));
    }

    // ------------------------------------------------------------------- helpers

    private static FomDocument ParseParentNames() =>
        FomFileParser.ParseFile(TestFiles.Path(Folder, "parent-names.omt"));

    private static FixedRecordDataType ParseRecord() {
        var omt = FomFileParser.ParseFile(TestFiles.Path(Folder, "records.omt"));
        Assert.False(omt.HasErrors, Describe(omt.Diagnostics));

        var record = Assert.Single(omt.DataTypes.FixedRecordDataTypes);
        Assert.Equal(new[] { "Tension", "Bollard", "Colour" }, record.Fields.Select(f => f.Name));
        return record;
    }

    /// <summary>
    /// Parses and seals (as the loader does, so the typed companions are read) an OMT with one
    /// enumeration, <c>TideEnum16</c>, carrying the given clauses and enumerations.
    /// </summary>
    private static FomDocument ParseEnumerationDocument(string clauses, params string[] enumerations) {
        var text = "(DIF HLA-OMT v1.3 (TYPE Single))\n"
            + "(ObjectModel (Name \"HarbourTides\")\n"
            + $"  (EnumeratedDataType (Name TideEnum16) (Description \"Tide states\") {clauses}\n"
            + "    " + string.Join("\n    ", enumerations) + ")\n"
            + "  (Class (ID 1) (Name \"Buoy\") (PSCapabilities PS)))";

        var document = new OmtDifParser().Parse(new StringReader(text));
        document.Seal();
        return document;
    }

    private static EnumeratedDataType ParseEnumeration(string clauses, params string[] enumerations) =>
        Assert.Single(ParseEnumerationDocument(clauses, enumerations).DataTypes.EnumeratedDataTypes);

    /// <summary>Where each top-level expression starts, in source order.</summary>
    private static IEnumerable<(int Line, int Column)> Positions(SExpressionDocument document) =>
        document.Expressions.Select(e => (e.Line, e.Column));

    private static FomObjectClass FindClass(FomDocument document, string qualifiedName) =>
        Assert.Single(document.AllObjectClasses(), c => c.QualifiedName == qualifiedName);

    private static void AssertWarning(FomDocument document, string name, string fragment) =>
        Assert.Contains(document.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Warning
            && d.Message.IndexOf($"'{name}'", StringComparison.Ordinal) >= 0
            && d.Message.IndexOf(fragment, StringComparison.Ordinal) >= 0);

    private static string Describe(IEnumerable<FomDiagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(d => d.ToString()));
}
