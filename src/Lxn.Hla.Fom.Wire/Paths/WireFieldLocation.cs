namespace Lxn.Hla.Fom.Wire;

/// <summary>Where a field path lands: its type and static offset. Immutable, so any number of threads may read it at once.</summary>
public sealed class WireFieldLocation {
    internal WireFieldLocation(string path, WireType type, int offset) {
        Path = path;
        Type = type;
        Offset = offset;
    }

    /// <summary>The path as resolved, root name included when one was given.</summary>
    public string Path { get; }

    /// <summary>The type at that location: a field's type, an element type, the discriminant type or a payload type.</summary>
    public WireType Type { get; }

    /// <summary>
    /// The static offset from the start of the value. A location whose offset depends on the data
    /// is reported as WIRE4008 instead.
    /// </summary>
    public int Offset { get; }
}
