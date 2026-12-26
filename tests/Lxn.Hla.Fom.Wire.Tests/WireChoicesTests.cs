using System;
using System.Collections.Generic;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>WireChoices: lookups ignoring case, immutability, value equality, the canonical text and argument checks.</summary>
public class WireChoicesTests {
    [Fact]
    public void Empty_HoldsNothing() {
        Assert.False(WireChoices.Empty.TryGetAlternative("Spatial", out var name));
        Assert.Null(name);
        Assert.False(WireChoices.Empty.TryGetCount("Spatial", out var count));
        Assert.Equal(0, count);
        Assert.Equal("", WireChoices.Empty.ToString());
    }

    [Fact]
    public void FromAlternatives_TakesADictionaryAndLooksUpIgnoringCase() {
        IDictionary<string, string> variants = new Dictionary<string, string> { ["Spatial"] = "DRM_FPW", ["Foo[2].Bar"] = "Up" };

        var choices = WireChoices.FromAlternatives(variants);

        Assert.True(choices.TryGetAlternative("SPATIAL", out var spatial));
        Assert.Equal("DRM_FPW", spatial);
        Assert.True(choices.TryGetAlternative("foo[2].bar", out var bar));
        Assert.Equal("Up", bar);
        Assert.False(choices.TryGetCount("Spatial", out _));
    }

    [Fact]
    public void FromAlternatives_ALaterDuplicateKeyReplacesTheEarlierOneSpellingIncluded() {
        var choices = WireChoices.FromAlternatives(new[] {
            new KeyValuePair<string, string>("spatial", "Static"),
            new KeyValuePair<string, string>("Spatial", "DRM_FPW"),
        });

        Assert.True(choices.TryGetAlternative("spatial", out var name));
        Assert.Equal("DRM_FPW", name);
        Assert.Equal("SPATIAL=DRM_FPW", choices.ToString());
    }

    [Fact]
    public void With_ReturnsACopyAndLeavesTheOriginalUnchanged() {
        var original = WireChoices.Empty.WithAlternative("Spatial", "Static");

        var changed = original.WithAlternative("SPATIAL", "DRM_FPW").WithCount("Parts", 3);

        Assert.True(original.TryGetAlternative("Spatial", out var before));
        Assert.Equal("Static", before);
        Assert.False(original.TryGetCount("Parts", out _));
        Assert.True(changed.TryGetAlternative("Spatial", out var after));
        Assert.Equal("DRM_FPW", after);
        Assert.True(changed.TryGetCount("parts", out var count));
        Assert.Equal(3, count);
        Assert.False(WireChoices.Empty.TryGetAlternative("Spatial", out _));
    }

    [Fact]
    public void WithCount_ZeroIsACount() {
        Assert.True(WireChoices.Empty.WithCount("Parts", 0).TryGetCount("Parts", out var count));
        Assert.Equal(0, count);
    }

    [Fact]
    public void Equals_IgnoresKeyCaseAndOrderButNotEnumeratorCase() {
        var first = WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW").WithCount("Parts", 3);
        var second = WireChoices.Empty.WithCount("PARTS", 3).WithAlternative("spatial", "DRM_FPW");

        Assert.True(first.Equals(second));
        Assert.True(first.Equals((object)second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.False(first.Equals(WireChoices.Empty.WithAlternative("Spatial", "drm_fpw").WithCount("Parts", 3)));
        Assert.False(first.Equals(WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW").WithCount("Parts", 4)));
        Assert.False(first.Equals(WireChoices.Empty.WithAlternative("Spatial", "DRM_FPW")));
        Assert.False(first.Equals(null));
        Assert.False(first.Equals("Spatial=DRM_FPW;Parts#3"));
        Assert.True(WireChoices.Empty.Equals(WireChoices.FromAlternatives(new Dictionary<string, string>())));
    }

    [Fact]
    public void Equals_AnAlternativeIsNotACountForTheSamePath() {
        var alternative = WireChoices.Empty.WithAlternative("X", "1");
        var count = WireChoices.Empty.WithCount("X", 1);

        Assert.False(alternative.Equals(count));
    }

    [Fact]
    public void ToString_IsSortedByKeyIgnoringCaseWhateverTheOrderOfAdding() {
        var first = WireChoices.Empty
            .WithCount("VectoringNozzleSystemData", 2)
            .WithAlternative("Spatial", "DRM_FPW")
            .WithAlternative("foo[2].Bar", "Up");
        var second = WireChoices.Empty
            .WithAlternative("foo[2].Bar", "Up")
            .WithAlternative("Spatial", "DRM_FPW")
            .WithCount("VectoringNozzleSystemData", 2);

        Assert.Equal("FOO[2].BAR=Up;SPATIAL=DRM_FPW;VECTORINGNOZZLESYSTEMDATA#2", first.ToString());
        Assert.Equal(first.ToString(), second.ToString());
    }

    [Fact]
    public void ToString_EqualChoicesSpeltDifferently_GiveTheSameText() {
        var first = WireChoices.Empty.WithAlternative("a.B", "X").WithCount("Arr", 2);
        var second = WireChoices.Empty.WithCount("ARR", 2).WithAlternative("A.b", "X");

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal("A.B=X;ARR#2", first.ToString());
        Assert.Equal(first.ToString(), second.ToString());
    }

    [Fact]
    public void ToString_EscapesItsSeparators_SoDifferentChoicesNeverGiveTheSameText() {
        var one = WireChoices.Empty.WithAlternative("A", "B;C=D");
        var two = WireChoices.Empty.WithAlternative("A", "B").WithAlternative("C", "D");

        Assert.Equal("A=B\\;C\\=D", one.ToString());
        Assert.Equal("A=B;C=D", two.ToString());
        Assert.Equal("K\\#1#2;K\\\\=N", WireChoices.Empty.WithCount("k#1", 2).WithAlternative("k\\", "N").ToString());
    }

    [Fact]
    public void ToString_PutsAnAlternativeBeforeACountForTheSamePath() {
        Assert.Equal("X=1;X#1", WireChoices.Empty.WithCount("X", 1).WithAlternative("X", "1").ToString());
    }

    [Fact]
    public void NullArguments_Throw() {
        Assert.Throws<ArgumentNullException>(() => WireChoices.FromAlternatives(null!));
        Assert.Throws<ArgumentNullException>(() => WireChoices.FromAlternatives(new[] { new KeyValuePair<string, string>(null!, "A") }));
        Assert.Throws<ArgumentNullException>(() => WireChoices.FromAlternatives(new[] { new KeyValuePair<string, string>("A", null!) }));
        Assert.Throws<ArgumentNullException>(() => WireChoices.Empty.WithAlternative(null!, "A"));
        Assert.Throws<ArgumentNullException>(() => WireChoices.Empty.WithAlternative("A", null!));
        Assert.Throws<ArgumentNullException>(() => WireChoices.Empty.WithCount(null!, 1));
        Assert.Throws<ArgumentNullException>(() => WireChoices.Empty.TryGetAlternative(null!, out _));
        Assert.Throws<ArgumentNullException>(() => WireChoices.Empty.TryGetCount(null!, out _));
    }

    [Fact]
    public void WithCount_OfANegativeCount_Throws() {
        Assert.Throws<ArgumentOutOfRangeException>(() => WireChoices.Empty.WithCount("Parts", -1));
    }
}
