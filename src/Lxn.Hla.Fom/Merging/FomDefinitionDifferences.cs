using System;
using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Merging;

/// <summary>
/// Describes how two definitions of one named element differ, one phrase per difference, for the
/// conflicts a module merge reports. An empty list means the two are the same definition.
/// </summary>
/// <remarks>
/// Only what defines the element is compared. Prose — semantics, notes, a basic representation's
/// interpretation and encoding description — may be reworded by a module without changing anything.
/// </remarks>
internal static class FomDefinitionDifferences {
    /// <summary>The table a datatype lives in, as words, e.g. <c>simple datatype</c>.</summary>
    public static string TableOf(FomNode dataType) => dataType switch {
        BasicDataType => "basic data representation",
        SimpleDataType => "simple datatype",
        EnumeratedDataType => "enumerated datatype",
        ArrayDataType => "array datatype",
        FixedRecordDataType => "fixed record datatype",
        VariantRecordDataType => "variant record datatype",
        _ => "datatype",
    };

    /// <summary>
    /// How a restated datatype differs from the earlier definition. A property only one side states
    /// is not a difference: leaving something out is not contradicting it.
    /// </summary>
    /// <remarks>
    /// Both must come from the same table; a cross-table clash is reported by the caller. Names that
    /// match only ignoring case are one datatype, so their spelling is reported as a difference.
    /// </remarks>
    public static List<string> OfDataTypes(FomNode earlier, FomNode later) {
        var differences = new List<string>();
        Stated(differences, "name", earlier.Name, later.Name);

        switch (earlier, later) {
            case (BasicDataType a, BasicDataType b):
                Stated(differences, "size", a.Size, b.Size);
                Stated(differences, "endian", a.Endian, b.Endian);
                break;
            case (SimpleDataType a, SimpleDataType b):
                Stated(differences, "representation", a.Representation, b.Representation);
                Stated(differences, "units", a.Units, b.Units);
                Stated(differences, "resolution", a.Resolution, b.Resolution);
                Stated(differences, "accuracy", a.Accuracy, b.Accuracy);
                break;
            case (EnumeratedDataType a, EnumeratedDataType b):
                Stated(differences, "representation", a.Representation, b.Representation);
                Listed(differences, "enumerators",
                    a.Enumerators.Select(e => $"{e.Name}={e.Values}").ToList(),
                    b.Enumerators.Select(e => $"{e.Name}={e.Values}").ToList());
                break;
            case (ArrayDataType a, ArrayDataType b):
                Stated(differences, "element datatype", a.DataType, b.DataType);
                Stated(differences, "cardinality", a.CardinalityText, b.CardinalityText);
                Stated(differences, "encoding", a.Encoding, b.Encoding);
                break;
            case (FixedRecordDataType a, FixedRecordDataType b):
                Stated(differences, "encoding", a.Encoding, b.Encoding);
                Stated(differences, "include", a.Include, b.Include);
                Listed(differences, "fields",
                    a.Fields.Select(f => $"{f.Name}:{f.DataType}").ToList(),
                    b.Fields.Select(f => $"{f.Name}:{f.DataType}").ToList());
                break;
            case (VariantRecordDataType a, VariantRecordDataType b):
                Stated(differences, "discriminant", a.Discriminant, b.Discriminant);
                Stated(differences, "discriminant datatype", a.DataType, b.DataType);
                Stated(differences, "encoding", a.Encoding, b.Encoding);
                Listed(differences, "alternatives",
                    a.Alternatives.Select(v => $"{v.Enumerator}->{v.Name}:{v.DataType}").ToList(),
                    b.Alternatives.Select(v => $"{v.Enumerator}->{v.Name}:{v.DataType}").ToList());
                break;
        }

        return differences;
    }

    /// <summary>
    /// How a later definition of an object class differs from the first definition that was not
    /// scaffolding, for the IEEE 1516 module-merge rule that such a class must be identical in
    /// every module.
    /// </summary>
    /// <remarks>
    /// Strict: a property one side leaves unstated differs from one the other side states.
    /// Attributes are matched by name; their order does not matter, nor do dimension lists' order.
    /// Two stated, different member datatypes are left out: the merge reports each of those as a
    /// conflict of its own, and one discrepancy should be counted once.
    /// </remarks>
    public static List<string> OfObjectClasses(FomObjectClass earlier, FomObjectClass later) {
        var differences = new List<string>();
        Exact(differences, "sharing", earlier.Sharing, later.Sharing);
        Members(differences, "attribute", earlier.Attributes, later.Attributes, (prefix, a, b) => {
            MemberDataType(differences, prefix, a.DataType, b.DataType);
            Exact(differences, prefix + "update type", a.UpdateType, b.UpdateType);
            Exact(differences, prefix + "update condition", a.UpdateCondition, b.UpdateCondition);
            Exact(differences, prefix + "ownership", a.Ownership, b.Ownership);
            Exact(differences, prefix + "sharing", a.Sharing, b.Sharing);
            Exact(differences, prefix + "transportation", a.Transportation, b.Transportation);
            Exact(differences, prefix + "order", a.Order, b.Order);
            Dimensions(differences, prefix + "dimensions", a.Dimensions, b.Dimensions);
        });
        return differences;
    }

