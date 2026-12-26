using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>XML files built to exhaust the reader: very deep nesting, document type definitions and very long lists.</summary>
public sealed class XmlLimitsTests {
    private const int MaxClassDepth = 64;

    private const int MaxElementDepth = 512;

    // ---- nesting -------------------------------------------------------------------------------

    [Theory]
    [InlineData("objects", "objectClass", "Object class")]
    [InlineData("interactions", "interactionClass", "Interaction class")]
    public void ClassesNestedBeyondTheLimit_AreLeftOutWithAWarning(string section, string element, string kind) {
        var xml = Fom(Nested(section, element, depth: 400));

        // A small stack, as an app's worker thread may have: a stack overflow would end the test run.
        var result = OnSmallStack(() => Load(xml));

        var names = section == "objects"
            ? result.Document.AllObjectClasses().Select(c => c.QualifiedName).ToList()
            : result.Document.AllInteractionClasses().Select(c => c.QualifiedName).ToList();
        Assert.Equal(MaxClassDepth, names.Count);
        var warning = Assert.Single(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Assert.Equal(FomDiagnosticCodes.XmlNestingTooDeep, warning.Code);
        Assert.StartsWith($"{kind} '{names[MaxClassDepth - 1]}'", warning.Message, StringComparison.Ordinal);
        Assert.NotNull(warning.Line);
    }

    [Fact]
    public void ClassesNestedToTheLimit_AreAllReadAndMerged() {
        var path = WriteTemp(Fom(Nested("objects", "objectClass", MaxClassDepth) + Nested("interactions", "interactionClass", MaxClassDepth)));
        try {
            var result = OnSmallStack(() => FomLoader.Load(path, path));

            Assert.Equal(MaxClassDepth, result.Document.AllObjectClasses().Count);
            Assert.Equal(MaxClassDepth, result.Document.AllInteractionClasses().Count);
            Assert.DoesNotContain(result.Diagnostics, d => d.Severity != DiagnosticSeverity.Info);
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("keyword")]
    [InlineData("useHistory")]
    [InlineData("reference")]
    public void DeeplyNestedTextInTheIdentification_IsRead(string element) {
        const int Depth = 400;
        var text = Repeat("<b>", Depth) + "Quay" + Repeat("</b>", Depth);

        var identification = OnSmallStack(() =>
            Load(Fom($"<modelIdentification><{element}>{text}</{element}></modelIdentification>"))).Document.Identification;

        var read = identification.Keywords.Concat(identification.UseHistory).Concat(identification.References.Select(r => r.Identification));
        Assert.Equal("Quay", Assert.Single(read));
    }

    /// <summary>1.4 MB and less. Building the whole document would take minutes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ElementsNestedFarBeyondTheLimit_AreRefusedAtOnce(bool closed) {
        const int Depth = 200_000;

        var result = await LoadInTime(Fom(Repeat("<x>", Depth) + (closed ? Repeat("</x>", Depth) : "")));

        var error = Assert.Single(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(FomDiagnosticCodes.MalformedXml, error.Code);
        Assert.Contains("more than 512 levels deep", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, error.Line);
        Assert.True(result.IsEmpty);
    }

    [Theory]
    [InlineData(MaxElementDepth, false)]
    [InlineData(MaxElementDepth + 1, true)]
    public void TheNestingLimit_CountsTheRootElement(int levels, bool isRefused) {
        var result = Load(Fom(Repeat("<x>", levels - 1) + Repeat("</x>", levels - 1)));

        Assert.Equal(isRefused, result.Diagnostics.Any(d => d.Code == FomDiagnosticCodes.MalformedXml));
    }

    // ---- long lists ----------------------------------------------------------------------------

    [Fact]
    public async Task ManySwitchesInAttributes_AreReadInTimeProportionalToTheirNumber() {
        const int Count = 100_000;
        var attributes = string.Concat(Enumerable.Range(0, Count).Select(i => $" a{i}=\"Enabled\""));

        var result = await LoadInTime(Fom($"<switches{attributes} A7notes=\"N1\"/>"));

        Assert.Equal(Count, result.Document.Switches.Count);
        Assert.Equal("N1", Assert.Single(result.Document.Switches, s => s.Notes is not null).Notes);
    }

    [Fact]
    public async Task ManyDimensionsOfOneAttribute_AreReadInTimeProportionalToTheirNumber() {
        const int Count = 300_000;
        var names = string.Join(" ", Enumerable.Range(0, Count).Select(i => "B" + i));

        var result = await LoadInTime(Fom($"<objects><objectClass name=\"Tug\"><attribute name=\"Draught\" dimensions=\"{names} B0\"/></objectClass></objects>"));

        Assert.Equal(Count, Assert.Single(Assert.Single(result.Document.ObjectClasses).Attributes).Dimensions.Count);
    }

    // ---- document type definitions ---------------------------------------------------------------

    [Fact]
    public void AnEntityTheDocumentDeclares_IsExpanded() {
        var result = Load(Fom("<objects><objectClass name=\"&craft;\"/></objects>", "<!ENTITY craft \"Tug\">"));

        Assert.Equal("Tug", Assert.Single(result.Document.ObjectClasses).Name);
    }

    [Fact]
    public void AnExternalEntity_IsNeverOpened() {
        var secret = WriteTemp("Harbour master only");
        try {
            var result = Load(Fom(
                "<modelIdentification><name>Harbour</name><purpose>&outside;</purpose></modelIdentification>",
                $"<!ENTITY outside SYSTEM \"{new Uri(secret).AbsoluteUri}\">"));

            Assert.Equal("Harbour", result.Document.Identification.Name);
            Assert.Null(result.Document.Identification.Purpose);
        } finally {
            File.Delete(secret);
        }
    }

    [Fact]
    public void EntitiesThatExpandWithoutBound_AreRefusedWithAnError() {
        var declarations = new StringBuilder("<!ENTITY e0 \"quayquayquay\">");
        for (var level = 1; level <= 12; level++) {
            declarations.Append("<!ENTITY e" + level + " \"" + Repeat("&e" + (level - 1) + ";", 10) + "\">");
        }

        var result = Load(Fom("<modelIdentification><purpose>&e12;</purpose></modelIdentification>", declarations.ToString()));

        Assert.Equal(FomDiagnosticCodes.MalformedXml, Assert.Single(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error).Code);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void EntitiesThatAddMoreThanTheLimit_AreRefusedWithAnError() {
        var declaration = $"<!ENTITY quay \"{Repeat("q", 60_000)}\">";

        Assert.False(Load(Fom("<modelIdentification><purpose>&quay;</purpose></modelIdentification>", declaration)).HasErrors);
        Assert.True(Load(Fom("<modelIdentification><purpose>&quay;&quay;</purpose></modelIdentification>", declaration)).HasErrors);
    }

    // ---- helpers -------------------------------------------------------------------------------

    private static string Fom(string content, string declarations = "") =>
        $"<!DOCTYPE objectModel [{declarations}]><objectModel xmlns=\"http://standards.ieee.org/IEEE1516-2010\">{content}</objectModel>";

    private static string Nested(string section, string element, int depth) =>
        $"<{section}>{Repeat($"<{element} name=\"A\">", depth)}{Repeat($"</{element}>", depth)}</{section}>";

    private static string Repeat(string text, int count) => new StringBuilder(text.Length * count).Insert(0, text, count).ToString();

    private static FomLoadResult Load(string xml) {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return FomLoader.Load(stream, "harbour.xml");
    }

    /// <summary>Loads within a limit that leaves a slow machine plenty, but not enough for time that grows with the square of the size.</summary>
    private static async Task<FomLoadResult> LoadInTime(string xml) {
        var load = Task.Run(() => Load(xml));

        Assert.True(await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(30))) == load, "The load did not finish in 30 seconds.");
        return await load;
    }

    private static string WriteTemp(string text) {
        var path = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-limits-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, text);
        return path;
    }

    private static FomLoadResult OnSmallStack(Func<FomLoadResult> load) {
        FomLoadResult? result = null;
        var thread = new Thread(() => result = load(), maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();
        return result!;
    }
}
