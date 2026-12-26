using System.Linq;
using Lxn.Hla.Fom.Model;
using static Lxn.Hla.Fom.Wire.Tests.TestFoms;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The spatial and entity identification datatypes of RPR FOM 2.0, built by hand: the names, fields,
/// enumerators and alternatives are those of the FOM. Where it names a simple type of its own, such as one for
/// metres, a field here has the basic type that represents it, which encodes the same.
/// </summary>
internal static class RprFixtures {
    /// <summary>The enumerators of the dead-reckoning algorithm that select an alternative, in declaration order.</summary>
    public static readonly string[] SelectableAlgorithms = {
        "Static", "DRM_FPW", "DRM_RPW", "DRM_RVW", "DRM_FVW", "DRM_FPB", "DRM_RPB", "DRM_RVB", "DRM_FVB",
    };

    /// <summary>
    /// The spatial datatypes, new instances each call (a datatype belongs to one document):
    /// <c>SpatialFPStruct</c> is 52 octets with boundary 8, and its value inside <c>Spatial</c> starts at 8,
    /// for 60 octets in all. <c>Other</c> has no alternative.
    /// </summary>
    public static FomDataType[] SpatialTypes() => new FomDataType[] {
        Enumerated("DeadReckoningAlgorithmEnum8", "HLAoctet", "Other=0", "Static=1", "DRM_FPW=2", "DRM_RPW=3", "DRM_RVW=4", "DRM_FVW=5", "DRM_FPB=6", "DRM_RPB=7", "DRM_RVB=8", "DRM_FVB=9"),
        Enumerated("RPRboolean", "HLAoctet", "False=0", "True=1"),
        Record("WorldLocationStruct", "X:HLAfloat64BE", "Y:HLAfloat64BE", "Z:HLAfloat64BE"),
        Record("OrientationStruct", "Psi:HLAfloat32BE", "Theta:HLAfloat32BE", "Phi:HLAfloat32BE"),
        Record("VelocityVectorStruct", "XVelocity:HLAfloat32BE", "YVelocity:HLAfloat32BE", "ZVelocity:HLAfloat32BE"),
        Record("AccelerationVectorStruct", "XAcceleration:HLAfloat32BE", "YAcceleration:HLAfloat32BE", "ZAcceleration:HLAfloat32BE"),
        Record("AngularVelocityVectorStruct", "XAngularVelocity:HLAfloat32BE", "YAngularVelocity:HLAfloat32BE", "ZAngularVelocity:HLAfloat32BE"),
        Record("SpatialStaticStruct", "WorldLocation:WorldLocationStruct", "IsFrozen:RPRboolean", "Orientation:OrientationStruct"),
        Record(
            "SpatialFPStruct",
            "WorldLocation:WorldLocationStruct",
            "IsFrozen:RPRboolean",
            "Orientation:OrientationStruct",
            "VelocityVector:VelocityVectorStruct"),
        Record(
            "SpatialRPStruct",
            "WorldLocation:WorldLocationStruct",
            "IsFrozen:RPRboolean",
            "Orientation:OrientationStruct",
            "VelocityVector:VelocityVectorStruct",
            "AngularVelocity:AngularVelocityVectorStruct"),
        Record(
            "SpatialRVStruct",
            "WorldLocation:WorldLocationStruct",
            "IsFrozen:RPRboolean",
            "Orientation:OrientationStruct",
            "VelocityVector:VelocityVectorStruct",
            "AccelerationVector:AccelerationVectorStruct",
            "AngularVelocity:AngularVelocityVectorStruct"),
        Record(
            "SpatialFVStruct",
            "WorldLocation:WorldLocationStruct",
            "IsFrozen:RPRboolean",
            "Orientation:OrientationStruct",
            "VelocityVector:VelocityVectorStruct",
            "AccelerationVector:AccelerationVectorStruct"),
        Variant(
            "SpatialVariantStruct",
            "DeadReckoningAlgorithm",
            "DeadReckoningAlgorithmEnum8",
            "SpatialStatic=Static:SpatialStaticStruct",
            "SpatialFPW=DRM_FPW:SpatialFPStruct",
            "SpatialRPW=DRM_RPW:SpatialRPStruct",
            "SpatialRVW=DRM_RVW:SpatialRVStruct",
            "SpatialFVW=DRM_FVW:SpatialFVStruct",
            "SpatialFPB=DRM_FPB:SpatialFPStruct",
            "SpatialRPB=DRM_RPB:SpatialRPStruct",
            "SpatialRVB=DRM_RVB:SpatialRVStruct",
            "SpatialFVB=DRM_FVB:SpatialFVStruct"),
    };

    /// <summary>The wire model of an IEEE 1516-2010 document holding <see cref="SpatialTypes"/>.</summary>
    public static WireModel SpatialModel() => Ieee1516(SpatialTypes());

    /// <summary>
    /// The entity identification datatypes, new instances each call:
    /// <c>EntityIdentifierStruct</c> (three 16-bit unsigned numbers, 6 octets), <c>EntityTypeStruct</c>
    /// (octets and a 16-bit country code, 8 octets) and <c>MarkingStruct</c> (an 8-bit encoding
    /// enumeration and eleven <c>Octet</c>, 12 octets).
    /// </summary>
    public static FomDataType[] EntityTypes() => new FomDataType[] {
        Basic("RPRunsignedInteger16BE", "16", "Big"),
        Record("FederateIdentifierStruct", "SiteID:RPRunsignedInteger16BE", "ApplicationID:RPRunsignedInteger16BE"),
        Record("EntityIdentifierStruct", "FederateIdentifier:FederateIdentifierStruct", "EntityNumber:RPRunsignedInteger16BE"),
        Record(
            "EntityTypeStruct",
            "EntityKind:Octet",
            "Domain:Octet",
            "CountryCode:RPRunsignedInteger16BE",
            "Category:Octet",
            "Subcategory:Octet",
            "Specific:Octet",
            "Extra:Octet"),
        Enumerated("MarkingEncodingEnum8", "HLAoctet", "Other=0", "ASCII=1", "ArmyMarkingCCTT=2", "DigitChevron=3"),
        Simple("Octet", "HLAoctet"),
        ArrayType("MarkingArray11", "Octet", "11", "HLAfixedArray"),
        Record("MarkingStruct", "MarkingEncodingType:MarkingEncodingEnum8", "MarkingData:MarkingArray11"),
    };

    /// <summary>The wire model of an IEEE 1516-2010 document holding <see cref="SpatialTypes"/> and <see cref="EntityTypes"/>.</summary>
    public static WireModel RprModel() => Ieee1516(SpatialTypes().Concat(EntityTypes()).ToArray());
}
