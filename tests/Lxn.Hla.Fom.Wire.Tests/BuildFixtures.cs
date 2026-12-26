using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Decoding;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Assertions shared by the builder tests: setters that must succeed or fail, and ToBytes with its findings.</summary>
internal static class BuildFixtures {
    public static WireValueBuilder Set(this WireValueBuilder builder, string path, long value) =>
        Succeeds(builder, builder.TrySet(path, value, out var error), error);

    public static WireValueBuilder Set(this WireValueBuilder builder, string path, double value) =>
        Succeeds(builder, builder.TrySet(path, value, out var error), error);

    public static WireValueBuilder Set(this WireValueBuilder builder, string path, bool value) =>
        Succeeds(builder, builder.TrySet(path, value, out var error), error);

    public static WireValueBuilder Text(this WireValueBuilder builder, string path, string text) =>
        Succeeds(builder, builder.TrySetText(path, text, out var error), error);

    public static WireValueBuilder Enumerator(this WireValueBuilder builder, string path, string enumeratorName) =>
        Succeeds(builder, builder.TrySetEnumerator(path, enumeratorName, out var error), error);

    public static WireValueBuilder Octets(this WireValueBuilder builder, string path, params byte[] bytes) =>
        Succeeds(builder, builder.TrySetBytes(path, bytes, out var error), error);

    public static WireValueBuilder Choose(this WireValueBuilder builder, string variantPath, string enumeratorName) =>
        Succeeds(builder, builder.TryChooseAlternative(variantPath, enumeratorName, out var error), error);

    public static WireValueBuilder Count(this WireValueBuilder builder, string arrayPath, int count) =>
        Succeeds(builder, builder.TrySetCount(arrayPath, count, out var error), error);

    /// <summary>The value's octets, which must come with no findings at all.</summary>
    public static byte[] Clean(this WireValueBuilder builder) {
        var findings = new List<WireFinding>();
        var octets = builder.ToBytes(findings);
        Assert.Empty(findings);
        return octets;
    }

    /// <summary>The value's octets and its findings.</summary>
    public static byte[] Build(this WireValueBuilder builder, out List<WireFinding> findings) {
        findings = new List<WireFinding>();
        return builder.ToBytes(findings);
    }

    /// <summary>
    /// <paramref name="builder"/> writes exactly <paramref name="expected"/> without a finding, and that
    /// decodes whole as <paramref name="type"/> without a finding.
    /// </summary>
    public static void AssertBothWays(this WireType type, WireValueBuilder builder, OctetWriter expected) {
        var octets = expected.ToArray();
        Assert.Equal(octets, builder.Clean());
        var result = type.Decode(octets);
        Assert.Empty(result.Findings);
        Assert.Equal(octets.Length, result.ConsumedLength);
    }

    /// <summary>The paths of the WIRE5006 findings, in order; every finding must be one.</summary>
    public static string[] UnsetPaths(this IEnumerable<WireFinding> findings) {
        var list = findings.ToList();
        Assert.All(list, finding => {
            Assert.Equal(WireFindingKind.ValueNotSet, finding.Kind);
            Assert.Equal(DiagnosticSeverity.Info, finding.Severity);
        });
        return list.Select(finding => finding.FieldPath).ToArray();
    }

    /// <summary>The finding of a failed setter, which must be an Error of <paramref name="kind"/> with no offset.</summary>
    public static WireFinding Fails(bool succeeded, WireFinding? error, WireFindingKind kind) {
        Assert.False(succeeded, "The call should fail.");
        Assert.NotNull(error);
        Assert.Equal(kind, error!.Kind);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Null(error.Offset);
        Assert.False(string.IsNullOrEmpty(error.Message));
        return error;
    }

    /// <summary>Lowercase hex without separators.</summary>
    public static string Hex(byte[] octets) => OctetText.Hex(octets, 0, octets.Length);

    private static WireValueBuilder Succeeds(WireValueBuilder builder, bool succeeded, WireFinding? error) {
        Assert.True(succeeded, error?.ToString());
        Assert.Null(error);
        return builder;
    }
}
