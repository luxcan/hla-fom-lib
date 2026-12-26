using System.Collections.Generic;
using System.Linq;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Wire;

/// <summary>A decoded value tree with its findings. Immutable, so any number of threads may read it at once.</summary>
public sealed class WireDecodeResult {
    internal WireDecodeResult(WireValue value, IReadOnlyList<WireFinding> findings, int consumedLength) {
        Value = value;
        Findings = findings;
        HasErrors = findings.Any(finding => finding.Severity == DiagnosticSeverity.Error);
        ConsumedLength = consumedLength;
    }

    /// <summary>The root value; never null. After a stop, the item where decoding stopped is an opaque node reaching the end of the range.</summary>
    public WireValue Value { get; }

    /// <summary>Decode findings (WIRE2xxx, WIRE3xxx) in walk order, which rises with offset. Never null.</summary>
    public IReadOnlyList<WireFinding> Findings { get; }

    /// <summary>True when any finding is an error.</summary>
    public bool HasErrors { get; }

    /// <summary>
    /// The octets the value occupies according to the data: the range's count minus the trailing
    /// octets (WIRE2002); after a stop, the whole range.
    /// </summary>
    public int ConsumedLength { get; }
}
