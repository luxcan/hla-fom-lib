using System;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// What the bits of a scalar mean (docs/wire-design.md, "Resolution", Interpretation), and the
/// HLA 1.3 enumeration width convention. Nothing is guessed from <c>Interpretation</c> text: only
/// the catalogues and Wire's fixed name tables are consulted.
/// </summary>
internal static class ScalarInterpretation {
    /// <summary>The basic types of RPR 2.0 (GRIM 6.8.4), whose names say they are unsigned (convention "Interpretation by name").</summary>
    private static readonly string[] UnsignedBasicNames = {
        "RPRunsignedInteger8BE", "RPRunsignedInteger16BE", "RPRunsignedInteger32BE", "RPRunsignedInteger64BE",
    };

    /// <summary>Simple types whose names say they are characters (convention "Interpretation by name").</summary>
    private static readonly string[] CharacterSimpleNames = { "HLAASCIIchar", "HLAunicodeChar" };

    /// <summary>The HLA 1.3 enumeration name suffixes and the unsigned 1.3 primitive of each width, widest suffix last.</summary>
    private static readonly (string Suffix, string Primitive)[] EnumWidths = {
        ("Enum8", "unsigned char"),
        ("Enum16", "unsigned short"),
        ("Enum32", "unsigned long"),
        ("Enum64", "unsigned long long"),
    };

    /// <summary>The unsigned 1.3 primitive of an enumeration whose name says no width: 32 bits.</summary>
    private const string DefaultEnumPrimitive = "unsigned long";

    /// <summary>
    /// The RPR FOM 2.0 boolean, the one enumeration there with no EnumNN suffix. Its IEEE 1516 form is an
    /// <c>HLAoctet</c>, and SISO-STD-001-2015 says both forms of that FOM encode identically.
    /// </summary>
    private const string RprBoolean = "RPRboolean";

    /// <summary>
    /// The interpretation of a basic type: its own <see cref="BasicDataType.PrimitiveKind"/>; else
    /// the MIM basic type of the same name (a FOM that redeclares the MIM keeps the standard
    /// meaning); else the HLA 1.3 primitive of the same name; else the RPR unsigned name table,
    /// with <paramref name="fromName"/> set; else null (raw octets).
    /// </summary>
    public static PrimitiveKind? OfBasic(BasicDataType basic, out bool fromName) {
        fromName = false;
        if (basic.PrimitiveKind is { } own) {
            return own;
        }

        if (CatalogueKind(StandardDataTypes.Mim, basic.Name) is { } standard) {
            return standard;
        }

        if (CatalogueKind(StandardDataTypes.Hla13Primitives, basic.Name) is { } primitive) {
            return primitive;
        }

        fromName = IsOneOf(basic.Name, UnsignedBasicNames);
        return fromName ? PrimitiveKind.UnsignedInteger : null;
    }

    /// <summary>True when a simple type's name makes it a character (<c>HLAASCIIchar</c>, <c>HLAunicodeChar</c>), whatever its representation.</summary>
    public static bool IsCharacterByName(string simpleTypeName) => IsOneOf(simpleTypeName, CharacterSimpleNames);

    /// <summary>
    /// The unsigned HLA 1.3 primitive an enumeration without a representation is laid out as: the
    /// width its name ends with (<c>…Enum8/16/32/64</c>, ignoring case), 8 bits for <c>RPRboolean</c>,
    /// otherwise 32 bits.
    /// </summary>
    public static string Hla13EnumPrimitive(string enumerationName) {
        if (NameComparison.AreEqual(enumerationName, RprBoolean)) {
            return "unsigned char";
        }

        foreach (var (suffix, primitive) in EnumWidths) {
            if (enumerationName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) {
                return primitive;
            }
        }

        return DefaultEnumPrimitive;
    }

    /// <summary>
    /// True when a scalar can carry enumerator values: at most 8 octets and not a floating-point
    /// or character-string interpretation. An unknown interpretation (raw octets) is accepted.
    /// </summary>
    public static bool IsIntegerLike(WireScalarType scalar) =>
        scalar.FixedSize <= sizeof(long) &&
        scalar.PrimitiveKind is not (PrimitiveKind.FloatingPoint or PrimitiveKind.CharacterString);

    private static PrimitiveKind? CatalogueKind(FomDataTypeTables catalogue, string name) =>
        catalogue.TryGetDataType(name, out var dataType) && dataType is BasicDataType basic ? basic.PrimitiveKind : null;

    private static bool IsOneOf(string name, string[] names) =>
        Array.Exists(names, candidate => NameComparison.AreEqual(candidate, name));
}
