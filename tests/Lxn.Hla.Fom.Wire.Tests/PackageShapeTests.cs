using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

public class PackageShapeTests {
    /// <summary>The 23 public types of docs/wire-reference.md (18 classes, 5 enums), in ordinal order.</summary>
    private static readonly string[] DocumentedPublicTypes = {
        "Lxn.Hla.Fom.Wire.WireAlternative",
        "Lxn.Hla.Fom.Wire.WireArrayLayout",
        "Lxn.Hla.Fom.Wire.WireArrayType",
        "Lxn.Hla.Fom.Wire.WireAssumptions",
        "Lxn.Hla.Fom.Wire.WireChoices",
        "Lxn.Hla.Fom.Wire.WireDecodeResult",
        "Lxn.Hla.Fom.Wire.WireDecoder",
        "Lxn.Hla.Fom.Wire.WireEnumType",
        "Lxn.Hla.Fom.Wire.WireField",
        "Lxn.Hla.Fom.Wire.WireFieldLocation",
        "Lxn.Hla.Fom.Wire.WireFinding",
        "Lxn.Hla.Fom.Wire.WireFindingKind",
        "Lxn.Hla.Fom.Wire.WireModel",
        "Lxn.Hla.Fom.Wire.WireRecordType",
        "Lxn.Hla.Fom.Wire.WireScalarType",
        "Lxn.Hla.Fom.Wire.WireStringType",
        "Lxn.Hla.Fom.Wire.WireTextEncoding",
        "Lxn.Hla.Fom.Wire.WireType",
        "Lxn.Hla.Fom.Wire.WireTypeKind",
        "Lxn.Hla.Fom.Wire.WireUnresolvedType",
        "Lxn.Hla.Fom.Wire.WireValue",
        "Lxn.Hla.Fom.Wire.WireValueBuilder",
        "Lxn.Hla.Fom.Wire.WireVariantType",
    };

    private static readonly Assembly Library = Assembly.Load("Lxn.Hla.Fom.Wire");

    [Fact]
    public void Library_ReferencesExactlyNetStandardAndLxnHlaFom_SoItHasNoOtherRuntimeDependencies() {
        var referenced = Library.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.Equal(new[] { "Lxn.Hla.Fom", "netstandard" }, referenced.OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public void Library_HasNoAccessToLxnHlaFomInternals() {
        var fom = Assembly.Load("Lxn.Hla.Fom");

        var grantees = fom.GetCustomAttributes<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName)
            .ToArray();

        Assert.DoesNotContain(grantees, name => name.StartsWith("Lxn.Hla.Fom.Wire", StringComparison.Ordinal));
    }

    [Fact]
    public void DocumentedPublicTypes_AreTwentyThreeDistinctNamesInOneNamespace() {
        Assert.Equal(23, DocumentedPublicTypes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(DocumentedPublicTypes, name => Assert.StartsWith("Lxn.Hla.Fom.Wire.", name, StringComparison.Ordinal));
        Assert.Equal(DocumentedPublicTypes.OrderBy(name => name, StringComparer.Ordinal), DocumentedPublicTypes);
    }

    [Fact]
    public void PublicTypes_AreExactlyTheDocumentedSurface() {
        var exported = Library.GetExportedTypes()
            .Select(type => type.FullName!)
            .OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(DocumentedPublicTypes, exported);
    }
}
