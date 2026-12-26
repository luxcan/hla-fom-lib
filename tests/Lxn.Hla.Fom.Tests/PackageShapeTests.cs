using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

public class PackageShapeTests {
    private const BindingFlags PublicDeclared =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Assembly Library = typeof(FomLoader).Assembly;

    [Fact]
    public void Library_ReferencesOnlyNetStandard_SoItHasNoRuntimeDependencies() {
        var library = Assembly.Load("Lxn.Hla.Fom");

        var referenced = library.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.Equal("netstandard", Assert.Single(referenced));
    }

    [Fact]
    public void PublicTypes_AreExactlyTheDocumentedSurface() {
        var expected = new[] {
            "Lxn.Hla.Fom.FomFileFormat",
            "Lxn.Hla.Fom.FomLoadResult",
            "Lxn.Hla.Fom.FomLoader",
            "Lxn.Hla.Fom.Model.ArrayDataType",
            "Lxn.Hla.Fom.Model.BasicDataType",
            "Lxn.Hla.Fom.Model.DiagnosticSeverity",
            "Lxn.Hla.Fom.Model.DiagnosticSnippet",
            "Lxn.Hla.Fom.Model.EffectiveAttribute",
            "Lxn.Hla.Fom.Model.EffectiveParameter",
            "Lxn.Hla.Fom.Model.Endianness",
            "Lxn.Hla.Fom.Model.EnumeratedDataType",
            "Lxn.Hla.Fom.Model.EnumeratorValue",
            "Lxn.Hla.Fom.Model.FixedRecordDataType",
            "Lxn.Hla.Fom.Model.FomAttribute",
            "Lxn.Hla.Fom.Model.FomCardinality",
            "Lxn.Hla.Fom.Model.FomCardinalityKind",
            "Lxn.Hla.Fom.Model.FomDataType",
            "Lxn.Hla.Fom.Model.FomDataTypeKind",
            "Lxn.Hla.Fom.Model.FomDataTypeOrigin",
            "Lxn.Hla.Fom.Model.FomDataTypeTables",
            "Lxn.Hla.Fom.Model.FomDiagnostic",
            "Lxn.Hla.Fom.Model.FomDiagnosticCategory",
            "Lxn.Hla.Fom.Model.FomDiagnosticCodes",
            "Lxn.Hla.Fom.Model.FomDimension",
            "Lxn.Hla.Fom.Model.FomDocument",
            "Lxn.Hla.Fom.Model.FomDocumentBuilder",
            "Lxn.Hla.Fom.Model.FomEncodingKind",
            "Lxn.Hla.Fom.Model.FomInteractionClass",
            "Lxn.Hla.Fom.Model.FomNode",
            "Lxn.Hla.Fom.Model.FomNote",
            "Lxn.Hla.Fom.Model.FomObjectClass",
            "Lxn.Hla.Fom.Model.FomOrderKind",
            "Lxn.Hla.Fom.Model.FomParameter",
            "Lxn.Hla.Fom.Model.FomReadOnlyList`1",
            "Lxn.Hla.Fom.Model.FomRoutingSpace",
            "Lxn.Hla.Fom.Model.FomStandard",
            "Lxn.Hla.Fom.Model.FomSwitch",
            "Lxn.Hla.Fom.Model.FomSynchronization",
            "Lxn.Hla.Fom.Model.FomTag",
            "Lxn.Hla.Fom.Model.FomTime",
            "Lxn.Hla.Fom.Model.FomTransportation",
            "Lxn.Hla.Fom.Model.FomTransportationKind",
            "Lxn.Hla.Fom.Model.FomUpdateRate",
            "Lxn.Hla.Fom.Model.HlaWellKnownNames",
            "Lxn.Hla.Fom.Model.ModelIdentification",
            "Lxn.Hla.Fom.Model.ModelIdentificationBuilder",
            "Lxn.Hla.Fom.Model.ModelReference",
            "Lxn.Hla.Fom.Model.PrimitiveKind",
            "Lxn.Hla.Fom.Model.RecordField",
            "Lxn.Hla.Fom.Model.SimpleDataType",
            "Lxn.Hla.Fom.Model.StandardDataTypes",
            "Lxn.Hla.Fom.Model.VariantAlternative",
            "Lxn.Hla.Fom.Model.VariantRecordDataType",
        };

        Assert.Equal(expected, PublicTypeNames());
    }

    /// <summary>
    /// Parsers, tokenizer, mergers and their results are internal: apps reach them through
    /// <see cref="FomLoader"/> and the model, which also holds the standard datatype catalogue.
    /// </summary>
    [Fact]
    public void PublicNamespaces_AreTheRootAndTheModel() {
        var namespaces = Library.GetExportedTypes()
            .Select(type => type.Namespace)
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "Lxn.Hla.Fom", "Lxn.Hla.Fom.Model" }, namespaces);
    }

    [Fact]
    public void FomLoader_OffersLoadSupportedFormatsAndDetectStandardOnly() {
        var members = typeof(FomLoader).GetMembers(PublicDeclared)
            .Select(member => member.Name)
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "DetectStandard", "Load", "SupportedFormats", "get_SupportedFormats" }, members);
        Assert.Equal(3, typeof(FomLoader).GetMethods(PublicDeclared).Count(method => method.Name == "Load"));
    }

    [Fact]
    public void StandardDataTypes_OffersTheTwoCataloguesAndIsNotApplicableOnly() {
        var members = typeof(Lxn.Hla.Fom.Model.StandardDataTypes).GetMembers(PublicDeclared)
            .Select(member => member.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[] { "Hla13Primitives", "IsNotApplicable", "Mim", "get_Hla13Primitives", "get_Mim" },
            members);
    }

    [Fact]
    public void FomLoadResult_IsReadOnlyDataWithoutAPublicConstructor() {
        var type = typeof(FomLoadResult);

        Assert.Empty(type.GetConstructors());
        Assert.Equal(
            new[] { "Diagnostics", "Document", "HasErrors", "IsEmpty" },
            type.GetProperties(PublicDeclared).Select(p => p.Name).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(type.GetProperties(PublicDeclared), p => Assert.Null(p.SetMethod));
    }

    [Fact]
    public void FomFileFormat_IsReadOnlyWithoutAPublicConstructorOrDisplayText() {
        var type = typeof(FomFileFormat);

        Assert.Empty(type.GetConstructors());
        Assert.Equal(
            new[] { "Extensions", "Standard" },
            type.GetProperties(PublicDeclared).Select(p => p.Name).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(type.GetProperties(PublicDeclared), p => Assert.Null(p.SetMethod));
        Assert.Equal(typeof(object), type.GetMethod(nameof(ToString), Type.EmptyTypes)!.DeclaringType);
    }

    private static string[] PublicTypeNames() =>
        Library.GetExportedTypes()
            .Select(type => type.FullName!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
}
