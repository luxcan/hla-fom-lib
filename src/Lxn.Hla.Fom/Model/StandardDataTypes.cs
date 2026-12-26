using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// Datatypes a FOM may use without declaring them: the IEEE 1516-2010 standard MIM
/// (<c>HLAstandardMIM</c>) and the HLA 1.3 primitive spellings, each as a sealed
/// <see cref="FomDataTypeTables"/>.
/// </summary>
/// <remarks>
/// <para>
/// Both catalogues are built once and never change, so any number of threads may read them at
/// once. Their lookups ignore case, because a FOM that writes <c>HLAOctet</c> means the standard
/// type; they do not normalise white space (<see cref="FomDocument.TryResolveDataType"/> collapses
/// it before it asks <see cref="Hla13Primitives"/>).
/// </para>
/// <para>
/// Meaning is carried by <see cref="BasicDataType.PrimitiveKind"/>, the sizes, byte orders,
/// representations, enumerator values, element types and encodings; the catalogues copy no
/// semantics or interpretation text from the standard, so those stay null.
/// </para>
/// </remarks>
public static class StandardDataTypes {
    private const string Big = "Big";
    private const string Little = "Little";
    private const string Dynamic = "Dynamic";
    private const string HlaFixedArray = "HLAfixedArray";
    private const string HlaVariableArray = "HLAvariableArray";
    private const string HlaFixedRecord = "HLAfixedRecord";
    private const string HlaInteger32BE = "HLAinteger32BE";
    private const string HlaByte = "HLAbyte";
    private const string HlaHandle = "HLAhandle";
    private const string HlaCount = "HLAcount";
    private const string HlaUnicodeChar = "HLAunicodeChar";
    private const string HlaUnicodeString = "HLAunicodeString";

    /// <summary>
    /// The 53 datatypes of the IEEE 1516-2010 standard MIM, with <see cref="FomDataType.Origin"/>
    /// <see cref="FomDataTypeOrigin.StandardMim"/>: 13 basic representations (each with its
    /// <see cref="BasicDataType.PrimitiveKind"/>), 10 simple types, 9 enumerations
    /// (<c>HLAboolean</c> and the MOM enumerations), 17 arrays (each with its encoding) and 4
    /// fixed records.
    /// </summary>
    public static FomDataTypeTables Mim { get; } = BuildMim();

    /// <summary>
    /// The 19 datatypes the IEEE 1516-2025 standard MIM adds for FOMs to use, with
    /// <see cref="FomDataType.Origin"/> <see cref="FomDataTypeOrigin.StandardMim"/>: 7 basic
    /// representations (the unsigned integers), 10 handle arrays and 2 reference datatypes, read as
    /// simple types over the handle that represents them. Only IEEE 1516-2025 documents resolve them.
    /// </summary>
    /// <remarks>
    /// Not listed: the types that edition adds for its own management object model only, and its changed
    /// definitions of types <see cref="Mim"/> already has.
    /// </remarks>
    internal static FomDataTypeTables Mim2025Additions { get; } = BuildMim2025Additions();

    /// <summary>
    /// The 19 HLA 1.3 primitive spellings (IDL names such as <c>unsigned long</c>) as basic
    /// representations, with <see cref="FomDataType.Origin"/> <see cref="FomDataTypeOrigin.Hla13Primitive"/>
    /// and a <see cref="BasicDataType.PrimitiveKind"/>.
    /// </summary>
    /// <remarks>
    /// Sizes are those of the IDL types HLA 1.3 RTIs were built on: <c>long</c> is 32 bits and
    /// <c>boolean</c> one octet. <c>long double</c>, <c>string</c> and <c>wstring</c> have no size
    /// HLA 1.3 fixes, so their <see cref="BasicDataType.SizeInBits"/> is null. HLA 1.3 states no
    /// byte order, so every <see cref="BasicDataType.Endianness"/> is unspecified.
    /// </remarks>
    public static FomDataTypeTables Hla13Primitives { get; } = BuildHla13Primitives();

