using System;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireFinding codes, severities and text, and the WireFindingKind values.</summary>
public class WireFindingTests {
    [Fact]
    public void Code_IsWireAndTheKindsValueInFourDigits() {
        var finding = Assert.Single(Ieee1516(Simple("Depth", "Fathoms")).Findings);

        Assert.Equal("WIRE1001", finding.Code);
        Assert.Equal(1001, (int)finding.Kind);
    }

    [Fact]
    public void ToString_NamesTheCodeSeverityTypeAndMessage() {
        var finding = Assert.Single(Ieee1516(Basic("Gauge", "32", null)).Findings);

        Assert.Equal("WIRE1009 Warning Gauge: " + finding.Message, finding.ToString());
    }

    [Fact]
    public void Kinds_AreCodeNumbersInTheDocumentedRanges() {
        var kinds = Enum.GetValues(typeof(WireFindingKind)).Cast<WireFindingKind>().Where(k => k != WireFindingKind.Unspecified);

        Assert.All(kinds, kind => Assert.InRange((int)kind, 1001, 5999));
        Assert.Equal(0, (int)WireFindingKind.Unspecified);
        Assert.Equal(1010, (int)WireFindingKind.NotApplicable);
        Assert.Equal(1011, (int)WireFindingKind.NoTypeInformation);
    }

    [Theory]
    [InlineData(WireFindingKind.UndefinedDataType, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnsupportedEncoding, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.RecursiveType, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnsupportedConstruct, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.InvalidRepresentation, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.InvalidDiscriminant, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.InconsistentDefinition, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.EnumeratorValuesUnknown, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.ByteOrderNotStated, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.NotApplicable, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.NoTypeInformation, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.TooShort, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.TrailingBytes, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.NonZeroPadding, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.CountExceedsRemaining, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.NegativeCount, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.CountOutsideCardinality, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.PartialElement, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.PaddingAbsent, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.UnresolvedType, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.LimitExceeded, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.PayloadSizeMismatch, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.EnumValueNotInFom, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.NoMatchingAlternative, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.InvalidString, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.ByteOrderMarkPresent, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.StringNotTerminated, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.NoAlternativeDefined, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.PathSyntax, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.RootNameMismatch, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnknownField, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.NotIndexable, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.IndexOutOfRange, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.VariantChoiceRequired, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnknownAlternative, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.OffsetDependsOnData, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.CountRequired, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnresolvedPath, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.ValueOutOfRange, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.WrongValueKind, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.UnknownEnumerator, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.TextNotEncodable, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.WrongByteCount, DiagnosticSeverity.Error)]
    [InlineData(WireFindingKind.ValueNotSet, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.TypeNotEncodable, DiagnosticSeverity.Error)]
    public void Severity_IsFixedPerKind(WireFindingKind kind, DiagnosticSeverity severity) {
        Assert.Equal(severity, FindingSeverity.Of(kind));
    }

    [Theory]
    [InlineData(WireFindingKind.NotApplicable, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.NoTypeInformation, DiagnosticSeverity.Info)]
    [InlineData(WireFindingKind.UndefinedDataType, DiagnosticSeverity.Warning)]
    [InlineData(WireFindingKind.UnsupportedConstruct, DiagnosticSeverity.Warning)]
    public void Severity_OfUnresolvedType_IsInfoOnlyForMembersWithNoTypeInformation(WireFindingKind reason, DiagnosticSeverity severity) {
        Assert.Equal(severity, FindingSeverity.OfUnresolved(reason));
    }

    [Fact]
    public void ToString_OfADecodeFinding_NamesTheOffsetLengthAndPath() {
        var model = Ieee1516();
        var finding = Assert.Single(WireDecoder.Decode(model.Type("HLAinteger32BE"), new byte[3], 0, 3, "Depth").Findings);

        Assert.Equal("WIRE2001 Error @0+4 Depth: " + finding.Message, finding.ToString());
        Assert.Equal("HLAinteger32BE", finding.TypeName);
        Assert.Empty(finding.Choices);
    }

    [Fact]
    public void Severity_OfTheUnspecifiedKind_Throws() {
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingSeverity.Of(WireFindingKind.Unspecified));
    }

    [Fact]
    public void ToString_OfAFindingAboutAField_NamesTheField() {
        var finding = Assert.Single(Ieee1516(Record("Pair", "A:HLAoctet", "B:NA")).Findings);

        Assert.Equal("WIRE1004 Error B: " + finding.Message, finding.ToString());
        Assert.Equal("Pair", finding.TypeName);
    }

    [Fact]
    public void WireTypeToString_NamesTheKindAndBoundary() {
        Assert.Equal("HLAfloat64BE (Scalar, boundary 8)", Ieee1516().Type("HLAfloat64BE").ToString());
    }
}
