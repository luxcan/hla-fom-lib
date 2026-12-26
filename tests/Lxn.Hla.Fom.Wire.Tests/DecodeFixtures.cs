using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Hand-built datatypes and byte fixtures for the decoder, and a decode helper that checks what
/// every decode must hold: Validate reports the same findings, and every node lies inside the range.
/// </summary>
internal static class DecodeFixtures {
    /// <summary>The Spatial sample's world location, in metres.</summary>
    public const double X = -2500000.0;

    public const double Y = 1234.5;

    public const double Z = 5500000.0;

    /// <summary>
    /// The decoder datatypes, new instances each call: the RPR spatial types (see
    /// <see cref="RprFixtures"/>) and:
    /// <list type="bullet">
    /// <item><c>Movement</c>: a variant with an octet discriminant and payload at 8: Moored carries <c>MooredAt</c> (a float64 and
    /// an octet, 9 octets), Towed and Sailing share <c>UnderWay</c> (two float64 and a float32, 20 octets), and
    /// HLAother, for Unknown, Adrift and values not in the FOM, carries no data.</item>
    /// <item><c>Padded</c>: an octet, then an int32 at 4 after three octets of padding.</item>
    /// <item><c>Pair</c>, <c>Pairs</c>: an int32 and an octet (5 octets, boundary 4); two of them, stride 8.</item>
    /// <item><c>Samples</c>, <c>FewSamples</c>: counted arrays of float64, Dynamic and <c>[1..3]</c> (element 0 at 8).</item>
    /// <item><c>Shorts</c>: a counted array of int16 (no padding after the count).</item>
    /// <item><c>Tokens</c>: a counted array of HLAtoken, whose elements take no octets.</item>
    /// <item><c>Lengthless</c>, <c>TokenRun</c>: RPRlengthlessArrays of int16 and of HLAtoken with a Dynamic cardinality.</item>
    /// <item><c>Mode</c>, <c>Setting</c>: a 1-octet discriminant and a variant with payload at 8: Off carries no data,
    /// Level an int16, Rate a float64.</item>
    /// <item><c>Coded</c>: a variant with an int16 discriminant: 1 carries an int16, HLAother a float32.</item>
    /// <item><c>Broken</c>: an octet, a field of an undefined datatype, then an octet.</item>
    /// <item><c>Tagged</c>: a string, then an int32.</item>
    /// <item><c>HullText</c>: eleven HLAASCIIchar.</item>
    /// <item><c>Little</c>: an HLAinteger32LE and an HLAfloat64LE.</item>
    /// <item><c>MaxOctets</c>, <c>TooManyOctets</c>: fixed arrays of 1,048,576 and 1,048,577 octets; the second
    /// holds one item more than a walk visits, so it is unresolved.</item>
    /// <item><c>SettingThenOctet</c>, <c>SamplesThenOctet</c>: a Setting or a Samples field, then an octet at 8 or later.</item>
    /// <item><c>OctetThenSetting</c>: an octet, then a Setting at 8 as the last field.</item>
    /// <item><c>TwoSettings</c>: a fixed array of two Settings, stride 16.</item>
    /// </list>
    /// </summary>
    public static FomDataType[] Types() => RprFixtures.SpatialTypes().Concat(new FomDataType[] {
        Enumerated("MovementKind", "HLAoctet", "Unknown=0", "Moored=1", "Towed=2", "Adrift=3", "Sailing=4"),
        Record("MooredAt", "Depth:HLAfloat64BE", "Berth:HLAoctet"),
        Record("UnderWay", "Easting:HLAfloat64BE", "Northing:HLAfloat64BE", "Speed:HLAfloat32BE"),
        Variant("Movement", "Kind", "MovementKind", "AtRest=Moored:MooredAt", "Moving=Towed, Sailing:UnderWay", "Rest=HLAother:"),
        Record("Padded", "A:HLAoctet", "B:HLAinteger32BE"),
        Record("Pair", "Number:HLAinteger32BE", "Flag:HLAoctet"),
        ArrayType("Pairs", "Pair", "2", "HLAfixedArray"),
        ArrayType("Samples", "HLAfloat64BE", "Dynamic", "HLAvariableArray"),
        ArrayType("FewSamples", "HLAfloat64BE", "[1..3]", "HLAvariableArray"),
        ArrayType("Shorts", "HLAinteger16BE", "Dynamic", "HLAvariableArray"),
        ArrayType("Tokens", "HLAtoken", "Dynamic", "HLAvariableArray"),
        ArrayType("Lengthless", "HLAinteger16BE", "Dynamic", "RPRlengthlessArray"),
        ArrayType("TokenRun", "HLAtoken", "Dynamic", "RPRlengthlessArray"),
        Enumerated("Mode", "HLAoctet", "Off=0", "Level=1", "Rate=2", "Spare=3"),
        Variant("Setting", "Mode", "Mode", "Off=Off:", "Level=Level:HLAinteger16BE", "Rate=Rate:HLAfloat64BE"),
        Variant("Coded", "Tag", "HLAinteger16BE", "Short=1:HLAinteger16BE", "Rest=HLAother:HLAfloat32BE"),
        Record("Broken", "A:HLAoctet", "B:Missing", "C:HLAoctet"),
        Record("Tagged", "Name:HLAASCIIstring", "Code:HLAinteger32BE"),
        ArrayType("HullText", "HLAASCIIchar", "11", "HLAfixedArray"),
        Record("Little", "A:HLAinteger32LE", "B:HLAfloat64LE"),
        ArrayType("MaxOctets", "HLAoctet", "1048576", "HLAfixedArray"),
        ArrayType("TooManyOctets", "HLAoctet", "1048577", "HLAfixedArray"),
        Record("SettingThenOctet", "S:Setting", "Tail:HLAoctet"),
        Record("SamplesThenOctet", "Arr:Samples", "Tail:HLAoctet"),
        Record("OctetThenSetting", "Head:HLAoctet", "S:Setting"),
        ArrayType("TwoSettings", "Setting", "2", "HLAfixedArray"),
    }).ToArray();

