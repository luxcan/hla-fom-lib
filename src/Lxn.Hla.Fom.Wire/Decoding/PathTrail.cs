using System;
using System.Globalization;
using System.Text;

namespace Lxn.Hla.Fom.Wire.Decoding;

/// <summary>
/// The field path of the item a decode walk is at, kept as steps and rendered only when a finding
/// or a value node needs the text, so a walk over a well-formed value builds no strings. Renders as
/// <c>FieldPathSyntax.Child</c> and <c>FieldPathSyntax.Element</c> build paths.
/// </summary>
/// <remarks>
/// One trail per thread is reused by the walks on that thread (<see cref="Start"/>), so a walk
/// allocates nothing for its path once the thread has walked a value as deep. A walk can start
/// inside another on the same thread, from the caller's findings collection, so the cached trail
/// is handed out only while no walk holds it; a nested walk gets a trail of its own.
/// </remarks>
internal sealed class PathTrail {
    [ThreadStatic]
    private static PathTrail? s_current;

    private readonly StringBuilder _text = new();
    private Step[] _steps = new Step[16];
    private int _count;
    private bool _inUse;

    private enum StepKind {
        Name,
        Index,
        SignedNumber,
        UnsignedNumber,
    }

    /// <summary>
    /// An empty trail for a new walk, held until <see cref="Release"/>: the calling thread's own, or a
    /// new one when a walk on this thread holds that.
    /// </summary>
    public static PathTrail Start() {
        var cached = s_current ??= new PathTrail();
        var trail = cached._inUse ? new PathTrail() : cached;
        trail._count = 0;
        trail._inUse = true;
        return trail;
    }

    /// <summary>Hands the trail back once its walk is over.</summary>
    public void Release() => _inUse = false;

    /// <summary>Steps to a named item: the root name, a field, a discriminant or a payload's enumerator.</summary>
    public void PushName(string name) => Push(new Step(StepKind.Name, name, 0));

    /// <summary>Steps to element <paramref name="index"/> of an array.</summary>
    public void PushIndex(int index) => Push(new Step(StepKind.Index, null, index));

    /// <summary>
    /// Steps to a payload named by its discriminant value, for a value no enumerator names (an
    /// integer discriminant, or HLAother); the decimal text is rendered only when needed.
    /// </summary>
    public void PushNumber(long value, bool isUnsigned) =>
        Push(new Step(isUnsigned ? StepKind.UnsignedNumber : StepKind.SignedNumber, null, value));

    /// <summary>Steps back to the item that holds the current one.</summary>
    public void Pop() => _count--;

    /// <summary>
    /// The name of the current item's own segment: its name, or a discriminant value's decimal text;
    /// null for an array element and for a root without a name.
    /// </summary>
    public string? Segment() => _count == 0 ? null : NameOf(_steps[_count - 1]);

    /// <summary>The current item's path in the field path grammar; <c>""</c> for a root without a name.</summary>
    public string Render() {
        _text.Clear();
        for (var index = 0; index < _count; index++) {
            var step = _steps[index];
            if (NameOf(step) is { } name) {
                if (_text.Length > 0) {
                    _text.Append('.');
                }

                _text.Append(name);
            } else {
                _text.Append('[').Append(step.Number.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
        }

        return _text.ToString();
    }

    private static string? NameOf(Step step) => step.Kind switch {
        StepKind.Name => step.Name,
        StepKind.SignedNumber => step.Number.ToString(CultureInfo.InvariantCulture),
        StepKind.UnsignedNumber => unchecked((ulong)step.Number).ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private void Push(Step step) {
        if (_count == _steps.Length) {
            Array.Resize(ref _steps, 2 * _steps.Length);
        }

        _steps[_count++] = step;
    }

    /// <summary>One step: a name, an element index, or a discriminant value standing for a name.</summary>
    private readonly struct Step {
        public Step(StepKind kind, string? name, long number) {
            Kind = kind;
            Name = name;
            Number = number;
        }

        public StepKind Kind { get; }

        public string? Name { get; }

        public long Number { get; }
    }
}
