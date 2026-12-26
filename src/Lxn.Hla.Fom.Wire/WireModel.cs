using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// The datatypes and members of one document resolved once into wire types. Immutable after
/// <see cref="Create"/>: all resolution is eager, so concurrent reads need no locks.
/// </summary>
/// <remarks>
/// The HLA 1.3 and RPR conventions are always on; each type shows what it rests on through
/// <see cref="WireType.Assumptions"/>. The same document always gives the same types, in the same
/// order, with the same findings.
/// </remarks>
public sealed class WireModel {
    private readonly FomDocument _document;
    private readonly Dictionary<FomDataType, WireType> _byDataType;
    private readonly MemberTypes _memberTypes;

    private WireModel(
        FomDocument document,
        IReadOnlyList<WireType> types,
        Dictionary<FomDataType, WireType> byDataType,
        MemberTypes memberTypes,
        IReadOnlyList<WireFinding> findings) {
        _document = document;
        _byDataType = byDataType;
        _memberTypes = memberTypes;
        Types = types;
        Findings = findings;
        HasErrors = findings.Any(finding => finding.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Model findings (WIRE1001 to WIRE1009), with no offset or length. Ordered first by the type
    /// each is about, in <see cref="Types"/> order, then the member findings, in class pre-order
    /// (object classes, then interaction classes) and declaration order. A catalogue type (MIM or
    /// HLA 1.3 primitive) that no document datatype or member uses raises none. Never null.
    /// </summary>
    public IReadOnlyList<WireFinding> Findings { get; }

    /// <summary>True when any finding in <see cref="Findings"/> is an error, which means some type the document uses is unresolved.</summary>
    public bool HasErrors { get; }

    /// <summary>
    /// Every named resolved type: the document's own datatypes in <c>AllDataTypes()</c> order, then
    /// the MIM catalogue, then the HLA 1.3 primitives (HLA 1.3 and unknown-standard documents only),
    /// skipping names an earlier entry hides (ignoring case).
    /// </summary>
    public IReadOnlyList<WireType> Types { get; }

    /// <summary>
    /// Resolves every datatype the document defines, every MIM catalogue type, for HLA 1.3 and
    /// unknown-standard documents the HLA 1.3 primitives, and every attribute and parameter the
    /// document's classes declare.
    /// </summary>
    /// <param name="document">The loaded document.</param>
    /// <returns>The model. Never throws on content: problems become <see cref="Findings"/> and <see cref="WireUnresolvedType"/> instances.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="document"/> is null.</exception>
    public static WireModel Create(FomDocument document) {
        Guard.NotNull(document);

        var listed = ListedDataTypes(document);
        var resolver = new TypeResolver(document);
        var types = new List<WireType>(listed.Count);
        var byDataType = new Dictionary<FomDataType, WireType>(listed.Count);
        var order = new Dictionary<FomDataType, int>(listed.Count);
        foreach (var dataType in listed) {
            var type = resolver.Resolve(dataType);
            order.Add(dataType, types.Count);
            types.Add(type);
            byDataType.Add(dataType, type);
        }

        foreach (var dataType in listed.Where(dataType => dataType.Origin == FomDataTypeOrigin.Document)) {
            resolver.MarkUsed(dataType);
        }

        var memberTypes = MemberTypes.Resolve(document, resolver);
        var findings = resolver.Findings(dataType => order.TryGetValue(dataType, out var index) ? index : int.MaxValue);
        return new WireModel(document, new ReadOnlyCollection<WireType>(types), byDataType, memberTypes, new ReadOnlyCollection<WireFinding>(findings));
    }

    /// <summary>Looks a datatype up as <see cref="FomDocument.TryResolveDataType"/> does: ignoring case; document, MIM, HLA 1.3 primitives.</summary>
    /// <remarks>
    /// The types the IEEE 1516-2025 MIM adds are resolved where a member or datatype refers to them, but are
    /// not found here and not in <see cref="Types"/>.
    /// </remarks>
    /// <param name="dataTypeName">The datatype name as referenced.</param>
    /// <param name="type">
    /// The wire type, or null. A name that is defined but cannot be laid out gives a <see cref="WireUnresolvedType"/>.
    /// </param>
    /// <returns>False for an empty, NA or undefined name, and for a type only the IEEE 1516-2025 MIM adds.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="dataTypeName"/> is null.</exception>
    public bool TryGetType(string dataTypeName, [NotNullWhen(true)] out WireType? type) {
        Guard.NotNull(dataTypeName);

        type = null;
        return !StandardDataTypes.IsNotApplicable(dataTypeName)
               && _document.TryResolveDataType(dataTypeName, out var dataType)
               && _byDataType.TryGetValue(dataType, out type);
    }

    /// <summary>
    /// The wire type of the attribute's value: its datatype, or a synthesised array when an HLA 1.3
    /// cardinality changes it (<c>"X[]"</c> for <c>0+</c>, <c>1+</c> and other open counts, <c>"X[n]"</c>
    /// for a fixed count other than one). O(1).
    /// </summary>
    /// <param name="attribute">An attribute one of the document's object classes declares.</param>
    /// <param name="type">
    /// The wire type, or null. An attribute with no datatype (an HLA 1.3 <c>.fed</c> read without its
    /// <c>.omt</c>) or with datatype NA gives a <see cref="WireUnresolvedType"/> whose Reason is
    /// NoTypeInformation or NotApplicable.
    /// </param>
    /// <returns>
    /// False only when the attribute is not part of this model's document. Attributes are matched by
    /// reference, so an attribute of a second load of the same FOM returns false.
    /// </returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="attribute"/> is null.</exception>
    public bool TryGetMemberType(FomAttribute attribute, [NotNullWhen(true)] out WireType? type) {
        Guard.NotNull(attribute);

        return _memberTypes.TryGet(attribute, out type);
    }

    /// <summary>
    /// The wire type of the parameter's value: its datatype, or a synthesised array when an HLA 1.3
    /// cardinality changes it (<c>"X[]"</c> for <c>0+</c>, <c>1+</c> and other open counts, <c>"X[n]"</c>
    /// for a fixed count other than one). O(1).
    /// </summary>
    /// <param name="parameter">A parameter one of the document's interaction classes declares.</param>
    /// <param name="type">
    /// The wire type, or null. A parameter with no datatype (an HLA 1.3 <c>.fed</c> read without its
    /// <c>.omt</c>) or with datatype NA gives a <see cref="WireUnresolvedType"/> whose Reason is
    /// NoTypeInformation or NotApplicable.
    /// </param>
    /// <returns>
    /// False only when the parameter is not part of this model's document. Parameters are matched by
    /// reference, so a parameter of a second load of the same FOM returns false.
    /// </returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="parameter"/> is null.</exception>
    public bool TryGetMemberType(FomParameter parameter, [NotNullWhen(true)] out WireType? type) {
        Guard.NotNull(parameter);

        return _memberTypes.TryGet(parameter, out type);
    }

    /// <summary>
    /// The datatypes <see cref="Types"/> lists, in its order: each source's datatypes in
    /// <c>AllDataTypes()</c> order, a name an earlier entry already took (ignoring case) skipped.
    /// </summary>
    private static List<FomDataType> ListedDataTypes(FomDocument document) {
        var sources = new List<FomDataTypeTables> { document.DataTypes, StandardDataTypes.Mim };
        if (document.Standard is FomStandard.Hla13 or FomStandard.Unknown) {
            sources.Add(StandardDataTypes.Hla13Primitives);
        }

        var taken = new HashSet<string>(NameComparison.Comparer);
        var listed = new List<FomDataType>();
        foreach (var dataType in sources.SelectMany(source => source.AllDataTypes())) {
            if (taken.Add(dataType.Name)) {
                listed.Add(dataType);
            }
        }

        return listed;
    }
}