    /// <summary>The wire model of an IEEE 1516-2010 document holding <see cref="Types"/>.</summary>
    public static WireModel DecodeModel() => Ieee1516(Types());

    /// <summary>
    /// An HLA 1.3 document whose class <c>Ship</c> has <c>Parts</c> (<c>0+</c>) and <c>Crew</c>
    /// (<c>1+</c>) of an 8-octet complex type (unsigned long Kind, float Value), <c>Names</c>, a
    /// <c>0+</c> array of HLAASCIIstring (elements of variable size), <c>Labels</c>, the same with
    /// cardinality <c>[1..2]</c>, <c>Callsign</c>, a <c>0+</c> array of char, <c>Alive</c>, a
    /// boolean, <c>Flag</c>, whose datatype is NA, and <c>Ghost</c>, which has no datatype.
    /// </summary>
    public static FomDocument Hla13Ship() => ShipDocument(
        FomStandard.Hla13,
        new[] {
            Attribute("Parts", "PartRecord", "0+"),
            Attribute("Crew", "PartRecord", "1+"),
            Attribute("Names", "HLAASCIIstring", "0+"),
            Attribute("Labels", "HLAASCIIstring", "[1..2]"),
            Attribute("Callsign", "char", "0+"),
            Attribute("Alive", "boolean"),
            Attribute("Flag", "NA"),
            Attribute("Ghost", null),
        },
        ComplexType("PartRecord", Component("Kind", "unsigned long", null), Component("Value", "float", null)));

    /// <summary>
    /// A 60-octet SpatialVariantStruct value with DRM_FPW chosen, built by hand from the
    /// layout rules: the discriminant 2, seven octets of padding, then SpatialFPStruct (52 octets, three of
    /// them the padding after IsFrozen).
    /// </summary>
    public static OctetWriter SpatialSample() => new OctetWriter()
        .Octet(2)
        .Zeros(7)
        .Float64(X).Float64(Y).Float64(Z)
        .Int32(0)
        .Float32(0.5f).Float32(-1.25f).Float32(3.0f)
        .Float32(10.0f).Float32(-2.5f).Float32(0.25f);

    /// <summary>
    /// Decodes the whole array and checks the invariants every decode holds: Validate adds the same
    /// findings and agrees on errors, every node lies inside the range, each child inside its parent,
    /// and findings rise with offset.
    /// </summary>
    public static WireDecodeResult Decode(this WireType type, byte[] octets, string? rootName = null) {
        var result = WireDecoder.Decode(type, octets, 0, octets.Length, rootName);

        var validated = new List<WireFinding>();
        var valid = WireDecoder.Validate(type, octets, 0, octets.Length, rootName, validated);
        Assert.Equal(result.Findings.Select(finding => finding.ToString()), validated.Select(finding => finding.ToString()));
        Assert.Equal(!result.HasErrors, valid);
        Assert.InRange(result.ConsumedLength, 0, octets.Length);
        var offsets = result.Findings.Select(finding => finding.Offset!.Value).ToList();
        Assert.Equal(offsets.OrderBy(offset => offset), offsets);
        AssertInside(result.Value, 0, octets.Length);
        return result;
    }

    /// <summary>The only finding, which must be of <paramref name="kind"/>.</summary>
    public static WireFinding Single(this WireDecodeResult result, WireFindingKind kind) {
        var finding = Assert.Single(result.Findings);
        Assert.Equal(kind, finding.Kind);
        return finding;
    }

    /// <summary>The value at <paramref name="path"/>, which must exist.</summary>
    public static WireValue Find(this WireValue value, string path) {
        Assert.True(value.TryFind(path, out var found), $"'{path}' should be found.");
        return found!;
    }

    /// <summary>The value at <paramref name="path"/> as a double, which it must have.</summary>
    public static double Number(this WireValue value, string path) {
        Assert.True(value.Find(path).TryGetDouble(out var number), $"'{path}' should read as a number.");
        return number;
    }

    /// <summary>Asserts the finding's location and display texts.</summary>
    public static void AssertAt(this WireFinding finding, int offset, int length, string fieldPath) {
        Assert.Equal(offset, finding.Offset);
        Assert.Equal(length, finding.Length);
        Assert.Equal(fieldPath, finding.FieldPath);
        Assert.False(string.IsNullOrEmpty(finding.Message));
    }

    /// <summary>The last leaf of the tree, depth first: after a stop, the opaque node reaching the end.</summary>
    public static WireValue LastLeaf(this WireValue value) =>
        value.Children.Count == 0 ? value : value.Children[value.Children.Count - 1].LastLeaf();

    /// <summary>The model's only member type of the Ship attribute <paramref name="attributeName"/>.</summary>
    public static WireType ShipMember(this WireModel model, FomDocument document, string attributeName) =>
        model.MemberType(document.AttributeOf("Ship", attributeName));

    private static void AssertInside(WireValue value, int start, int end) {
        Assert.InRange(value.Offset, start, end);
        Assert.InRange(value.Offset + value.Length, value.Offset, end);
        Assert.Equal(value.Length, value.GetBytes().Length);
        foreach (var child in value.Children) {
            AssertInside(child, value.Offset, value.Offset + value.Length);
        }
    }
}
