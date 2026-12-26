using Lxn.Hla.Fom.Internal;

namespace Lxn.Hla.Fom.Model;

/// <summary>The OMT time representation table.</summary>
/// <remarks><c>new FomTime()</c> is the empty block, which a document holds when its source has none.</remarks>
public sealed class FomTime {
    /// <summary>Creates a time representation block.</summary>
    /// <param name="timeStampDataType">The raw timestamp datatype name.</param>
    /// <param name="timeStampSemantics">The raw timestamp semantics.</param>
    /// <param name="lookaheadDataType">The raw lookahead datatype name.</param>
    /// <param name="lookaheadSemantics">The raw lookahead semantics.</param>
    public FomTime(
        string? timeStampDataType = null,
        string? timeStampSemantics = null,
        string? lookaheadDataType = null,
        string? lookaheadSemantics = null) {
        TimeStampDataType = timeStampDataType;
        TimeStampSemantics = timeStampSemantics;
        LookaheadDataType = lookaheadDataType;
        LookaheadSemantics = lookaheadSemantics;
    }

    public string? TimeStampDataType { get; internal set; }
    public string? TimeStampSemantics { get; internal set; }
    public string? LookaheadDataType { get; internal set; }
    public string? LookaheadSemantics { get; internal set; }

    /// <summary>True when all four values are null or empty.</summary>
    public bool IsEmpty =>
        StringChecks.IsNullOrEmpty(TimeStampDataType) && StringChecks.IsNullOrEmpty(LookaheadDataType) &&
        StringChecks.IsNullOrEmpty(TimeStampSemantics) && StringChecks.IsNullOrEmpty(LookaheadSemantics);
}
