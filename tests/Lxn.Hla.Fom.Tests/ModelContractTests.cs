using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// Shapes consumers depend on without the compiler checking them: enum values stored as integers,
/// enum names shown through <c>ToString</c>, properties bound by reflection, and names kept as
/// constants so consumers can alias them.
/// </summary>
public sealed class ModelContractTests {
    [Theory]
    [InlineData("Unknown", 0)]
    [InlineData("Hla13", 1)]
    [InlineData("Ieee1516_2000", 2)]
    [InlineData("Ieee1516_2010", 3)]
    [InlineData("Ieee1516_2025", 4)]
    public void FomStandard_Member_KeepsItsNameAndStoredValue(string name, int value) {
        var member = (FomStandard)Enum.Parse(typeof(FomStandard), name);

        Assert.Equal(value, (int)member);
        Assert.Equal(name, member.ToString());
    }

    [Fact]
    public void FomStandard_HasNoOtherMembers() {
        Assert.Equal(
            new[] { "Unknown", "Hla13", "Ieee1516_2000", "Ieee1516_2010", "Ieee1516_2025" },
            Enum.GetNames(typeof(FomStandard)));
    }

    [Theory]
    [InlineData("Info", 0)]
    [InlineData("Warning", 1)]
    [InlineData("Error", 2)]
    public void DiagnosticSeverity_Member_KeepsItsNameAndStoredValue(string name, int value) {
        var member = (DiagnosticSeverity)Enum.Parse(typeof(DiagnosticSeverity), name);

        Assert.Equal(value, (int)member);
        Assert.Equal(name, member.ToString());
    }

    [Fact]
    public void DiagnosticSeverity_HasNoOtherMembers() {
        Assert.Equal(new[] { "Info", "Warning", "Error" }, Enum.GetNames(typeof(DiagnosticSeverity)));
    }

    [Theory]
    [InlineData("Severity", typeof(DiagnosticSeverity))]
    [InlineData("Message", typeof(string))]
    [InlineData("Line", typeof(int?))]
    [InlineData("Path", typeof(string))]
    public void FomDiagnostic_BoundProperty_IsPublicReadableAndKeepsItsType(string name, Type type) {
        var property = typeof(FomDiagnostic).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(property);
        Assert.Equal(type, property.PropertyType);
        Assert.True(property.CanRead);
        Assert.NotNull(property.GetGetMethod());
    }

    [Theory]
    [InlineData(typeof(FomCardinalityKind), new[] { "Unspecified", "Fixed", "Dynamic", "Range", "Unrecognized" }, new[] { 0, 1, 2, 3, 4 })]
    [InlineData(typeof(FomDataTypeKind), new[] { "Basic", "Simple", "Enumerated", "Array", "FixedRecord", "VariantRecord" }, new[] { 0, 1, 2, 3, 4, 5 })]
    [InlineData(typeof(FomDataTypeOrigin), new[] { "Document", "StandardMim", "Hla13Primitive" }, new[] { 0, 1, 2 })]
    [InlineData(typeof(FomEncodingKind), new[] { "Unspecified", "HlaFixedArray", "HlaVariableArray", "Custom" }, new[] { 0, 1, 2, 3 })]
    [InlineData(typeof(FomOrderKind), new[] { "Unspecified", "Receive", "TimeStamp", "Unrecognized" }, new[] { 0, 1, 2, 3 })]
    [InlineData(typeof(FomTransportationKind), new[] { "Unspecified", "Reliable", "BestEffort", "Custom" }, new[] { 0, 1, 2, 3 })]
    [InlineData(typeof(Endianness), new[] { "Unspecified", "Big", "Little" }, new[] { 0, 1, 2 })]
    [InlineData(typeof(PrimitiveKind), new[] { "SignedInteger", "UnsignedInteger", "FloatingPoint", "Octet", "Character", "Boolean", "CharacterString" }, new[] { 0, 1, 2, 3, 4, 5, 6 })]
    public void TypedValueEnum_HasExactlyItsStoredMembers(Type enumType, string[] names, int[] values) {
        Assert.Equal(names, Enum.GetNames(enumType));
        Assert.Equal(values, Enum.GetValues(enumType).Cast<object>().Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("ObjectRoot", "HLAobjectRoot")]
    [InlineData("InteractionRoot", "HLAinteractionRoot")]
    [InlineData("PrivilegeToDelete", "HLAprivilegeToDeleteObject")]
    [InlineData("Manager", "HLAmanager")]
    [InlineData("Hla13ObjectRoot", "ObjectRoot")]
    [InlineData("Hla13InteractionRoot", "InteractionRoot")]
    [InlineData("Hla13PrivilegeToDelete", "privilegeToDelete")]
    [InlineData("Hla13Manager", "Manager")]
    public void HlaWellKnownNames_Member_IsAConstantWithTheStandardSpelling(string member, string value) {
        var field = typeof(HlaWellKnownNames).GetField(member, BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(field);
        Assert.True(field.IsLiteral, $"{member} must be const so consumers can alias it in their own constants.");
        Assert.Equal(value, field.GetRawConstantValue());
    }

    [Fact]
    public void HlaWellKnownNames_HasNoOtherPublicFields() {
        var names = typeof(HlaWellKnownNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.Name)
            .OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(
            new[] {
                "Hla13InteractionRoot", "Hla13Manager", "Hla13ObjectRoot", "Hla13PrivilegeToDelete",
                "InteractionRoot", "Manager", "ObjectRoot", "PrivilegeToDelete",
            },
            names);
    }
}
