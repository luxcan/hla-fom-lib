namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>What the value of a field that sizes a later list of its record states.</summary>
internal enum CountRule {
    /// <summary>The list's elements.</summary>
    Elements,

    /// <summary>The octets of the whole list, its closing NULL included (RPR FOM 1.0 note 5).</summary>
    Octets,

    /// <summary>The bits of a list of octets (RPR FOM 1.0 note 46).</summary>
    Bits,

    /// <summary>
    /// The order N of a list of (N + 1) * (N + 1) coefficients. The formula is from DIS and RPR FOM 2.0, not
    /// from RPR FOM 1.0; only a field of one octet uses it.
    /// </summary>
    HarmonicOrder,
}
