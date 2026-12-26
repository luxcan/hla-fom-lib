using System.Collections.Generic;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Hand-built datatypes for field paths, choices and sizes, with assertions shared by the path and
/// size tests.
/// </summary>
internal static class PathFixtures {
    /// <summary>
    /// The path datatypes, new instances each call:
    /// <list type="bullet">
    /// <item><c>Signal</c>: a 1-octet discriminant, payload at 4; Horn and LongHorn carry an
    /// int16, Lamp a float32, None nothing; Bell is claimed by no alternative and there is no HLAother.</item>
    /// <item><c>Tagged</c>: a variant whose HLAother alternative carries an int32.</item>
    /// <item><c>Coded</c>: a variant with an int16 discriminant, payload at 8; values 1 and 2 carry an int16,
    /// 3 a float64, and HLAother nothing.</item>
    /// <item><c>Holders</c>: three records, each holding a Signal variant named Bar.</item>
    /// <item><c>Grid</c>: three rows of four int16.</item>
    /// <item><c>Samples</c>, <c>FewSamples</c>: counted arrays of float64, Dynamic and <c>[0..4]</c>.</item>
    /// <item><c>Batches</c>: a counted array of Samples, whose elements have no fixed size.</item>
    /// <item><c>Message</c>: a string, then an int32 whose offset depends on the string.</item>
    /// <item><c>Tuned</c>: a Signal variant, then an octet whose offset depends on the alternative.</item>
    /// <item><c>Blob</c>: a variant whose one payload is a Samples array.</item>
    /// <item><c>Nested</c>: a variant whose alternative claiming Horn and LongHorn carries a
    /// Signal variant at 4 (its payload at 8), and None nothing.</item>
    /// <item><c>Listing</c>: a variant whose alternative claiming Horn and LongHorn carries a
    /// Samples array at 8.</item>
    /// <item><c>Broken</c>: an octet, a field of an undefined datatype, then an octet after it.</item>
    /// <item><c>Wrapper</c>: a Broken record, then an octet after it.</item>
    /// <item><c>BrokenList</c>: three elements of an undefined datatype.</item>
    /// </list>
    /// </summary>
    public static FomDataType[] Types() => new FomDataType[] {
        Enumerated("SignalKind", "HLAoctet", "None=0", "Horn=1", "LongHorn=2", "Lamp=3", "Bell=4"),
        Variant("Signal", "Kind", "SignalKind", "Sound=Horn, LongHorn:HLAinteger16BE", "Light=Lamp:HLAfloat32BE", "Off=None:"),
        Enumerated("Mode", "HLAoctet", "A=1", "B=2"),
        Variant("Tagged", "Mode", "Mode", "Short=A:HLAinteger16BE", "Rest=HLAother:HLAinteger32BE"),
        Variant("Coded", "Tag", "HLAinteger16BE", "Short=1, 2:HLAinteger16BE", "Long=3:HLAfloat64BE", "Rest=HLAother:"),
        Record("Holder", "Bar:Signal"),
        ArrayType("Holders", "Holder", "3", "HLAfixedArray"),
        ArrayType("Row", "HLAinteger16BE", "4", "HLAfixedArray"),
        ArrayType("Grid", "Row", "3", "HLAfixedArray"),
        ArrayType("Samples", "HLAfloat64BE", "Dynamic", "HLAvariableArray"),
        ArrayType("FewSamples", "HLAfloat64BE", "[0..4]", "HLAvariableArray"),
        ArrayType("Batches", "Samples", "Dynamic", "HLAvariableArray"),
        Record("Message", "Text:HLAASCIIstring", "Code:HLAinteger32BE"),
        Record("Tuned", "Mode:Signal", "After:HLAoctet"),
        Variant("Blob", "Kind", "SignalKind", "Data=Horn:Samples"),
        Variant("Nested", "Kind", "SignalKind", "Inner=Horn, LongHorn:Signal", "Off=None:"),
        Variant("Listing", "Kind", "SignalKind", "Data=Horn, LongHorn:Samples"),
        Record("Broken", "A:HLAoctet", "B:Missing", "C:HLAoctet"),
        Record("Wrapper", "Inner:Broken", "After:HLAoctet"),
        ArrayType("BrokenList", "Missing", "3", "HLAfixedArray"),
    };