    /// <summary>The interaction-class counterpart of <see cref="OfObjectClasses"/>.</summary>
    public static List<string> OfInteractionClasses(FomInteractionClass earlier, FomInteractionClass later) {
        var differences = new List<string>();
        Exact(differences, "sharing", earlier.Sharing, later.Sharing);
        Exact(differences, "transportation", earlier.Transportation, later.Transportation);
        Exact(differences, "order", earlier.Order, later.Order);
        Dimensions(differences, "dimensions", earlier.Dimensions, later.Dimensions);
        Members(differences, "parameter", earlier.Parameters, later.Parameters, (prefix, a, b) =>
            MemberDataType(differences, prefix, a.DataType, b.DataType));
        return differences;
    }

    /// <summary>
    /// Matches two member lists by name: one missing on either side is a difference, and the
    /// common ones are handed to <paramref name="compare"/> with a prefix naming the member.
    /// </summary>
    private static void Members<T>(
        List<string> differences, string noun, IReadOnlyList<T> earlier, IReadOnlyList<T> later, Action<string, T, T> compare)
        where T : FomNode {
        var laterByName = NameIndex.FirstByName(later);
        var earlierNames = new HashSet<string>(earlier.Select(m => m.Name), StringComparer.Ordinal);

        foreach (var member in earlier) {
            if (laterByName.TryGetValue(member.Name, out var counterpart)) {
                compare($"{noun} '{member.Name}' ", member, counterpart);
            } else {
                differences.Add($"{noun} '{member.Name}' missing");
            }
        }

        foreach (var member in later.Where(m => !earlierNames.Contains(m.Name))) {
            differences.Add($"{noun} '{member.Name}' added");
        }
    }

    /// <summary>
    /// Adds a difference when one member's datatype is stated and the other's is not. Two stated,
    /// different datatypes are a member conflict, which the merge reports separately.
    /// </summary>
    private static void MemberDataType(List<string> differences, string prefix, string? earlier, string? later) {
        if (StringChecks.IsNullOrWhiteSpace(earlier) != StringChecks.IsNullOrWhiteSpace(later)) {
            Exact(differences, prefix + "datatype", earlier, later);
        }
    }

    /// <summary>Adds a difference when both sides state a value and the values differ.</summary>
    private static void Stated(List<string> differences, string what, string? earlier, string? later) {
        if (!StringChecks.IsNullOrWhiteSpace(earlier) && !StringChecks.IsNullOrWhiteSpace(later)
            && !string.Equals(earlier, later, StringComparison.Ordinal)) {
            differences.Add($"{what} {Quote(earlier)} then {Quote(later)}");
        }
    }

    /// <summary>Adds a difference when the values differ, counting an unstated value as a value.</summary>
    private static void Exact(List<string> differences, string what, string? earlier, string? later) {
        if (!string.Equals(Normalise(earlier), Normalise(later), StringComparison.Ordinal)) {
            differences.Add($"{what} {Quote(earlier)} then {Quote(later)}");
        }
    }

    /// <summary>Adds a difference when both lists have entries and they are not the same sequence.</summary>
    private static void Listed(List<string> differences, string what, List<string> earlier, List<string> later) {
        if (earlier.Count > 0 && later.Count > 0 && !earlier.SequenceEqual(later, StringComparer.Ordinal)) {
            differences.Add($"{what} [{string.Join(", ", earlier)}] then [{string.Join(", ", later)}]");
        }
    }

    /// <summary>Adds a difference when two dimension lists do not name the same dimensions.</summary>
    private static void Dimensions(List<string> differences, string what, IReadOnlyList<string> earlier, IReadOnlyList<string> later) {
        if (!new HashSet<string>(earlier, StringComparer.Ordinal).SetEquals(later)) {
            differences.Add($"{what} [{string.Join(", ", earlier)}] then [{string.Join(", ", later)}]");
        }
    }

    private static string Normalise(string? value) => StringChecks.IsNullOrWhiteSpace(value) ? "" : value;

    private static string Quote(string? value) =>
        StringChecks.IsNullOrWhiteSpace(value) ? "unstated" : $"'{value}'";
}
