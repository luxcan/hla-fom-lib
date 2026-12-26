using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>Member types: the wire type of an attribute's or parameter's value (docs/wire-design.md, "Resolution", Members).</summary>
internal sealed partial class TypeResolver {
    /// <summary>The wire type of <paramref name="attribute"/>'s value; see <see cref="ResolveMember"/>.</summary>
    public WireType ResolveAttribute(FomAttribute attribute) =>
        ResolveMember($"attribute '{attribute.QualifiedName}'", attribute.Name, attribute.DataType, attribute.Cardinality);

    /// <summary>The wire type of <paramref name="parameter"/>'s value; see <see cref="ResolveMember"/>.</summary>
    public WireType ResolveParameter(FomParameter parameter) =>
        ResolveMember($"parameter '{parameter.QualifiedName}'", parameter.Name, parameter.DataType, parameter.Cardinality);

    /// <summary>
    /// The wire type of a member's value: its datatype, or the array an HLA 1.3 cardinality makes of
    /// it; a list of a record whose only field is optional holds that record with the field present
    /// (<see cref="WithFieldPresent"/>). A blank datatype is unresolved with Reason NoTypeInformation and NA with Reason
    /// NotApplicable, neither raising a finding. Call once every listed datatype is resolved.
    /// </summary>
    /// <param name="member">The member as a message names it, for example <c>attribute 'Vessel.Position'</c>.</param>
    /// <param name="memberName">The member's own name, the root of its value paths; the field path of its findings.</param>
    /// <param name="dataTypeName">The datatype name as written, or null.</param>
    /// <param name="cardinality">The member's cardinality.</param>
    private WireType ResolveMember(string member, string memberName, string? dataTypeName, FomCardinality cardinality) {
        if (string.IsNullOrWhiteSpace(dataTypeName)) {
            var message = _document.Standard == FomStandard.Hla13
                ? $"The {member} has no datatype (an HLA 1.3 .fed read without its .omt); its value is opaque."
                : $"The {member} states no datatype; its value is opaque.";
            return new WireUnresolvedType("", null, WireFindingKind.NoTypeInformation, message);
        }

        if (StandardDataTypes.IsNotApplicable(dataTypeName)) {
            return new WireUnresolvedType(dataTypeName!, null, WireFindingKind.NotApplicable,
                $"The {member} has datatype '{dataTypeName}', so it carries no value to lay out; its value is opaque.");
        }

        var type = ResolveUsed(member, dataTypeName!);
        if (IsPadding(type)) {
            return UnresolvedMember(memberName, type.Name,
                $"The {member} is of padding type '{type.Name}', which is only laid out as a record field; it is not laid out.");
        }

        if (!ChangesShape(cardinality)) {
            return type;
        }

        var counts = OptionalAsRange(cardinality);
        if (counts is { Kind: FomCardinalityKind.Dynamic } or { Kind: FomCardinalityKind.Range, Minimum: 0 or 1, Maximum: null } &&
            WithFieldPresent(type) is { } present) {
            // Values without the field leave no octets, so the list may be empty even for 1+.
            type = present;
            counts = ZeroOrMore;
        }

        if (type is not WireUnresolvedType && _nesting.TryGetValue(type, out var nesting) && nesting >= MaxNesting) {
            return UnresolvedMember(memberName, type.Name,
                $"The {member} has cardinality '{cardinality.Text}' over '{type.Name}', which nests {MaxNesting} levels deep; " +
                $"the array would nest more than {MaxNesting} levels, so it is not laid out.");
        }

        return TryApplyCardinality(type, counts, out var array, out var problem)
            ? array
            : UnresolvedMember(memberName, type.Name, $"The {member} has {problem}; it is not laid out.");
    }

    /// <summary>
    /// The resolved type of the datatype a member names, marked used so the findings about it are
    /// kept; an undefined name is WIRE1001 (once per name) among the member findings.
    /// </summary>
    private WireType ResolveUsed(string member, string dataTypeName) {
        if (!_document.TryResolveDataType(dataTypeName, out var dataType)) {
            return Undefined(null, $"the {member}", dataTypeName);
        }

        // A datatype recorded as nesting too deep is too deep from anywhere; its own unresolved type is what the member holds.
        var type = ResolveAt(dataType, depth: 1);
        MarkUsed(dataType);
        return ReferenceEquals(type, TooDeep) ? _resolved[dataType] : type;
    }

    /// <summary>A member whose type cannot be laid out: WIRE1004 among the member findings, about the member's datatype.</summary>
    private WireUnresolvedType UnresolvedMember(string memberName, string typeName, string message) {
        _findings.Add((null, WireFinding.ForModel(WireFindingKind.UnsupportedConstruct, typeName, message, memberName)));
        return new WireUnresolvedType(typeName, null, WireFindingKind.UnsupportedConstruct, message);
    }
}
