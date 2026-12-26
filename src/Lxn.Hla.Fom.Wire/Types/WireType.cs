using System.Diagnostics.CodeAnalysis;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire.Internal;
using Lxn.Hla.Fom.Wire.Layout;
using Lxn.Hla.Fom.Wire.Paths;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// The common base of every resolved type, so callers can switch once on <see cref="Kind"/> or on the class.
/// </summary>
/// <remarks>
/// Built by <see cref="WireModel.Create"/> and immutable afterwards, so any number of threads may
/// read it at once. Only Wire derives from it.
/// </remarks>
public abstract class WireType {
    private protected WireType(
        string name,
        FomDataType? dataType,
        int? fixedSize,
        int minimumSize,
        int boundary,
        string signature,
        WireAssumptions assumptions,
        bool isResolved,
        int itemsBelow = 0,
        int variableSizeMultiple = Placement.MaximumMultiple) {
        Name = name;
        DataType = dataType;
        FixedSize = fixedSize;
        MinimumSize = minimumSize;
        Boundary = boundary;
        Signature = signature;
        Assumptions = assumptions;
        IsResolved = isResolved;
        ItemsBelow = itemsBelow;
        SizeMultiple = fixedSize is { } size ? Placement.MultipleOf(size) : variableSizeMultiple;
    }

    /// <summary>
    /// The FOM datatype name as defined, a synthesised name for an HLA 1.3 member or component array
    /// (<c>"X[]"</c>, <c>"X[4]"</c>), or the referenced name for an undefined type; for a member with
    /// datatype NA, the NA text as written; for a member with no datatype, the empty string.
    /// </summary>
    public string Name { get; }

    /// <summary>Which subclass this is.</summary>
    public abstract WireTypeKind Kind { get; }

    /// <summary>The source definition; null for synthesised types and for undefined names.</summary>
    public FomDataType? DataType { get; }

    /// <summary>
    /// The encoded size in octets when it does not depend on the data (no padding after the last
    /// field or element); null for counted and length-from-buffer arrays, variants, unresolved types
    /// and anything containing them.
    /// </summary>
    public int? FixedSize { get; }

    /// <summary>
    /// A lower bound on the octets a value takes, assuming every padding run that would precede nothing
    /// is absent (R13): a counted array 4, a length-from-buffer array or null-terminated list 0, a variant its discriminant's
    /// size (and its payload size field, where it has one), an unresolved type 0, a record or fixed array the sum of its parts' minimums with the padding between them. Exact
    /// (the fewest octets without a TooShort finding) for a value with no variant or counted array before
    /// another item; where one is followed by something, the padding up to its payload or first element
    /// is required, so such a value can need more.
    /// </summary>
    public int MinimumSize { get; }

    /// <summary>
    /// The natural octet boundary, at least 1 (rules R2 to R9). An HLA 1.3 complex type, and an array an
    /// HLA 1.3 cardinality makes, place their parts exactly as listed, not by this boundary.
    /// </summary>
    public int Boundary { get; }

    /// <summary>
    /// The name-blind shape of the wire format, computed at <see cref="WireModel.Create"/> (grammar in
    /// docs/wire-design.md, "Signatures"); for example <c>"{f64be*3}"</c>. Equal signatures mean the
    /// same wire format, in either HLA generation: a part that an HLA 1.3 type leaves off its boundary is marked. Deterministic: the same definition always gives the same text, which is
    /// stable within a minor version.
    /// </summary>
    public string Signature { get; }

    /// <summary>The conventions and unverified rules this type's layout rests on, combined over every type reachable from it.</summary>
    public WireAssumptions Assumptions { get; }

    /// <summary>False if this type or any type reachable from it is a <see cref="WireUnresolvedType"/>.</summary>
    public bool IsResolved { get; }

    /// <summary>
    /// The static location of a field path in a value of this type (grammar in docs/wire-design.md,
    /// "Field paths and choices").
    /// </summary>
    /// <param name="rootName">
    /// The root name the path's first segment must be, ignoring case (the member-first form,
    /// <c>"Spatial.WorldLocation.X"</c>); null for a path relative to this type, where <c>""</c> is the root.
    /// </param>
    /// <param name="path">The field path.</param>
    /// <param name="choices">Variant alternatives and array counts keyed by path; null for none.</param>
    /// <param name="location">The location, or null.</param>
    /// <param name="error">Otherwise a WIRE4xxx finding with no offset, at the path reached so far.</param>
    /// <returns>True when the path has a static location.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TryResolvePath(
        string? rootName,
        string path,
        WireChoices? choices,
        [NotNullWhen(true)] out WireFieldLocation? location,
        [NotNullWhen(false)] out WireFinding? error) {
        Guard.NotNull(path);

        return PathResolver.TryResolve(this, rootName, path, choices ?? WireChoices.Empty, out location, out error);
    }

    /// <summary>
    /// The size of a whole value of this type given the chosen alternatives and array counts.
    /// Fails with WIRE4006 or WIRE4007 for a variant without a usable
    /// choice, WIRE4009 for an array whose count is not fixed, or a null-terminated string, without a count, WIRE4010 for an
    /// unresolved part, and WIRE4005 when the counts given make the value larger than
    /// <see cref="int.MaxValue"/> octets.
    /// </summary>
    /// <param name="rootName">The path of the value itself, which the keys of <paramref name="choices"/> start with; null for <c>""</c>.</param>
    /// <param name="choices">Variant alternatives and array counts keyed by path; null for none.</param>
    /// <param name="size">The size in octets, or 0.</param>
    /// <param name="error">Otherwise a WIRE4xxx finding with no offset.</param>
    /// <returns>True when the size is known.</returns>
    public bool TryGetEncodedSize(string? rootName, WireChoices? choices, out int size, [NotNullWhen(false)] out WireFinding? error) =>
        EncodedSize.TryCompute(this, rootName ?? "", choices ?? WireChoices.Empty, out size, out error);

    /// <summary>
    /// The items a walk visits inside a value of this type, the value itself not counted, when every
    /// counted or length-from-buffer array in it is empty and every variant takes its largest
    /// alternative (<see cref="WalkItems"/>); saturated just past <see cref="WalkItems.Limit"/>. Exact
    /// for a type of fixed size. The model does not lay out a type above the limit.
    /// </summary>
    internal int ItemsBelow { get; }

    /// <summary>
    /// The largest power of two (at most <see cref="Placement.MaximumMultiple"/>) that divides the size of
    /// every value of this type. Unresolved parts do not lower it, since nothing is claimed about them.
    /// </summary>
    internal int SizeMultiple { get; }

    /// <summary>
    /// True when a value of this type takes every remaining octet of its region: a length-from-buffer
    /// array, or a record or variant that ends in one. Such a type is laid out only in tail position.
    /// </summary>
    internal virtual bool TakesRemainder => false;

    /// <summary>For example <c>"HLAfloat64BE (Scalar, boundary 8)"</c>. For debugging only, with no wording contract.</summary>
    public override string ToString() => $"{Name} ({Kind}, boundary {Boundary})";
}
