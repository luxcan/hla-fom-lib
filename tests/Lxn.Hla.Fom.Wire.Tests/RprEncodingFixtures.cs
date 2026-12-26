using System.Linq;
using Lxn.Hla.Fom.Model;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// Made-up datatypes that use the RPR FOM encodings, as an IEEE 1516 document and as an HLA 1.3 one
/// that spells the same types out as complex types. The object ID and padding types keep the names the
/// 1.3 conventions go by; everything else is invented.
/// </summary>
internal static class RprEncodingFixtures {
    /// <summary>
    /// <c>RTIobjectId</c>, <c>RTIobjectIdArray</c> (counted), <c>Tag</c> (8 characters or more),
    /// <c>TowOrder</c> (an ID, then an int32), <c>Blob</c> (counted octets, then padding to 32 bits) and
    /// <c>BlobList</c>, <c>Curve</c> (a float64 and counted int16s, then padding to 64 bits),
    /// <c>Crew</c> (a count, an octet, then a list the count note counts) and <c>CrewList</c> (lengthless),
    /// <c>Motion</c> (a variant with payload at 8, whose <c>Still</c> has no alternative) and
    /// <c>Link</c> (an ID, an int16 and a Motion), and <c>Shape</c> (a variant with a payload size: a point,
    /// a trail of counted int16s, and <c>None</c> with no alternative) in <c>ShapeEntry</c> (an int32, a Shape and an
    /// int16, then padding to 64 bits) and <c>ShapeList</c>.
    /// </summary>
    public static FomDocument Ieee1516Document() {
        var builder = new FomDocumentBuilder(FomStandard.Ieee1516_2010);
        builder.AddDataType(Basic("RPRunsignedInteger16BE", "16", "Big"));
        builder.AddDataType(ArrayType("Octets", "HLAoctet", "Dynamic", "HLAvariableArray"));
        builder.AddDataType(ArrayType("RTIobjectId", "HLAASCIIchar", "Dynamic", "RPRnullTerminatedArray"));
        builder.AddDataType(ArrayType("RTIobjectIdArray", "RTIobjectId", "Dynamic", "HLAvariableArray"));
        builder.AddDataType(ArrayType("Tag", "HLAASCIIchar", "[8..2147483647]", "RPRnullTerminatedArray"));
        builder.AddDataType(Record("TowOrder", "Tug:RTIobjectId", "Lines:HLAinteger32BE"));
        builder.AddDataType(ArrayType("OctetPadding32Array", "HLAoctet", "Dynamic", "RPRpaddingTo32Array"));
        builder.AddDataType(ArrayType("OctetPadding64Array", "HLAoctet", "Dynamic", "RPRpaddingTo64Array"));
        builder.AddDataType(Record("Blob", "Data:Octets", "PaddingTo32:OctetPadding32Array"));
        builder.AddDataType(ArrayType("BlobList", "Blob", "Dynamic", "HLAvariableArray"));
        builder.AddDataType(ArrayType("Shorts", "HLAinteger16BE", "Dynamic", "HLAvariableArray"));
        builder.AddDataType(Record("Curve", "Scale:HLAfloat64BE", "Points:Shorts", "PaddingTo64:OctetPadding64Array"));
        builder.AddDataType(ArrayType("Badges", "HLAinteger32BE", "Dynamic", "RPRlengthlessArray"));
        builder.AddDataType(new FixedRecordDataType("Crew", "HLAfixedRecord", null, fields: new[] {
            Noted("Size", "RPRunsignedInteger16BE", null, null),
            Noted("Deck", "HLAoctet", null, null),
            Noted("Members", "Badges", null, "OtherNote CrewNote"),
        }));
        builder.AddDataType(ArrayType("CrewList", "Crew", "Dynamic", "RPRlengthlessArray"));
        builder.AddDataType(Enumerated("ModeEnum8", "HLAoctet", "Still=0", "Drift=1", "Track=2"));
        builder.AddDataType(Record("TrackData", "X:HLAfloat64BE", "Heading:HLAfloat32BE"));
        builder.AddDataType(Variant("Motion", "Mode", "ModeEnum8", "Drift=Drift:HLAfloat32BE", "Track=Track:TrackData"));
        builder.AddDataType(Record("Link", "Host:RTIobjectId", "Slot:HLAinteger16BE", "Move:Motion"));
        builder.AddDataType(Enumerated("ShapeEnum32", "HLAinteger32BE", "None=0", "Point=1", "Trail=2"));
        builder.AddDataType(Record("PointData", "X:HLAfloat64BE", "Y:HLAfloat64BE"));
        builder.AddDataType(new VariantRecordDataType("Shape", "Type", "ShapeEnum32", "RPRextendedVariantRecord", alternatives: new[] {
            new VariantAlternative("PointPart", "Point", "PointData"),
            new VariantAlternative("TrailPart", "Trail", "Shorts"),
        }));
        builder.AddDataType(Record("ShapeEntry", "Index:HLAinteger32BE", "Form:Shape", "Mark:HLAinteger16BE", "PaddingTo64:OctetPadding64Array"));
        builder.AddDataType(ArrayType("ShapeList", "ShapeEntry", "Dynamic", "HLAvariableArray"));
        builder.AddNote(new FomNote("n1", "OtherNote", semantics: "Not about lengths"));
        builder.AddNote(new FomNote("n2", "CrewNote", semantics: "RPRlengthlessArrayLength=Size"));
        return builder.Build();
    }

