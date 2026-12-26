using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Merging;

/// <summary>
/// Answers whether a FOM stands on its own, or is a module still missing the ones it was written
/// against.
/// </summary>
/// <remarks>
/// <para>
/// The obvious check — read each module's <c>&lt;reference&gt;</c> dependency entries and confirm
/// they are all present — does not work. The identification strings are free text and match nothing:
/// a module may name its base module while the merged FOM that does satisfy it is filed under a
/// completely different name.
/// </para>
/// <para>
/// Datatypes answer it properly. Every attribute and parameter names the type it carries, and a name
/// with no definition behind it is a fact about the document rather than an inference about the
/// author's intent — it needs no matching, and it names what to go and find. A module
/// loaded alone reaches for types it cannot resolve; adding its base module resolves them.
/// </para>
/// <para>
/// The check is deliberately one-sided. A type defined and never used is not a problem — a base
/// module carries plenty that only its extensions reach for — so nothing is reported for it.
/// </para>
/// <para>
/// A reference is resolved against the document, then against <see cref="StandardDataTypes.Mim"/>
/// (and <see cref="StandardDataTypes.Mim2025Additions"/> for IEEE 1516-2025), ignoring case: every federation loads the standard MIM whether or not anything asks for it, so a
/// FOM that uses <c>HLAunicodeString</c> is not missing a module. Only names the MIM really defines
/// count; an <c>HLA</c> prefix alone does not.
/// </para>
/// <para>
/// Each datatype used but defined nowhere is one <see cref="FomDiagnosticCodes.DataTypeNotDefined"/>
/// warning: a warning, because loading one module alone is legitimate.
/// </para>
/// </remarks>
internal static class FomCompleteness {
    /// <summary>
    /// Placeholders, besides <see cref="StandardDataTypes.IsNotApplicable"/>'s <c>NA</c> and
    /// <c>N/A</c>, that mean "no datatype here" rather than naming one.
    /// </summary>
    /// <remarks>
    /// Real FOMs write a placeholder into <c>dataType</c> where the field does not apply,
    /// often <c>NA</c>. Treating one as a type name would report every FOM that does it as missing a
    /// module called NA.
    /// </remarks>
    private static readonly HashSet<string> OtherPlaceholders =
        new(new[] { "-", "--", "none", "n.a." }, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Checks that every datatype the document reaches for is defined in it or in the standard MIM.
    /// </summary>
    /// <param name="document">The document to check, normally the result of a module merge.</param>
    /// <returns>
    /// One warning per datatype used but defined nowhere, the most used first, then by name
    /// (ordinal). Spellings that differ only in case are one datatype. Its subject is the datatype
    /// name as first referenced, and its related elements are the qualified names of every element
    /// that uses it, in any spelling, in document order. Empty when the document is
    /// complete or is not checked: HLA 1.3, documents of unknown standard, and failed loads.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public static IReadOnlyList<FomDiagnostic> Check(FomDocument document) {
        Guard.NotNull(document);

        // Judged on the standard, not on whether a datatype table happens to be present. A 1.3 FED
        // loaded with its OMT does carry one — its datatype tables are not empty — but the types
        // its attributes name are prose the OMT wrote ("float", "unsigned integer"), not references
        // to the definitions beside them. Every one would report as missing, for a pair that is
        // in fact as complete as HLA 1.3 gets.
        if (document.Standard is FomStandard.Hla13 or FomStandard.Unknown || IsFailedLoad(document)) {
            return Array.Empty<FomDiagnostic>();
        }

        // Datatype names match ignoring case, as every datatype lookup in the model does.
        var defined = new HashSet<string>(
            document.DataTypes.AllDataTypes().Select(t => t.Name), StringComparer.OrdinalIgnoreCase);

        // Missing names group by the same rule, so two spellings of one type are one warning, keyed
        // by the spelling seen first.
        var uses = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var reference in References(document)) {
            var dataType = reference.DataType;
            if (IsPlaceholder(dataType) || defined.Contains(dataType) || StandardDataTypes.TryGetMimDataType(dataType, document.Standard, out _)) {
                continue;
            }

            if (!uses.TryGetValue(dataType, out var users)) {
                users = new List<string>();
                uses[dataType] = users;
            }

            users.Add(reference.User);
        }

