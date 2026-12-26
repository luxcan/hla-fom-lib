using System.Collections.Generic;
using System.Linq;
using System.Text;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// A loaded document, walked and rebuilt through the public constructors and
/// <see cref="FomDocumentBuilder"/> only, comes back the same: every value, every order and every
/// qualified name.
/// </summary>
public sealed class BuilderRoundTripTests {
    public static TheoryData<string[]> Sources => new() {
        new[] { "Loader/harbour-base.xml" },
        new[] { "Loader/harbour-base.xml", "Loader/harbour-cranes.xml" },
        new[] { "Loader/harbour-pilots-2000.xml" },
        new[] { "Completeness/harbour-moorings.xml" },
        new[] { "Loader/harbour.fed" },
        new[] { "Loader/harbour.fed", "Loader/harbour.omt" },
        new[] { "Omt/harbour.omt" },
        new[] { "Hla13Parsing/records.omt" },
        new[] { "FileReading/locks-latin1.xml" },
        new[] { "Hla13Parsing/parent-names.omt" },
        new[] { "Omt/dangling-super.omt" },
        new[] { "Merging/harbour-tides.xml", "Merging/harbour-tides-feet.xml" },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public void ARebuiltDocumentDumpsTheSameAsTheLoadedOne(string[] files) {
        var loaded = Load(files);

        var rebuilt = Rebuild(loaded);

        Assert.Equal(Dump(loaded), Dump(rebuilt));
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void ARebuiltDocumentHasTheSameQualifiedNames(string[] files) {
        var loaded = Load(files);

        var rebuilt = Rebuild(loaded);

        Assert.Equal(QualifiedNames(loaded), QualifiedNames(rebuilt));
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void ARebuiltDocumentHasTheSameCountsAndLookups(string[] files) {
        var loaded = Load(files);

        var rebuilt = Rebuild(loaded);

        Assert.True(rebuilt.IsSealed);
        Assert.Equal(loaded.AttributeCount, rebuilt.AttributeCount);
        Assert.Equal(loaded.ParameterCount, rebuilt.ParameterCount);
        Assert.Equal(loaded.IsEmpty, rebuilt.IsEmpty);
        Assert.Equal(loaded.HasErrors, rebuilt.HasErrors);
        foreach (var objectClass in loaded.AllObjectClasses()) {
            Assert.True(rebuilt.TryGetObjectClass(objectClass.QualifiedName, out var found));
            Assert.Equal(objectClass.Depth, found.Depth);
            Assert.Equal(objectClass.EffectiveAttributes().Count, found.EffectiveAttributes().Count);
        }
    }

    private static FomDocument Load(string[] files) =>
        FomLoader.Load(files.Select(file => TestFiles.Path(file.Split('/'))).ToArray()).Document;

    // ---- rebuilding through the public API only ----------------------------------------------

    private static FomDocument Rebuild(FomDocument source) {
        var builder = new FomDocumentBuilder(source.Standard) {
            SourcePath = source.SourcePath,
            SourceNamespace = source.SourceNamespace,
            Identification = source.Identification.ToBuilder().Build(),
            Time = new FomTime(
                source.Time.TimeStampDataType,
                source.Time.TimeStampSemantics,
                source.Time.LookaheadDataType,
                source.Time.LookaheadSemantics),
        };

        var objectClasses = new Dictionary<FomObjectClass, FomObjectClass>();
        foreach (var objectClass in source.AllObjectClasses()) {
            var copy = new FomObjectClass(
                objectClass.Name,
                objectClass.Sharing,
                objectClass.Semantics,
                objectClass.Notes,
                objectClass.Attributes.Select(Copy));
            objectClasses.Add(objectClass, copy);
            builder.AddObjectClass(copy, objectClass.Parent is null ? null : objectClasses[objectClass.Parent]);
        }

        var interactionClasses = new Dictionary<FomInteractionClass, FomInteractionClass>();
        foreach (var interactionClass in source.AllInteractionClasses()) {
            var copy = new FomInteractionClass(
                interactionClass.Name,
                interactionClass.Sharing,
                interactionClass.Transportation,
                interactionClass.Order,
                interactionClass.RoutingSpace,
                interactionClass.Semantics,
                interactionClass.Notes,
                interactionClass.Parameters.Select(Copy),
                interactionClass.Dimensions);
            interactionClasses.Add(interactionClass, copy);
            builder.AddInteractionClass(copy, interactionClass.Parent is null ? null : interactionClasses[interactionClass.Parent]);
        }

        foreach (var dataType in source.DataTypes.AllDataTypes()) {
            builder.AddDataType(Copy(dataType));
        }

        foreach (var row in source.Dimensions) {
            builder.AddDimension(new FomDimension(row.Name, row.DataType, row.UpperBound, row.Normalization, row.Value, row.Semantics, row.Notes));
        }

        foreach (var row in source.RoutingSpaces) {
            builder.AddRoutingSpace(new FomRoutingSpace(row.Name, row.Semantics, row.Notes, row.Dimensions));
        }

        foreach (var row in source.Transportations) {
            builder.AddTransportation(new FomTransportation(row.Name, row.Reliable, row.Semantics, row.Notes));
        }

        foreach (var row in source.Synchronizations) {
            builder.AddSynchronization(new FomSynchronization(row.Name, row.Capability, row.DataType, row.Semantics, row.Notes));
        }

        foreach (var row in source.UpdateRates) {
            builder.AddUpdateRate(new FomUpdateRate(row.Name, row.Rate, row.Semantics, row.Notes));
        }

        foreach (var row in source.Switches) {
            builder.AddSwitch(new FomSwitch(row.Name, row.IsEnabled, row.ResignSwitch, row.Semantics, row.Notes));
        }

        foreach (var row in source.Tags) {
            builder.AddTag(new FomTag(row.Name, row.DataType, row.Semantics, row.Notes));
        }

        foreach (var row in source.Notes) {
            builder.AddNote(new FomNote(row.Name, row.Label, row.Text, row.Semantics, row.Notes));
        }

        foreach (var diagnostic in source.Diagnostics) {
            builder.AddDiagnostic(diagnostic);
        }

        return builder.Build();
    }

    private static FomAttribute Copy(FomAttribute a) => new(
        a.Name,
        a.DataType,
        a.UpdateType,
        a.UpdateCondition,
        a.Ownership,
        a.Sharing,
        a.Transportation,
        a.Order,
        a.RoutingSpace,
        a.Cardinality.Text,
        a.Units,
        a.Resolution,
        a.Accuracy,
        a.AccuracyCondition,
        a.Semantics,
        a.Notes,
        a.Dimensions);

    private static FomParameter Copy(FomParameter p) =>
        new(p.Name, p.DataType, p.Cardinality.Text, p.Units, p.Resolution, p.Accuracy, p.AccuracyCondition, p.Semantics, p.Notes);

    private static FomDataType Copy(FomDataType dataType) => dataType switch {
        BasicDataType b => new BasicDataType(b.Name, b.Size, b.Interpretation, b.Endian, b.Encoding, b.Semantics, b.Notes),
        SimpleDataType s => new SimpleDataType(s.Name, s.Representation, s.Units, s.Resolution, s.Accuracy, s.Semantics, s.Notes),
        EnumeratedDataType e => new EnumeratedDataType(
            e.Name,
            e.Representation,
            e.Semantics,
            e.Notes,
            e.Enumerators.Select(v => new EnumeratorValue(v.Name, v.Values, v.Semantics, v.Notes))),
        ArrayDataType a => new ArrayDataType(a.Name, a.DataType, a.Cardinality.Text, a.Encoding, a.Semantics, a.Notes),
        FixedRecordDataType f => new FixedRecordDataType(
            f.Name,
            f.Encoding,
            f.Include,
            f.Semantics,
            f.Notes,
            f.Fields.Select(x => new RecordField(x.Name, x.DataType, x.Cardinality.Text, x.Units, x.Resolution, x.Accuracy, x.AccuracyCondition, x.Semantics, x.Notes))),
        VariantRecordDataType v => new VariantRecordDataType(
            v.Name,
            v.Discriminant,
            v.DataType,
            v.Encoding,
            v.Semantics,
            v.Notes,
            v.Alternatives.Select(x => new VariantAlternative(x.Name, x.Enumerator, x.DataType, x.Semantics, x.Notes))),
        _ => throw new Xunit.Sdk.XunitException("Unexpected datatype kind " + dataType.Kind),
    };

    // ---- a structural dump of everything a document holds -----------------------------------

    private static List<string> QualifiedNames(FomDocument document) {
        var names = new List<string>();
        foreach (var objectClass in document.AllObjectClasses()) {
            names.Add(objectClass.QualifiedName);
            names.AddRange(objectClass.Attributes.Select(a => a.QualifiedName));
        }

        foreach (var interactionClass in document.AllInteractionClasses()) {
            names.Add(interactionClass.QualifiedName);
            names.AddRange(interactionClass.Parameters.Select(p => p.QualifiedName));
        }

        foreach (var dataType in document.DataTypes.AllDataTypes()) {
            names.Add(dataType.QualifiedName);
            names.AddRange(Children(dataType).Select(child => child.QualifiedName));
        }

        names.AddRange(Rows(document).Select(row => row.QualifiedName));
        return names;
    }

    private static string Dump(FomDocument d) {
        var text = new StringBuilder();
        void Line(params object?[] parts) => text.AppendLine(string.Join(" | ", parts.Select(p => p ?? "<null>")));

        Line("document", d.Standard, d.SourcePath, d.SourceNamespace, d.HasErrors, d.IsEmpty, d.AttributeCount, d.ParameterCount);
        var id = d.Identification;
        Line("id", id.Name, id.Type, id.Version, id.ModificationDate, id.SecurityClassification, id.ReleaseRestriction,
            id.Purpose, id.ApplicationDomain, id.Description, id.UseLimitation, id.Other, id.Glyph,
            string.Join(";", id.Keywords), string.Join(";", id.PointsOfContact), string.Join(";", id.UseHistory),
            string.Join(";", id.References.Select(r => (r.Type ?? "<null>") + "=" + r.Identification)));
        Line("time", d.Time.TimeStampDataType, d.Time.TimeStampSemantics, d.Time.LookaheadDataType, d.Time.LookaheadSemantics);

        foreach (var c in d.AllObjectClasses()) {
            Line("object", Node(c), c.Sharing, c.Parent?.QualifiedName, c.Depth, c.IsManagementObjectModel, c.Children.Count);
            foreach (var a in c.Attributes) {
                Line("  attribute", Node(a), a.DataType, a.UpdateType, a.UpdateCondition, a.Ownership, a.Sharing,
                    a.Transportation, a.TransportationKind, a.Order, a.OrderKind, a.RoutingSpace, Cardinality(a.Cardinality),
                    a.Units, a.Resolution, a.Accuracy, a.AccuracyCondition, string.Join(",", a.Dimensions));
            }
        }

        foreach (var c in d.AllInteractionClasses()) {
            Line("interaction", Node(c), c.Sharing, c.Transportation, c.TransportationKind, c.Order, c.OrderKind,
                c.RoutingSpace, string.Join(",", c.Dimensions), c.Parent?.QualifiedName, c.Depth, c.IsManagementObjectModel, c.Children.Count);
            foreach (var p in c.Parameters) {
                Line("  parameter", Node(p), p.DataType, Cardinality(p.Cardinality), p.Units, p.Resolution, p.Accuracy, p.AccuracyCondition);
            }
        }

        foreach (var t in d.DataTypes.AllDataTypes()) {
            Line("datatype", t.Kind, t.Origin, Node(t), DataTypeFields(t));
            foreach (var child in Children(t)) {
                Line("  child", Node(child), ChildFields(child));
            }
        }

        foreach (var r in d.Dimensions) {
            Line("dimension", Node(r), r.DataType, r.UpperBound, r.Normalization, r.Value);
        }

        foreach (var r in d.RoutingSpaces) {
            Line("space", Node(r), string.Join(",", r.Dimensions));
        }

        foreach (var r in d.Transportations) {
            Line("transportation", Node(r), r.Reliable);
        }

        foreach (var r in d.Synchronizations) {
            Line("synchronization", Node(r), r.Capability, r.DataType);
        }

        foreach (var r in d.UpdateRates) {
            Line("rate", Node(r), r.Rate);
        }

        foreach (var r in d.Switches) {
            Line("switch", Node(r), r.IsEnabled, r.ResignSwitch);
        }

        foreach (var r in d.Tags) {
            Line("tag", Node(r), r.DataType);
        }

        foreach (var r in d.Notes) {
            Line("note", Node(r), r.Label, r.Text);
        }

        foreach (var x in d.Diagnostics) {
            Line("diagnostic", x.Category, x.Subject, string.Join(",", x.RelatedElements), x.SourceFile, x);
        }

        return text.ToString();
    }

    private static string Node(FomNode node) => $"{node.Name} [{node.QualifiedName}] {node.Semantics} {node.Notes}";

    private static string Cardinality(FomCardinality c) => $"{c.Kind}:{c.Text}:{c.Minimum}:{c.Maximum}";

    private static string DataTypeFields(FomDataType t) => t switch {
        BasicDataType b => $"{b.Size} {b.Interpretation} {b.Endian} {b.Encoding} {b.SizeInBits} {b.Endianness} {b.PrimitiveKind}",
        SimpleDataType s => $"{s.Representation} {s.Units} {s.Resolution} {s.Accuracy}",
        EnumeratedDataType e => $"{e.Representation}",
        ArrayDataType a => $"{a.DataType} {Cardinality(a.Cardinality)} {a.Encoding} {a.EncodingKind}",
        FixedRecordDataType f => $"{f.Encoding} {f.Include}",
        VariantRecordDataType v => $"{v.Discriminant} {v.DataType} {v.Encoding}",
        _ => "",
    };

    private static string ChildFields(FomNode child) => child switch {
        EnumeratorValue e => $"{e.Values} {string.Join(",", e.NumericValues)}",
        RecordField f => $"{f.DataType} {Cardinality(f.Cardinality)} {f.Units} {f.Resolution} {f.Accuracy} {f.AccuracyCondition}",
        VariantAlternative a => $"{a.Enumerator} {a.DataType} {string.Join(",", a.EnumeratorNames)} {a.IsOther}",
        _ => "",
    };

    private static IEnumerable<FomNode> Children(FomDataType dataType) => dataType switch {
        EnumeratedDataType e => e.Enumerators,
        FixedRecordDataType f => f.Fields,
        VariantRecordDataType v => v.Alternatives,
        _ => Enumerable.Empty<FomNode>(),
    };

    private static IEnumerable<FomNode> Rows(FomDocument d) =>
        d.Dimensions.Cast<FomNode>()
            .Concat(d.RoutingSpaces)
            .Concat(d.Transportations)
            .Concat(d.Synchronizations)
            .Concat(d.UpdateRates)
            .Concat(d.Switches)
            .Concat(d.Tags)
            .Concat(d.Notes);
}
