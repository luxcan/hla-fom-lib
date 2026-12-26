using System.Collections.Generic;
using Lxn.Hla.Fom.Wire.Internal;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

public class NameComparisonTests {
    [Theory]
    [InlineData("Spatial.WorldLocation.X", "spatial.worldlocation.x")]
    [InlineData("HLAfloat64BE", "HLAFLOAT64BE")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void AreEqual_SameNameIgnoringCase_IsTrue(string? left, string? right) {
        Assert.True(NameComparison.AreEqual(left, right));
    }

    [Theory]
    [InlineData("HLAfloat64BE", "HLAfloat64LE")]
    [InlineData("Spatial", " Spatial")]
    [InlineData("Spatial", null)]
    [InlineData(null, "Spatial")]
    public void AreEqual_DifferentNames_IsFalse(string? left, string? right) {
        Assert.False(NameComparison.AreEqual(left, right));
    }

    [Fact]
    public void AreEqual_DottedAndDotlessI_AreDifferentWhateverTheCulture() {
        Assert.False(NameComparison.AreEqual("\u0130", "i"));
        Assert.False(NameComparison.AreEqual("\u0131", "I"));
    }

    [Fact]
    public void Comparer_KeysDifferingOnlyInCase_FindTheSameEntry() {
        var counts = new Dictionary<string, int>(NameComparison.Comparer) { ["Foo[2].Bar"] = 3 };

        Assert.True(counts.TryGetValue("FOO[2].bar", out var count));
        Assert.Equal(3, count);
        Assert.False(counts.ContainsKey("Foo[2] .Bar"));
    }

    [Theory]
    [InlineData("HLAfixedRecord")]
    [InlineData("hlafixedrecord")]
    [InlineData("  HLAfixedRecord\t")]
    [InlineData("\r\nHLAFIXEDRECORD ")]
    public void IsKeyword_KeywordIgnoringCaseAndSurroundingSpace_IsTrue(string text) {
        Assert.True(NameComparison.IsKeyword(text, "HLAfixedRecord"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("HLAfixed Record")]
    [InlineData("HLAfixedRecords")]
    [InlineData("HLAvariantRecord")]
    public void IsKeyword_OtherText_IsFalse(string? text) {
        Assert.False(NameComparison.IsKeyword(text, "HLAfixedRecord"));
    }
}
