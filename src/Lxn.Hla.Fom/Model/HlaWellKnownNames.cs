using System;
using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>
/// Names fixed by the HLA standards: the class roots, the MOM sub-root and the delete-privilege
/// attribute, in their IEEE 1516 spelling and their HLA 1.3 spelling, plus a helper that folds the
/// root spellings away.
/// </summary>
/// <remarks>
/// Members are constants so that consumers can alias them in their own constants. Every comparison
/// here is ordinal, because HLA names are case-sensitive identifiers.
/// </remarks>
public static class HlaWellKnownNames {
    /// <summary>The object class root in IEEE 1516.</summary>
    public const string ObjectRoot = "HLAobjectRoot";

    /// <summary>The interaction class root in IEEE 1516.</summary>
    public const string InteractionRoot = "HLAinteractionRoot";

    /// <summary>The delete-privilege attribute every object class has in IEEE 1516.</summary>
    public const string PrivilegeToDelete = "HLAprivilegeToDeleteObject";

    /// <summary>The MOM sub-root under both class roots in IEEE 1516.</summary>
    public const string Manager = "HLAmanager";

    /// <summary>The object class root in HLA 1.3.</summary>
    public const string Hla13ObjectRoot = "ObjectRoot";

    /// <summary>The interaction class root in HLA 1.3.</summary>
    public const string Hla13InteractionRoot = "InteractionRoot";

    /// <summary>The delete-privilege attribute every object class has in HLA 1.3.</summary>
    public const string Hla13PrivilegeToDelete = "privilegeToDelete";

    /// <summary>The MOM sub-root under both class roots in HLA 1.3.</summary>
    public const string Hla13Manager = "Manager";

    /// <summary>
    /// The qualified name below its class root: <c>"HLAobjectRoot.A.B"</c> and <c>"ObjectRoot.A.B"</c>
    /// both give <c>"A.B"</c>, and a root on its own gives <c>""</c>.
    /// </summary>
    /// <param name="qualifiedName">A dotted class name, with or without a root.</param>
    /// <returns>
    /// The name without its leading root segment. Both spellings of both roots (object and
    /// interaction) are stripped, matched ordinally as a whole first segment; a name that does not
    /// start with a root, such as one from an <c>.omt</c>-only document, is returned unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    public static string WithoutRoot(string qualifiedName) {
        Guard.NotNull(qualifiedName);

        return StripRoot(qualifiedName, ObjectRoot, Hla13ObjectRoot)
            ?? StripRoot(qualifiedName, InteractionRoot, Hla13InteractionRoot)
            ?? qualifiedName;
    }

    /// <summary>The name below an object class root; like <see cref="WithoutRoot"/> but blind to the interaction roots.</summary>
    internal static string WithoutObjectRoot(string qualifiedName) =>
        StripRoot(qualifiedName, ObjectRoot, Hla13ObjectRoot) ?? qualifiedName;

    /// <summary>The name below an interaction class root; like <see cref="WithoutRoot"/> but blind to the object roots.</summary>
    internal static string WithoutInteractionRoot(string qualifiedName) =>
        StripRoot(qualifiedName, InteractionRoot, Hla13InteractionRoot) ?? qualifiedName;

    /// <summary>
    /// True when the first segment of <paramref name="pathBelowRoot"/> (a qualified name with its
    /// root already stripped) is either spelling of the MOM sub-root.
    /// </summary>
    internal static bool IsManagementPath(string pathBelowRoot) {
        var dot = pathBelowRoot.IndexOf('.');
        var top = dot < 0 ? pathBelowRoot : pathBelowRoot.Substring(0, dot);
        return string.Equals(top, Manager, StringComparison.Ordinal) || string.Equals(top, Hla13Manager, StringComparison.Ordinal);
    }

    /// <summary>
    /// The name an RTI of <paramref name="standard"/> knows a class by: the root spelling of that
    /// standard, a dot and <paramref name="pathBelowRoot"/>, or the bare root when the path is empty.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException"><paramref name="standard"/> is <see cref="FomStandard.Unknown"/>.</exception>
    internal static string RtiName(FomStandard standard, string pathBelowRoot, string root, string hla13Root) {
        Guard.Defined(standard);
        if (standard == FomStandard.Unknown) {
            throw new ArgumentException("An RTI name needs a known HLA standard; Unknown has no root spelling.", nameof(standard));
        }

        var rootName = standard == FomStandard.Hla13 ? hla13Root : root;
        return pathBelowRoot.Length == 0 ? rootName : rootName + "." + pathBelowRoot;
    }

    /// <summary>
    /// The rest of <paramref name="qualifiedName"/> after a leading <paramref name="root"/> or
    /// <paramref name="hla13Root"/> segment, <c>""</c> when it is the root itself, or null when it
    /// starts with neither.
    /// </summary>
    private static string? StripRoot(string qualifiedName, string root, string hla13Root) =>
        StripSegment(qualifiedName, root) ?? StripSegment(qualifiedName, hla13Root);

    private static string? StripSegment(string qualifiedName, string segment) {
        if (!qualifiedName.StartsWith(segment, StringComparison.Ordinal)) {
            return null;
        }

        if (qualifiedName.Length == segment.Length) {
            return "";
        }

        // "HLAobjectRoot." is not a root followed by a path: it is not a name at all.
        return qualifiedName.Length > segment.Length + 1 && qualifiedName[segment.Length] == '.'
            ? qualifiedName.Substring(segment.Length + 1)
            : null;
    }
}
