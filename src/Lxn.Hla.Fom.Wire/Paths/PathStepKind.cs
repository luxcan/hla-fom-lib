namespace Lxn.Hla.Fom.Wire.Paths;

/// <summary>What one step of a resolved field path moves to.</summary>
internal enum PathStepKind {
    /// <summary>
    /// A part by position: a field of a record, a field of a variant's record payload addressed
    /// directly under the variant, or an element of an array; the step's index is the position.
    /// </summary>
    Part,

    /// <summary>The discriminant of a variant.</summary>
    Discriminant,

    /// <summary>The non-record payload of a variant, addressed by an enumerator name of the chosen alternative.</summary>
    Payload,
}
