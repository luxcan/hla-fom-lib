using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// The wire type of every attribute and parameter of one document, keyed by reference. Built once
/// by <see cref="Resolve"/> and read-only afterwards.
/// </summary>
internal sealed class MemberTypes {
    private readonly Dictionary<FomAttribute, WireType> _attributes;
    private readonly Dictionary<FomParameter, WireType> _parameters;

    private MemberTypes(Dictionary<FomAttribute, WireType> attributes, Dictionary<FomParameter, WireType> parameters) {
        _attributes = attributes;
        _parameters = parameters;
    }

    /// <summary>
    /// Resolves the attributes the object classes declare, then the parameters the interaction
    /// classes declare, each in class pre-order and declaration order, so the member findings come
    /// in that order. Call once every listed datatype is resolved.
    /// </summary>
    public static MemberTypes Resolve(FomDocument document, TypeResolver resolver) {
        var attributes = new Dictionary<FomAttribute, WireType>();
        foreach (var objectClass in document.AllObjectClasses()) {
            foreach (var attribute in objectClass.Attributes) {
                attributes.Add(attribute, resolver.ResolveAttribute(attribute));
            }
        }

        var parameters = new Dictionary<FomParameter, WireType>();
        foreach (var interactionClass in document.AllInteractionClasses()) {
            foreach (var parameter in interactionClass.Parameters) {
                parameters.Add(parameter, resolver.ResolveParameter(parameter));
            }
        }

        return new MemberTypes(attributes, parameters);
    }

    /// <summary>The wire type of <paramref name="attribute"/>; false when the document does not declare it.</summary>
    public bool TryGet(FomAttribute attribute, [NotNullWhen(true)] out WireType? type) => _attributes.TryGetValue(attribute, out type);

    /// <summary>The wire type of <paramref name="parameter"/>; false when the document does not declare it.</summary>
    public bool TryGet(FomParameter parameter, [NotNullWhen(true)] out WireType? type) => _parameters.TryGetValue(parameter, out type);
}