    /// <summary>
    /// <c>Mooring</c>, a variant whose Rope carries a float32 at 4 and whose Chain is of an undefined datatype;
    /// <c>Moorings</c>, a lengthless array of them; <c>Berth</c>, one then an octet; <c>Quay</c>, two then an octet.
    /// </summary>
    public static FomDataType[] MooringTypes() => new FomDataType[] {
        Enumerated("MooringKind", "HLAoctet", "Rope=1", "Chain=2"),
        Variant("Mooring", "Kind", "MooringKind", "Soft=Rope:HLAfloat32BE", "Hard=Chain:Missing"),
        ArrayType("Moorings", "Mooring", "Dynamic", "RPRlengthlessArray"),
        ArrayType("TwoMoorings", "Mooring", "2", "HLAfixedArray"),
        Record("Berth", "Line:Mooring", "After:HLAoctet"),
        Record("Quay", "List:TwoMoorings", "After:HLAoctet"),
    };

    /// <summary>The wire model of an IEEE 1516-2010 document holding <see cref="Types"/>.</summary>
    public static WireModel PathModel() => Ieee1516(Types());

    /// <summary>
    /// An HLA 1.3 document whose class <c>Ship</c> has <c>Parts</c>, a <c>0+</c> array of an 8-octet
    /// complex type (unsigned long Kind, float Value), and <c>Flag</c>, whose datatype is NA.
    /// </summary>
    public static FomDocument Hla13Ship() => ShipDocument(
        FomStandard.Hla13,
        new[] { Attribute("Parts", "PartRecord", "0+"), Attribute("Flag", "NA") },
        ComplexType("PartRecord", Component("Kind", "unsigned long", null), Component("Value", "float", null)));

    /// <summary>Choices holding one alternative per entry, each written <c>"path=Enumerator"</c>.</summary>
    public static WireChoices Choose(params string[] entries) {
        var alternatives = new List<KeyValuePair<string, string>>();
        foreach (var entry in entries) {
            var equals = entry.IndexOf('=');
            alternatives.Add(new KeyValuePair<string, string>(entry.Substring(0, equals), entry.Substring(equals + 1)));
        }

        return WireChoices.FromAlternatives(alternatives);
    }

    /// <summary>The location of <paramref name="path"/>, which must resolve.</summary>
    public static WireFieldLocation Resolve(this WireType type, string? rootName, string path, WireChoices? choices = null) {
        Assert.True(type.TryResolvePath(rootName, path, choices, out var location, out var error), error?.ToString());
        Assert.Null(error);
        return location!;
    }

    /// <summary>The path finding for <paramref name="path"/>, which must fail with <paramref name="kind"/>.</summary>
    public static WireFinding ResolveFails(this WireType type, string? rootName, string path, WireChoices? choices, WireFindingKind kind) {
        Assert.False(type.TryResolvePath(rootName, path, choices, out var location, out var error), $"'{path}' should not resolve.");
        Assert.Null(location);
        return AssertPathFinding(error, kind);
    }

    /// <summary>The encoded size, which must be known.</summary>
    public static int EncodedSize(this WireType type, string? rootName, WireChoices? choices) {
        Assert.True(type.TryGetEncodedSize(rootName, choices, out var size, out var error), error?.ToString());
        Assert.Null(error);
        return size;
    }

    /// <summary>The size finding, which must be of <paramref name="kind"/>.</summary>
    public static WireFinding EncodedSizeFails(this WireType type, string? rootName, WireChoices? choices, WireFindingKind kind) {
        Assert.False(type.TryGetEncodedSize(rootName, choices, out var size, out var error), "The size should not be known.");
        Assert.Equal(0, size);
        return AssertPathFinding(error, kind);
    }

    /// <summary>A WIRE4xxx finding: an Error of <paramref name="kind"/>, with no offset or length.</summary>
    private static WireFinding AssertPathFinding(WireFinding? error, WireFindingKind kind) {
        Assert.NotNull(error);
        Assert.Equal(kind, error!.Kind);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Null(error.Offset);
        Assert.Null(error.Length);
        Assert.False(string.IsNullOrEmpty(error.Message));
        return error;
    }
}
