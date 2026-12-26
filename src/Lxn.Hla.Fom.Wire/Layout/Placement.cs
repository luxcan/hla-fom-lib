using System;

namespace Lxn.Hla.Fom.Wire.Layout;

/// <summary>
/// What is known of a position in a record, whatever the data: the position modulo a power of two.
/// It tells which fields of a packed record start on their natural boundary in every value, so
/// <see cref="WireType.Signature"/> can mark the others.
/// </summary>
internal struct Placement {
    /// <summary>The largest power of two tracked: that of a position or size every power of two divides, such as 0.</summary>
    public const int MaximumMultiple = 1 << 30;

    private int _modulus;
    private int _residue;

    /// <summary>The start of a record.</summary>
    public static Placement Start => new() { _modulus = MaximumMultiple };

    /// <summary>The largest power of two that divides the position in every value.</summary>
    public readonly int Multiple => _residue == 0 ? _modulus : MultipleOf(_residue);

    /// <summary>The largest power of two that divides <paramref name="size"/>, at most <see cref="MaximumMultiple"/>.</summary>
    public static int MultipleOf(int size) => size == 0 ? MaximumMultiple : Math.Min(size & -size, MaximumMultiple);

    /// <summary>True when the position is a multiple of <paramref name="boundary"/> in every value.</summary>
    public readonly bool IsOn(int boundary) => Multiple >= boundary;

    /// <summary>Steps over the padding up to a multiple of <paramref name="boundary"/>.</summary>
    public void PadTo(int boundary) {
        if (_modulus < boundary) {
            _modulus = boundary;
            _residue = 0;
            return;
        }

        _residue = (int)(Alignment.Pad(_residue, boundary) % _modulus);
    }

    /// <summary>Steps over a value of <paramref name="type"/>.</summary>
    public void Skip(WireType type) {
        if (type.FixedSize is { } size) {
            _residue = (int)(((long)_residue + size) % _modulus);
            return;
        }

        _modulus = Math.Min(_modulus, type.SizeMultiple);
        _residue %= _modulus;
    }
}
