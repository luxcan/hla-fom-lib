using System;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Hand-built test documents and the files under <c>tests/TestData</c>, which the build copies beside the test assembly.</summary>
internal static class TestFoms {
    /// <summary>A sealed document of <paramref name="standard"/> holding <paramref name="dataTypes"/>, in order.</summary>
    public static FomDocument Document(FomStandard standard, params FomDataType[] dataTypes) {
        var builder = new FomDocumentBuilder(standard);
        foreach (var dataType in dataTypes) {
            builder.AddDataType(dataType);
        }

        return builder.Build();
    }

    /// <summary>
    /// A sealed document of <paramref name="standard"/> holding <paramref name="dataTypes"/> and one
    /// object class, <c>Ship</c>, that declares <paramref name="attributes"/>.
    /// </summary>
    public static FomDocument ShipDocument(FomStandard standard, FomAttribute[] attributes, params FomDataType[] dataTypes) {
        var builder = new FomDocumentBuilder(standard);
        foreach (var dataType in dataTypes) {
            builder.AddDataType(dataType);
        }

        builder.AddObjectClass(new FomObjectClass("Ship", attributes: attributes));
        return builder.Build();
    }

    public static FomAttribute Attribute(string name, string? dataType, string? cardinality = null) =>
        new(name, dataType: dataType, cardinality: cardinality);

    /// <summary>The attribute <paramref name="attributeName"/> of the object class <paramref name="className"/>, which must exist.</summary>
    public static FomAttribute AttributeOf(this FomDocument document, string className, string attributeName) {
        Assert.True(document.TryGetObjectClass(className, out var objectClass), $"Class '{className}' should exist.");
        Assert.True(objectClass!.TryGetAttribute(attributeName, out var attribute), $"Attribute '{attributeName}' should exist.");
        return attribute!.Attribute;
    }

    /// <summary>The parameter <paramref name="parameterName"/> of the interaction class <paramref name="className"/>, which must exist.</summary>
    public static FomParameter ParameterOf(this FomDocument document, string className, string parameterName) {
        Assert.True(document.TryGetInteractionClass(className, out var interactionClass), $"Interaction '{className}' should exist.");
        Assert.True(interactionClass!.TryGetParameter(parameterName, out var parameter), $"Parameter '{parameterName}' should exist.");
        return parameter!.Parameter;
    }

    /// <summary>The wire type of <paramref name="attribute"/>, which must be a member of the model's document.</summary>
    public static WireType MemberType(this WireModel model, FomAttribute attribute) {
        Assert.True(model.TryGetMemberType(attribute, out var type), $"'{attribute.QualifiedName}' should have a member type.");
        return type!;
    }

    /// <summary>The wire type of <paramref name="parameter"/>, which must be a member of the model's document.</summary>
    public static WireType MemberType(this WireModel model, FomParameter parameter) {
        Assert.True(model.TryGetMemberType(parameter, out var type), $"'{parameter.QualifiedName}' should have a member type.");
        return type!;
    }

    /// <summary>The wire model of an IEEE 1516-2010 document holding <paramref name="dataTypes"/>.</summary>
    public static WireModel Ieee1516(params FomDataType[] dataTypes) => WireModel.Create(Document(FomStandard.Ieee1516_2010, dataTypes));

    /// <summary>The wire model of an HLA 1.3 document holding <paramref name="dataTypes"/>.</summary>
    public static WireModel Hla13(params FomDataType[] dataTypes) => WireModel.Create(Document(FomStandard.Hla13, dataTypes));

    public static BasicDataType Basic(string name, string? size, string? endian) => new(name, size, null, endian, null);

    public static SimpleDataType Simple(string name, string? representation) => new(name, representation, null, null, null);

    /// <summary>An enumeration; each enumerator is written <c>"Name=values"</c>, or <c>"Name"</c> for one without values.</summary>
    public static EnumeratedDataType Enumerated(string name, string? representation, params string[] enumerators) =>
        new(name, representation, enumerators: enumerators.Select(Enumerator));

    public static ArrayDataType ArrayType(string name, string? elementType, string? cardinality, string? encoding) =>
        new(name, elementType, cardinality, encoding);

    /// <summary>A fixed record with the standard encoding; each field is written <c>"Name:DataType"</c>.</summary>
    public static FixedRecordDataType Record(string name, params string[] fields) => RecordEncoded(name, "HLAfixedRecord", fields);

    /// <summary>A fixed record with <paramref name="encoding"/>; each field is written <c>"Name:DataType"</c>.</summary>
    public static FixedRecordDataType RecordEncoded(string name, string? encoding, params string[] fields) =>
        new(name, encoding, null, fields: fields.Select(Field));

    /// <summary>An HLA 1.3 complex type (a fixed record with no encoding) of the given components.</summary>
    public static FixedRecordDataType ComplexType(string name, params RecordField[] components) => new(name, null, null, fields: components);

    /// <summary>A record field with a cardinality, as an HLA 1.3 complex component has.</summary>
    public static RecordField Component(string name, string dataType, string? cardinality) => new(name, dataType, cardinality, null, null, null, null);

    /// <summary>
    /// A variant record with the standard encoding; each alternative is written
    /// <c>"Name=Enumerators:DataType"</c>, with an empty data type for one that carries no data.
    /// </summary>
    public static VariantRecordDataType Variant(string name, string discriminant, string? discriminantType, params string[] alternatives) =>
        new(name, discriminant, discriminantType, "HLAvariantRecord", alternatives: alternatives.Select(Alternative));

    /// <summary>The type <paramref name="name"/> resolves to, which must exist.</summary>
    public static WireType Type(this WireModel model, string name) {
        Assert.True(model.TryGetType(name, out var type), $"'{name}' should resolve.");
        return type!;
    }

    /// <summary>The type <paramref name="name"/> resolves to, which must be a <typeparamref name="T"/>.</summary>
    public static T Type<T>(this WireModel model, string name) where T : WireType => Assert.IsType<T>(model.Type(name));

    /// <summary>The model's only finding, which must be of <paramref name="kind"/> and about <paramref name="typeName"/>.</summary>
    public static WireFinding SingleFinding(this WireModel model, WireFindingKind kind, string typeName) {
        var finding = Assert.Single(model.Findings);
        Assert.Equal(kind, finding.Kind);
        Assert.Equal(typeName, finding.TypeName);
        return finding;
    }

    /// <summary>Full path of a file under <c>TestData</c>, e.g. <c>TestFoms.Path("Wire", "signals-autosequence.omt")</c>.</summary>
    public static string Path(params string[] parts) {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", System.IO.Path.Combine(parts));
        if (!File.Exists(path)) {
            throw new FileNotFoundException("Test file not found. Is it under tests/TestData and copied to the output?", path);
        }

        return path;
    }

    private static RecordField Field(string text) {
        var separator = text.IndexOf(':');
        var dataType = text.Substring(separator + 1);
        return new RecordField(text.Substring(0, separator), dataType.Length == 0 ? null : dataType, null, null, null, null, null);
    }

    private static VariantAlternative Alternative(string text) {
        var equals = text.IndexOf('=');
        var colon = text.LastIndexOf(':');
        var dataType = text.Substring(colon + 1);
        return new VariantAlternative(text.Substring(0, equals), text.Substring(equals + 1, colon - equals - 1), dataType.Length == 0 ? null : dataType);
    }

    private static EnumeratorValue Enumerator(string text) {
        var separator = text.IndexOf('=');
        return separator < 0
            ? new EnumeratorValue(text, null)
            : new EnumeratorValue(text.Substring(0, separator), text.Substring(separator + 1));
    }
}
