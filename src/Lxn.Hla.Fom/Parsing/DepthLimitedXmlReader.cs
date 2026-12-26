using System.Globalization;
using System.Xml;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// Passes on what another reader reads, and throws an <see cref="XmlException"/> at the first element
/// nested deeper than a limit. No reader setting limits depth.
/// </summary>
internal sealed class DepthLimitedXmlReader : XmlReader, IXmlLineInfo {
    private readonly XmlReader _inner;
    private readonly int _maxDepth;

    /// <param name="inner">The reader to pass on; the caller closes it.</param>
    /// <param name="maxDepth">How many levels of elements may be nested, the root being the first.</param>
    public DepthLimitedXmlReader(XmlReader inner, int maxDepth) {
        _inner = inner;
        _maxDepth = maxDepth;
    }

    public override int AttributeCount => _inner.AttributeCount;

    public override string BaseURI => _inner.BaseURI;

    public override int Depth => _inner.Depth;

    public override bool EOF => _inner.EOF;

    public override bool IsEmptyElement => _inner.IsEmptyElement;

    public override string LocalName => _inner.LocalName;

    public override string NamespaceURI => _inner.NamespaceURI;

    public override XmlNameTable NameTable => _inner.NameTable;

    public override XmlNodeType NodeType => _inner.NodeType;

    public override string Prefix => _inner.Prefix;

    public override ReadState ReadState => _inner.ReadState;

    public override string Value => _inner.Value;

    public int LineNumber => (_inner as IXmlLineInfo)?.LineNumber ?? 0;

    public int LinePosition => (_inner as IXmlLineInfo)?.LinePosition ?? 0;

    public bool HasLineInfo() => _inner is IXmlLineInfo info && info.HasLineInfo();

    public override bool Read() {
        if (!_inner.Read()) {
            return false;
        }

        if (_inner.NodeType == XmlNodeType.Element && _inner.Depth >= _maxDepth) {
            throw new XmlException(
                $"Elements are nested more than {_maxDepth.ToString(CultureInfo.InvariantCulture)} levels deep; '{LocalName}' is the first below the limit.",
                innerException: null,
                LineNumber,
                LinePosition);
        }

        return true;
    }

    public override string? GetAttribute(int i) => _inner.GetAttribute(i);

    public override string? GetAttribute(string name) => _inner.GetAttribute(name);

    public override string? GetAttribute(string name, string? namespaceURI) => _inner.GetAttribute(name, namespaceURI);

    public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);

    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);

    public override bool MoveToAttribute(string name, string? ns) => _inner.MoveToAttribute(name, ns);

    public override bool MoveToElement() => _inner.MoveToElement();

    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();

    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();

    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();

    public override void ResolveEntity() => _inner.ResolveEntity();
}
