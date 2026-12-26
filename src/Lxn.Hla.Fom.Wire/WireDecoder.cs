using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Lxn.Hla.Fom.Wire.Decoding;
using Lxn.Hla.Fom.Wire.Internal;

namespace Lxn.Hla.Fom.Wire;

/// <summary>
/// Decodes or validates octets against a <see cref="WireType"/>, with the layout rules the type was
/// built by. Stateless and thread-safe. Never throws on content: bad octets become findings.
/// </summary>
/// <remarks>
/// <para>
/// Recoverable findings (non-zero padding, an enumeration value not in the FOM, a count outside the
/// cardinality, invalid string data, a byte order mark, a missing string terminator, absent final padding,
/// a declared enumerator with no alternative and nothing but zeros after it, trailing octets) let the walk go on. Unrecoverable ones (TooShort, NegativeCount, CountExceedsRemaining,
/// PartialElement, PayloadSizeMismatch, NoMatchingAlternative unless the payload's size is stated, UnresolvedType, LimitExceeded) stop it: the item where it
/// stopped becomes one opaque value to the end of the range, and no TrailingBytes finding follows.
/// </para>
/// <para>
/// Every count is checked against the octets that remain before anything is allocated for it, and
/// at most 1,048,576 items (fields, array elements, discriminants and payloads, those of no octets
/// included) are walked per call below the root (WIRE2010 beyond that). Elements of no octets need
/// no octets, so a decode can build that many value nodes from a 4-octet count; validation builds none.
/// </para>
/// <para>
/// Deterministic: the same type and octets always give the same value tree and the same findings,
/// in walk order, which rises with offset. Any number of threads may decode and validate at once,
/// against one shared <see cref="WireModel"/>; each call needs only its own findings collection.
/// </para>
/// </remarks>
public static class WireDecoder {
    /// <summary>Decodes the whole array as one value of <paramref name="type"/>; paths are relative (no root name).</summary>
    /// <param name="type">The value's type, for example from <see cref="WireModel.TryGetMemberType(Lxn.Hla.Fom.Model.FomAttribute, out WireType?)"/>.</param>
    /// <param name="value">The octets.</param>
    /// <returns>The value tree and its findings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="value"/> is null.</exception>
    public static WireDecodeResult Decode(WireType type, byte[] value) {
        Guard.NotNull(type);
        Guard.NotNull(value);

        return Decode(type, value, 0, value.Length, null);
    }

    /// <summary>
    /// Decodes <c>buffer[offset .. offset + count)</c> as one value of <paramref name="type"/>. Copies
    /// the range once, so the tree never references <paramref name="buffer"/>, which the caller may
    /// reuse at once.
    /// </summary>
    /// <param name="type">The value's type.</param>
    /// <param name="buffer">The octets, for example an RTI callback buffer.</param>
    /// <param name="offset">Where the value starts; finding and value offsets are measured from here.</param>
    /// <param name="count">The octets in the value.</param>
    /// <param name="rootName">The first segment of every path (the member-first form), or null for relative paths.</param>
    /// <returns>The value tree and its findings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="buffer"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range does not lie inside <paramref name="buffer"/>.</exception>
    public static WireDecodeResult Decode(WireType type, byte[] buffer, int offset, int count, string? rootName) {
        Guard.NotNull(type);
        Guard.WithinBuffer(buffer, offset, count);

        var copy = new byte[count];
        Buffer.BlockCopy(buffer, offset, copy, 0, count);
        var findings = new List<WireFinding>();
        var walker = new DecodeWalker(copy, 0, count, buildsTree: true, findings);
        try {
            var value = walker.WalkRoot(type, rootName, out var consumedLength);
            return new WireDecodeResult(value!, new ReadOnlyCollection<WireFinding>(findings), consumedLength);
        } finally {
            walker.Release();
        }
    }

    /// <summary>
    /// The same walk as <see cref="Decode(WireType, byte[], int, int, string?)"/> without a value tree:
    /// adds the findings to <paramref name="findings"/>. Nothing is copied, and on well-formed input
    /// nothing is allocated once the calling thread has validated a value as deeply nested (each thread
    /// keeps one small path buffer); otherwise only the findings it adds and their texts.
    /// </summary>
    /// <param name="type">The value's type.</param>
    /// <param name="buffer">The octets.</param>
    /// <param name="offset">Where the value starts; finding offsets are measured from here.</param>
    /// <param name="count">The octets in the value.</param>
    /// <param name="rootName">The first segment of every finding path, or null for relative paths.</param>
    /// <param name="findings">Where the findings are added, in walk order; existing entries are kept.</param>
    /// <returns>True when none of the findings added is an error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/>, <paramref name="buffer"/> or <paramref name="findings"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range does not lie inside <paramref name="buffer"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="findings"/> is read-only.</exception>
    public static bool Validate(WireType type, byte[] buffer, int offset, int count, string? rootName, ICollection<WireFinding> findings) {
        Guard.NotNull(type);
        Guard.NotNull(buffer);
        Guard.NotNull(findings);
        Guard.WithinBuffer(buffer, offset, count);
        if (findings.IsReadOnly) {
            throw new ArgumentException("The findings collection is read-only.", nameof(findings));
        }

        var walker = new DecodeWalker(buffer, offset, count, buildsTree: false, findings);
        try {
            walker.WalkRoot(type, rootName, out _);
            return !walker.HasErrors;
        } finally {
            walker.Release();
        }
    }
}