    /// <summary>The same types spelt out for HLA 1.3; <c>Link</c> writes the padding after its string.</summary>
    public static FomDocument Hla13Document() {
        var builder = new FomDocumentBuilder(FomStandard.Hla13);
        builder.AddDataType(Counted("Octets", "octet", 0));
        builder.AddDataType(ComplexType("RTIobjectId", Component("RTIobjectId", "string", "1")));
        builder.AddDataType(Counted("RTIobjectIdArray", "RTIobjectId", 0));
        builder.AddDataType(ComplexType("OctetPadding32Array", Component("OctetPadding32Array", "octet", "0+")));
        builder.AddDataType(ComplexType("OctetPadding64Array", Component("OctetPadding64Array", "octet", "0+")));
        builder.AddDataType(ComplexType("Blob", Component("Data", "Octets", "1"), Component("PaddingTo32", "OctetPadding32Array", "1")));
        builder.AddDataType(Counted("BlobList", "Blob", 0));
        builder.AddDataType(Counted("Doubles", "double", 4));
        builder.AddDataType(ComplexType("Badges", Component("Badges", "long", "0+")));
        builder.AddDataType(ComplexType(
            "Crew",
            Component("Size", "unsigned short", "1"),
            Component("Deck", "octet", "1"),
            Component("AutoPadding", "octet", "1"),
            Noted("Members", "Badges", "1", "51, 52")));
        builder.AddDataType(ComplexType("CrewList", Component("CrewList", "Crew", "0+")));
        builder.AddDataType(Enumerated("ModeEnum8", null, "Still=0", "Drift=1", "Track=2"));
        builder.AddDataType(ComplexType("TrackData", Component("X", "double", "1"), Component("Heading", "float", "1")));
        builder.AddDataType(Motion("Motion", "7"));
        builder.AddDataType(ComplexType(
            "Link",
            Component("Host", "RTIobjectId", "1"),
            Component("AutoPaddingTo16", "octet", "0+"),
            Component("Slot", "short", "1"),
            Component("PaddingTo64", "OctetPadding64Array", "1"),
            Component("Move", "Motion", "1")));
        builder.AddDataType(Enumerated("ShapeEnum32", null, "None=0", "Point=1", "Trail=2"));
        builder.AddDataType(Counted("Shorts", "short", 0));
        builder.AddDataType(ComplexType("PointData", Component("X", "double", "1"), Component("Y", "double", "1")));
        builder.AddDataType(ComplexType(
            "Shape",
            Component("Type", "ShapeEnum32", "1"),
            Component("AlternativeLengthInBytes", "unsigned long", "1"),
            Component("PointPart", "PointData", "0-1 (Type = Point)"),
            Component("TrailPart", "Shorts", "0-1 (Type = Trail)")));
        builder.AddDataType(ComplexType(
            "ShapeEntry",
            Component("Index", "long", "1"),
            Component("AutoPadding", "octet", "4"),
            Component("Form", "Shape", "1"),
            Component("Mark", "short", "1"),
            Component("PaddingTo64", "OctetPadding64Array", "1")));
        builder.AddDataType(Counted("ShapeList", "ShapeEntry", 4));
        builder.AddNote(new FomNote("51", "51", "Not about lengths"));
        builder.AddNote(new FomNote("52", "52", " RPRlengthlessArrayLength=Size "));
        return builder.Build();
    }

    /// <summary>A 1.3 variant spelt out: a mode, <paramref name="padding"/> octets, and two conditional fields.</summary>
    public static FixedRecordDataType Motion(string name, string? padding) {
        var fields = new[] {
            Component("Mode", "ModeEnum8", "1"),
            Component("AutoPadding", "octet", padding),
            Component("DriftRate", "float", "0-1 (Mode = Drift)"),
            Component("TrackPart", "TrackData", "0-1 (Mode = Track)"),
        };
        return ComplexType(name, padding is null ? fields.Where(field => field.Name != "AutoPadding").ToArray() : fields);
    }

    /// <summary>A 1.3 list with its own count: <c>NumberOf…</c>, <paramref name="padding"/> octets when above 0, then the elements.</summary>
    public static FixedRecordDataType Counted(string name, string elementType, int padding, string cardinality = "0+") {
        var fields = new[] {
            Component("NumberOf" + elementType, "unsigned long", "1"),
            Component("AutoPadding", "octet", padding.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Component(name, elementType, cardinality),
        };
        return ComplexType(name, padding == 0 ? new[] { fields[0], fields[2] } : fields);
    }

    /// <summary>A record field with a cardinality and note references.</summary>
    public static RecordField Noted(string name, string dataType, string? cardinality, string? notes) =>
        new(name, dataType, cardinality, null, null, null, null, notes: notes);
}