        return uses
            .OrderByDescending(pair => pair.Value.Count)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => NotDefined(pair.Key, pair.Value))
            .ToList();
    }

    /// <summary>The warning for one datatype used by <paramref name="users"/> and defined nowhere.</summary>
    private static FomDiagnostic NotDefined(string dataType, List<string> users) {
        var count = users.Count.ToString(CultureInfo.InvariantCulture);
        var elements = users.Count == 1 ? "element" : "elements";
        return FomDiagnostic.Create(
            FomDiagnosticCodes.DataTypeNotDefined,
            DiagnosticSeverity.Warning,
            $"Datatype '{dataType}' is used by {count} {elements} but defined nowhere.",
            subject: dataType,
            relatedElements: users);
    }

    /// <summary>
    /// True for a document that has errors and nothing in it: a file whose standard was detected
    /// but that could not be read. Checking it would call an empty document complete.
    /// </summary>
    private static bool IsFailedLoad(FomDocument document) =>
        document.HasErrors
        && document.ObjectClasses.Count == 0
        && document.InteractionClasses.Count == 0
        && document.DataTypes.IsEmpty;

    private static bool IsPlaceholder(string dataType) =>
        StandardDataTypes.IsNotApplicable(dataType) || OtherPlaceholders.Contains(dataType);

    /// <summary>Every datatype reference in the document, with the qualified name of the element that makes it.</summary>
    private static IEnumerable<DataTypeReference> References(FomDocument document) {
        foreach (var objectClass in document.AllObjectClasses()) {
            foreach (var attribute in objectClass.Attributes) {
                if (!StringChecks.IsNullOrWhiteSpace(attribute.DataType)) {
                    yield return new DataTypeReference(attribute.DataType!, $"{objectClass.QualifiedName}.{attribute.Name}");
                }
            }
        }

        foreach (var interaction in document.AllInteractionClasses()) {
            foreach (var parameter in interaction.Parameters) {
                if (!StringChecks.IsNullOrWhiteSpace(parameter.DataType)) {
                    yield return new DataTypeReference(parameter.DataType!, $"{interaction.QualifiedName}.{parameter.Name}");
                }
            }
        }

        // Datatypes are references in their own right: a module can define a record whose fields are
        // typed by something only another module defines, and leaving those out would call such a
        // document complete while it could not be encoded. The same holds for an array's element
        // type, a simple or enumerated type's representation, and a variant record's discriminant
        // and alternatives.
        foreach (var record in document.DataTypes.FixedRecordDataTypes) {
            foreach (var field in record.Fields) {
                if (!StringChecks.IsNullOrWhiteSpace(field.DataType)) {
                    yield return new DataTypeReference(field.DataType!, $"{record.Name}.{field.Name}");
                }
            }
        }

        foreach (var array in document.DataTypes.ArrayDataTypes) {
            if (!StringChecks.IsNullOrWhiteSpace(array.DataType)) {
                yield return new DataTypeReference(array.DataType!, array.Name);
            }
        }

        foreach (var simple in document.DataTypes.SimpleDataTypes) {
            if (!StringChecks.IsNullOrWhiteSpace(simple.Representation)) {
                yield return new DataTypeReference(simple.Representation!, simple.Name);
            }
        }

        foreach (var enumerated in document.DataTypes.EnumeratedDataTypes) {
            if (!StringChecks.IsNullOrWhiteSpace(enumerated.Representation)) {
                yield return new DataTypeReference(enumerated.Representation!, enumerated.Name);
            }
        }

        foreach (var variant in document.DataTypes.VariantRecordDataTypes) {
            if (!StringChecks.IsNullOrWhiteSpace(variant.DataType)) {
                yield return new DataTypeReference(variant.DataType!, variant.Name);
            }

            foreach (var alternative in variant.Alternatives) {
                if (!StringChecks.IsNullOrWhiteSpace(alternative.DataType)) {
                    yield return new DataTypeReference(alternative.DataType!, $"{variant.Name}.{alternative.Name}");
                }
            }
        }
    }

    /// <summary>One datatype reference and the qualified name of the element that makes it.</summary>
    private readonly struct DataTypeReference {
        public DataTypeReference(string dataType, string user) {
            DataType = dataType.Trim();
            User = user;
        }

        public string DataType { get; }

        public string User { get; }
    }
}