    /// <summary>True when <paramref name="dataType"/> says "no datatype here" rather than naming one.</summary>
    /// <param name="dataType">A datatype reference as written in a FOM.</param>
    /// <returns>
    /// True for <c>NA</c> and <c>N/A</c>, ignoring case; false for anything else, null included.
    /// Other placeholders (such as <c>none</c>) are left to the caller's own policy.
    /// </returns>
    public static bool IsNotApplicable(string? dataType) =>
        string.Equals(dataType, "NA", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(dataType, "N/A", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Finds a datatype every federation of <paramref name="standard"/> has without declaring it:
    /// in <see cref="Mim"/>, then, for IEEE 1516-2025, in <see cref="Mim2025Additions"/>.
    /// </summary>
    internal static bool TryGetMimDataType(string name, FomStandard standard, [NotNullWhen(true)] out FomDataType? dataType) =>
        Mim.TryGetDataType(name, out dataType)
        || (standard == FomStandard.Ieee1516_2025 && Mim2025Additions.TryGetDataType(name, out dataType));

    private static FomDataTypeTables BuildMim() {
        var tables = new FomDataTypeTables();

        tables.BasicDataRepresentations.AddRange(new[] {
            Basic("HLAinteger16BE", 16, Big, PrimitiveKind.SignedInteger),
            Basic("HLAinteger16LE", 16, Little, PrimitiveKind.SignedInteger),
            Basic(HlaInteger32BE, 32, Big, PrimitiveKind.SignedInteger),
            Basic("HLAinteger32LE", 32, Little, PrimitiveKind.SignedInteger),
            Basic("HLAinteger64BE", 64, Big, PrimitiveKind.SignedInteger),
            Basic("HLAinteger64LE", 64, Little, PrimitiveKind.SignedInteger),
            Basic("HLAfloat32BE", 32, Big, PrimitiveKind.FloatingPoint),
            Basic("HLAfloat32LE", 32, Little, PrimitiveKind.FloatingPoint),
            Basic("HLAfloat64BE", 64, Big, PrimitiveKind.FloatingPoint),
            Basic("HLAfloat64LE", 64, Little, PrimitiveKind.FloatingPoint),
            Basic("HLAoctetPairBE", 16, Big, PrimitiveKind.Octet),
            Basic("HLAoctetPairLE", 16, Little, PrimitiveKind.Octet),

            // IEEE 1516-2010 MIM: a single octet carries endian Big (checked against HLAstandardMIM.xml).
            Basic("HLAoctet", 8, Big, PrimitiveKind.Octet),
        });

        tables.SimpleDataTypes.AddRange(new[] {
            Simple("HLAASCIIchar", "HLAoctet"),
            Simple(HlaUnicodeChar, "HLAoctetPairBE"),
            Simple(HlaByte, "HLAoctet"),
            Simple(HlaCount, HlaInteger32BE),
            Simple("HLAseconds", HlaInteger32BE),
            Simple("HLAmsec", HlaInteger32BE),
            Simple("HLAnormalizedFederateHandle", HlaInteger32BE),
            Simple("HLAindex", HlaInteger32BE),
            Simple("HLAinteger64Time", "HLAinteger64BE"),
            Simple("HLAfloat64Time", "HLAfloat64BE"),
        });

        tables.EnumeratedDataTypes.AddRange(new[] {
            Enumerated("HLAboolean", Enumerator("HLAfalse", 0), Enumerator("HLAtrue", 1)),
            Enumerated(
                "HLAfederateState",
                Enumerator("ActiveFederate", 1),
                Enumerator("FederateSaveInProgress", 3),
                Enumerator("FederateRestoreInProgress", 5)),
            Enumerated("HLAtimeState", Enumerator("TimeGranted", 0), Enumerator("TimeAdvancing", 1)),
            Enumerated("HLAownership", Enumerator("Unowned", 0), Enumerator("Owned", 1)),
            Enumerated(
                "HLAresignAction",
                Enumerator("DivestOwnership", 1),
                Enumerator("DeleteObjectInstances", 2),
                Enumerator("CancelPendingAcquisitions", 3),
                Enumerator("DeleteObjectInstancesThenDivestOwnership", 4),
                Enumerator("CancelPendingAcquisitionsThenDeleteObjectInstancesThenDivestOwnership", 5),
                Enumerator("NoAction", 6)),
            Enumerated("HLAorderType", Enumerator("Receive", 0), Enumerator("TimeStamp", 1)),
            Enumerated("HLAswitch", Enumerator("Enabled", 1), Enumerator("Disabled", 0)),
            Enumerated(
                "HLAsynchPointStatus",
                Enumerator("NoActivity", 0),
                Enumerator("AttemptingToRegisterSynchPoint", 1),
                Enumerator("MovingToSynchPoint", 2),
                Enumerator("WaitingForRestOfFederation", 3)),
            Enumerated(
                "HLAnormalizedServiceGroup",
                Enumerator("FederationManagement", 0),
                Enumerator("DeclarationManagement", 1),
                Enumerator("ObjectManagement", 2),
                Enumerator("OwnershipManagement", 3),
                Enumerator("TimeManagement", 4),
                Enumerator("DataDistributionManagement", 5),
                Enumerator("SupportServices", 6)),
        });

        tables.ArrayDataTypes.AddRange(new[] {
            ArrayType("HLAASCIIstring", "HLAASCIIchar", Dynamic, HlaVariableArray),
            ArrayType(HlaUnicodeString, HlaUnicodeChar, Dynamic, HlaVariableArray),
            ArrayType("HLAopaqueData", HlaByte, Dynamic, HlaVariableArray),

            // IEEE 1516-2010 MIM: a fixed array of HLAbyte with cardinality 0 (checked against HLAstandardMIM.xml).
            ArrayType("HLAtoken", HlaByte, "0", HlaFixedArray),
            ArrayType(HlaHandle, HlaByte, Dynamic, HlaVariableArray),
            ArrayType("HLAtransportationName", HlaUnicodeChar, Dynamic, HlaVariableArray),
            ArrayType("HLAupdateRateName", HlaUnicodeChar, Dynamic, HlaVariableArray),
            ArrayType("HLAlogicalTime", HlaByte, Dynamic, HlaVariableArray),
            ArrayType("HLAtimeInterval", HlaByte, Dynamic, HlaVariableArray),
            ArrayType("HLAhandleList", HlaHandle, Dynamic, HlaVariableArray),
            ArrayType("HLAinteractionSubList", "HLAinteractionSubscription", Dynamic, HlaVariableArray),
            ArrayType("HLAargumentList", HlaUnicodeString, Dynamic, HlaVariableArray),
            ArrayType("HLAobjectClassBasedCounts", "HLAobjectClassBasedCount", Dynamic, HlaVariableArray),
            ArrayType("HLAinteractionCounts", "HLAinteractionCount", Dynamic, HlaVariableArray),
            ArrayType("HLAsynchPointList", HlaUnicodeString, Dynamic, HlaVariableArray),
            ArrayType("HLAsynchPointFederateList", "HLAsynchPointFederate", Dynamic, HlaVariableArray),
            ArrayType("HLAmoduleDesignatorList", HlaUnicodeString, Dynamic, HlaVariableArray),
        });

        tables.FixedRecordDataTypes.AddRange(new[] {
            Record("HLAinteractionSubscription", Field("HLAinteractionClass", HlaHandle), Field("HLAactive", "HLAboolean")),
            Record("HLAobjectClassBasedCount", Field("HLAobjectClass", HlaHandle), Field("HLAcount", HlaCount)),
            Record("HLAinteractionCount", Field("HLAinteractionClass", HlaHandle), Field("HLAinteractionCount", HlaCount)),
            Record("HLAsynchPointFederate", Field("HLAfederate", HlaHandle), Field("HLAfederateSynchStatus", "HLAsynchPointStatus")),
        });

        return Sealed(tables, FomDataTypeOrigin.StandardMim);
    }

    private static FomDataTypeTables BuildMim2025Additions() {
        const string FederateHandle = "HLAfederateHandle";
        const string ObjectInstanceHandle = "HLAobjectInstanceHandle";

        var tables = new FomDataTypeTables();

        // Checked against HLAstandardMIM-2025.xml, where the single octet carries endian Little.
        tables.BasicDataRepresentations.AddRange(new[] {
            Basic("HLAunsignedInteger16BE", 16, Big, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger32BE", 32, Big, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger64BE", 64, Big, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger8", 8, Little, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger16LE", 16, Little, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger32LE", 32, Little, PrimitiveKind.UnsignedInteger),
            Basic("HLAunsignedInteger64LE", 64, Little, PrimitiveKind.UnsignedInteger),
        });

        tables.SimpleDataTypes.AddRange(new[] {
            Simple("HLAfederateReference", FederateHandle),
            Simple("HLAobjectInstanceReference", ObjectInstanceHandle),
        });

        tables.ArrayDataTypes.AddRange(new[] {
            FederateHandle, "HLAobjectClassHandle", "HLAattributeHandle", ObjectInstanceHandle,
            "HLAinteractionClassHandle", "HLAparameterHandle", "HLAdimensionHandle", "HLAregionHandle",
            "HLAmessageRetractionHandle", "HLAtransportationTypeHandle",
        }.Select(handle => ArrayType(handle, HlaByte, Dynamic, HlaVariableArray)));

        return Sealed(tables, FomDataTypeOrigin.StandardMim);
    }

    private static FomDataTypeTables BuildHla13Primitives() {
        var tables = new FomDataTypeTables();

        tables.BasicDataRepresentations.AddRange(new[] {
            Basic("octet", 8, null, PrimitiveKind.Octet),
            Basic("unsigned char", 8, null, PrimitiveKind.UnsignedInteger),
            Basic("char", 8, null, PrimitiveKind.Character),
            Basic("boolean", 8, null, PrimitiveKind.Boolean),
            Basic("bool", 8, null, PrimitiveKind.Boolean),
            Basic("short", 16, null, PrimitiveKind.SignedInteger),
            Basic("unsigned short", 16, null, PrimitiveKind.UnsignedInteger),
            Basic("long", 32, null, PrimitiveKind.SignedInteger),
            Basic("int", 32, null, PrimitiveKind.SignedInteger),
            Basic("unsigned long", 32, null, PrimitiveKind.UnsignedInteger),
            Basic("unsigned int", 32, null, PrimitiveKind.UnsignedInteger),
            Basic("long long", 64, null, PrimitiveKind.SignedInteger),
            Basic("unsigned long long", 64, null, PrimitiveKind.UnsignedInteger),
            Basic("float", 32, null, PrimitiveKind.FloatingPoint),
            Basic("double", 64, null, PrimitiveKind.FloatingPoint),
            Basic("long double", null, null, PrimitiveKind.FloatingPoint),
            Basic("wchar", 16, null, PrimitiveKind.Character),
            Basic("string", null, null, PrimitiveKind.CharacterString),
            Basic("wstring", null, null, PrimitiveKind.CharacterString),
        });

        return Sealed(tables, FomDataTypeOrigin.Hla13Primitive);
    }

    /// <summary>Marks every datatype in <paramref name="tables"/> with <paramref name="origin"/>, then seals the tables.</summary>
    private static FomDataTypeTables Sealed(FomDataTypeTables tables, FomDataTypeOrigin origin) {
        foreach (var dataType in tables.AllDataTypes()) {
            dataType.Origin = origin;
        }

        tables.Seal();
        return tables;
    }

    private static BasicDataType Basic(string name, int? bits, string? endian, PrimitiveKind kind) => new() {
        Name = name,
        Size = bits?.ToString(CultureInfo.InvariantCulture),
        Endian = endian,
        PrimitiveKind = kind,
    };

    private static SimpleDataType Simple(string name, string representation) => new() {
        Name = name,
        Representation = representation,
    };

    private static EnumeratedDataType Enumerated(string name, params EnumeratorValue[] enumerators) {
        var enumerated = new EnumeratedDataType { Name = name, Representation = HlaInteger32BE };
        enumerated.Enumerators.AddRange(enumerators);
        return enumerated;
    }

    private static EnumeratorValue Enumerator(string name, long value) => new() {
        Name = name,
        Values = value.ToString(CultureInfo.InvariantCulture),
    };

    private static ArrayDataType ArrayType(string name, string elementType, string cardinality, string encoding) => new() {
        Name = name,
        DataType = elementType,
        CardinalityText = cardinality,
        Encoding = encoding,
    };

    private static FixedRecordDataType Record(string name, params RecordField[] fields) {
        var record = new FixedRecordDataType { Name = name, Encoding = HlaFixedRecord };
        record.Fields.AddRange(fields);
        return record;
    }

    private static RecordField Field(string name, string dataType) => new() {
        Name = name,
        DataType = dataType,
    };
}
