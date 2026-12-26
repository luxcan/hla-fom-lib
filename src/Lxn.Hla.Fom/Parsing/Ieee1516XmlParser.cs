using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Lxn.Hla.Fom.Internal;
using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Parsing;

/// <summary>
/// Reads an IEEE 1516 OMT DIF XML document — 1516-2000, 1516-2010 ("HLA Evolved") and
/// 1516-2025 — into the normalised <see cref="FomDocument"/>.
/// </summary>
/// <remarks>
/// The reader is deliberately forgiving, because the DIF is serialised very differently by the
/// tools in the field:
/// <list type="bullet">
/// <item><description>
/// Elements are matched on their <em>local name</em> only, so a document works whether it declares
/// <c>http://standards.ieee.org/IEEE1516-2010</c>, one of the other OMT namespaces, a prefix, or no
/// namespace at all. No namespace URI is ever hard-coded into a lookup.
/// </description></item>
/// <item><description>
/// Every scalar is read through <see cref="Value(XElement,string)"/>, which accepts the property
/// either as an XML attribute (<c>&lt;objectClass name="Aircraft"&gt;</c>) or as a child element
/// (<c>&lt;objectClass&gt;&lt;name&gt;Aircraft&lt;/name&gt;</c>). Both spellings occur in the wild.
/// </description></item>
/// <item><description>
/// Name matching is case-insensitive, which costs nothing here (the OMT vocabulary has no pairs that
/// differ only by case) and tolerates generators that alter capitalisation.
/// </description></item>
/// </list>
/// Content problems, malformed XML included, become <see cref="FomDiagnostic"/> entries. Only a
/// null <c>reader</c> and the reader's own failures throw (see <see cref="IFomParser.Parse"/>).
/// </remarks>
internal sealed class Ieee1516XmlParser : IFomParser {
    /// <summary>Comparison used for every element, attribute and namespace name test.</summary>
    private const StringComparison Cmp = StringComparison.OrdinalIgnoreCase;

    /// <summary>Placeholder used when a named element carries no usable name.</summary>
    private const string UnnamedName = "(unnamed)";

    /// <summary>
    /// How deep a class tree is followed. Real FOM trees are far shallower; without a limit a crafted
    /// or corrupt file could overflow the call stack, which no caller can catch.
    /// </summary>
    private const int MaxClassDepth = 64;

    /// <summary>
    /// How many levels of elements a document may nest, far more than <see cref="MaxClassDepth"/> needs.
    /// Building the document takes time that grows with its depth for every node.
    /// </summary>
    private const int MaxElementDepth = 512;

    /// <summary>The root attribute an IEEE 1516-2000 document names its DTD revision in.</summary>
    internal const string DtdVersionAttribute = "DTDversion";

    /// <summary>The children of <c>&lt;objectModel&gt;</c> the parser reads.</summary>
    private static readonly string[] ModelSections = {
        "modelIdentification", "objects", "interactions", "dimensions", "time", "tags", "synchronizations",
        "transportations", "updateRates", "switches", "notes", "dataTypes",
    };

    /// <summary>The children of <c>&lt;dataTypes&gt;</c> the parser reads: each table, and its entries without the table around them.</summary>
    private static readonly string[] DataTypeTables = {
        "basicDataRepresentations", "basicData", "simpleDataTypes", "simpleData",
        "referenceDataTypes", "referenceDataType", "enumeratedDataTypes", "enumeratedData",
        "arrayDataTypes", "arrayData", "fixedRecordDataTypes", "fixedRecordData",
        "variantRecordDataTypes", "variantRecordData",
    };

    /// <summary>What an IEEE 1516-2025 reference datatype refers to; the model has no property for either.</summary>
    private static readonly string[] ReferenceTargetParts = { "referenceClass", "referencedAttribute" };

    private readonly FomStandard _standard;

    /// <summary>
    /// Creates the parser.
    /// </summary>
    /// <param name="standard">
    /// The standard to report when neither the document's root namespace nor its
    /// <c>DTDversion</c> identifies one. The document is always preferred; this value is only the
    /// fallback and the value returned by <see cref="Standard"/>.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="standard"/> is not <see cref="FomStandard.Ieee1516_2000"/>,
    /// <see cref="FomStandard.Ieee1516_2010"/> or <see cref="FomStandard.Ieee1516_2025"/>.
    /// </exception>
    public Ieee1516XmlParser(FomStandard standard = FomStandard.Ieee1516_2010) {
        if (standard is not (FomStandard.Ieee1516_2000 or FomStandard.Ieee1516_2010 or FomStandard.Ieee1516_2025)) {
            throw new ArgumentOutOfRangeException(nameof(standard), standard, "The XML parser reads only the IEEE 1516 standards.");
        }

        _standard = standard;
    }

    /// <inheritdoc />
    /// <remarks>
    /// This is the configured fallback. The <see cref="FomDocument.Standard"/> of a parsed document
    /// may differ from it, because the standard is detected per file.
    /// </remarks>
    public FomStandard Standard => _standard;

    /// <inheritdoc />
    /// <remarks>
    /// The text is already decoded, so any <c>encoding</c> in the XML declaration is ignored.
    /// </remarks>
    public FomDocument Parse(TextReader reader, string? sourcePath = null) {
        Guard.NotNull(reader);

        // Held as text so that a failed load can be read again, to tell a document with no root
        // element from malformed markup.
        var text = reader.ReadToEnd();
        return Parse(
            () => LoadXml(XmlReader.Create(new StringReader(text), LoadSettings)),
            sourcePath,
            holdsNoElement: () => HoldsNoElement(XmlReader.Create(new StringReader(text), ElementScanSettings)));
    }

    /// <summary>
    /// Reads the document from raw bytes, letting the XML reader pick the encoding from a
    /// byte-order mark or the XML declaration. A declared encoding this runtime does not support
    /// is reported as an error diagnostic unless <paramref name="fallback"/> reads the file another way.
    /// </summary>
    /// <param name="stream">The document bytes; must be seekable for <paramref name="fallback"/> to apply.</param>
    /// <param name="sourcePath">The file the bytes came from.</param>
    /// <param name="fallback">
    /// When the XML reader refuses the bytes as declared, decides whether to read them once more with
    /// another encoding, ignoring the declaration; the diagnostic it supplies says so.
    /// </param>
    internal FomDocument Parse(Stream stream, string? sourcePath = null, XmlDecodingFallback? fallback = null) {
        Guard.NotNull(stream);

        if (!stream.CanSeek) {
            return Parse(() => LoadXml(XmlReader.Create(stream, LoadSettings)), sourcePath);
        }

        var start = stream.Position;
        bool HoldsNoElementFromStart() {
            stream.Position = start;
            return HoldsNoElement(XmlReader.Create(stream, ElementScanSettings));
        }

        if (fallback is null) {
            return Parse(() => LoadXml(XmlReader.Create(stream, LoadSettings)), sourcePath, holdsNoElement: HoldsNoElementFromStart);
        }

        XmlRetry? ChooseRetry(XmlException ex) {
            if (!fallback.TryChooseRetry(IsUnsupportedEncoding(ex), out var encoding, out var note)) {
                return null;
            }

            XDocument LoadIgnoringDeclaration() {
                stream.Position = start;
                using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                return LoadXml(XmlReader.Create(reader, LoadSettings));
            }

            return new XmlRetry(LoadIgnoringDeclaration, note);
        }

        return Parse(() => LoadXml(XmlReader.Create(stream, LoadSettings)), sourcePath, ChooseRetry, HoldsNoElementFromStart);
    }

    /// <summary>A second way to load a document the XML reader refused, and the note that says it was used.</summary>
    private sealed class XmlRetry {
        public XmlRetry(Func<XDocument> load, FomDiagnostic note) {
            Load = load;
            Note = note;
        }

        public Func<XDocument> Load { get; }

        public FomDiagnostic Note { get; }
    }

    /// <param name="load">Loads the document; throws <see cref="XmlException"/> when it cannot.</param>
    /// <param name="sourcePath">The file the document came from.</param>
    /// <param name="chooseRetry">Picks a second way to load a document the XML reader refused, or none.</param>
    /// <param name="holdsNoElement">
    /// Reads the source again after a failed load and says whether it holds no element at all, which
    /// the XML reader reports only as malformed XML. Null when the source cannot be read again.
    /// </param>
    private FomDocument Parse(
        Func<XDocument> load,
        string? sourcePath,
        Func<XmlException, XmlRetry?>? chooseRetry = null,
        Func<bool>? holdsNoElement = null) {
        XDocument xml;
        FomDiagnostic? note = null;
        try {
            xml = load();
        } catch (XmlException ex) {
            var retry = chooseRetry?.Invoke(ex);
            if (retry is null) {
                return LoadFailed(sourcePath, ex, null, holdsNoElement);
            }

            note = retry.Note;
            try {
                xml = retry.Load();
            } catch (XmlException retryEx) {
                return LoadFailed(sourcePath, retryEx, note, holdsNoElement);
            }
        }

        var doc = new FomDocument { SourcePath = sourcePath, Standard = _standard };
        if (note is not null) {
            doc.Diagnostics.Add(note);
        }

        // A document that loads always has a root: the XML reader refuses one without, and
        // LoadFailed tells that case apart.
        var root = xml.Root!;

        var namespaceUri = root.Name.NamespaceName;
        doc.SourceNamespace = Norm(namespaceUri);
        doc.Standard = DetectStandard(namespaceUri, root, doc);

        // The OMT root is <objectModel>. Anything else is an error, but the sections are still
        // worth hunting for: some tools wrap the model in an envelope element.
        var contentRoot = root;
        var deepSearch = false;
        if (!IsNamed(root, "objectModel")) {
            doc.Diagnostics.Add(At(root, FomDiagnosticCodes.XmlRootUnexpected, DiagnosticSeverity.Error,
                $"Expected a root element named 'objectModel' but found '{root.Name.LocalName}'; " +
                "the OMT sections will be searched for anywhere in the document.",
                root.Name.LocalName));

            var nested = root.Descendants().FirstOrDefault(e => IsNamed(e, "objectModel"));
            if (nested is not null) {
                contentRoot = nested;
            } else {
                deepSearch = true;
            }
        }

        var rootPath = contentRoot.Name.LocalName;

        XElement? Section(string localName) => deepSearch
            ? contentRoot.Descendants().FirstOrDefault(e => IsNamed(e, localName))
            : Element(contentRoot, localName);

        var identification = Section("modelIdentification");
        if (identification is null && doc.Standard == FomStandard.Ieee1516_2000) {
            ReadRootIdentification(contentRoot, doc);
        } else {
            ReadModelIdentification(identification, doc, rootPath);
        }

        ReadObjects(Section("objects"), doc, rootPath);
        ReadInteractions(Section("interactions"), doc, rootPath);
        ReadDimensionTable(Section("dimensions"), doc, rootPath);
        ReadTime(Section("time"), doc, rootPath);
        ReadTags(Section("tags"), doc, rootPath);
        ReadSynchronizations(Section("synchronizations"), doc, rootPath);
        ReadTransportations(Section("transportations"), doc, rootPath);
        ReadUpdateRates(Section("updateRates"), doc, rootPath);
        ReadSwitches(Section("switches"), doc, rootPath);
        ReadNotes(Section("notes"), doc, rootPath);
        ReadDataTypes(Section("dataTypes"), doc, rootPath);

        if (!deepSearch) {
            ReportSkippedTables(contentRoot, ModelSections, DiagnosticSeverity.Info, doc, rootPath);
        }

        return doc;
    }

    // ---------------------------------------------------------------- standard detection

    /// <summary>
    /// Maps the root namespace URI, or failing that the root's <c>DTDversion</c>, onto a
    /// <see cref="FomStandard"/>, falling back to the configured standard (with an
    /// <see cref="DiagnosticSeverity.Info"/> diagnostic) when both are unfamiliar.
    /// </summary>
    private FomStandard DetectStandard(string namespaceUri, XElement root, FomDocument doc) {
        var recognised = StandardOfNamespace(namespaceUri);
        if (recognised != FomStandard.Unknown) {
            return recognised;
        }

        if (IsDtd1516_2000(namespaceUri, Attr(root, DtdVersionAttribute)?.Value)) {
            return FomStandard.Ieee1516_2000;
        }

        doc.Diagnostics.Add(At(root, FomDiagnosticCodes.NamespaceNotRecognised, DiagnosticSeverity.Info,
            StringChecks.IsNullOrWhiteSpace(namespaceUri)
                ? $"The root element declares no XML namespace; assuming {Describe(_standard)}."
                : $"Unrecognised root namespace '{namespaceUri}'; assuming {Describe(_standard)}.",
            root.Name.LocalName));

        return _standard;
    }

    /// <summary>
    /// True when a root element is marked as IEEE 1516-2000 by its <c>DTDversion</c>. A recognised
    /// namespace always wins over the attribute.
    /// </summary>
    internal static bool IsDtd1516_2000(string namespaceUri, string? dtdVersion) =>
        StandardOfNamespace(namespaceUri) == FomStandard.Unknown && "1516.2".Equals(Norm(dtdVersion), Cmp);

    /// <summary>The standard a root namespace URI names, or <see cref="FomStandard.Unknown"/>.</summary>
    internal static FomStandard StandardOfNamespace(string namespaceUri) {
        if (namespaceUri.Contains("IEEE1516-2010", Cmp)) {
            return FomStandard.Ieee1516_2010;
        }

        if (namespaceUri.Contains("IEEE1516-2025", Cmp)) {
            return FomStandard.Ieee1516_2025;
        }

        if (namespaceUri.Contains("IEEE1516-2000", Cmp)) {
            return FomStandard.Ieee1516_2000;
        }

        return FomStandard.Unknown;
    }

    /// <summary>Best guess at the standard for a file that could not be opened at all.</summary>
    private FomStandard GuessStandardFromPath(string? sourcePath) {
        if (StringChecks.IsNullOrWhiteSpace(sourcePath)) {
            return _standard;
        }

        var fileName = Path.GetFileName(sourcePath);
        if (fileName.Contains("2025", Cmp)) {
            return FomStandard.Ieee1516_2025;
        }

        if (fileName.Contains("2000", Cmp)) {
            return FomStandard.Ieee1516_2000;
        }

        if (fileName.Contains("2010", Cmp) || fileName.Contains("evolved", Cmp)) {
            return FomStandard.Ieee1516_2010;
        }

        // Nothing in the name to go on: an XML-ish extension means "the standard I was configured
        // for", anything else means the caller handed this parser a file it does not own.
        var extension = Path.GetExtension(sourcePath);
        return extension.Equals(".xml", Cmp) || extension.Equals(".fom", Cmp) ||
               extension.Equals(".fdd", Cmp) || extension.Equals(".omt", Cmp)
            ? _standard
            : FomStandard.Unknown;
    }

    /// <summary>Human label for a standard, for diagnostic messages.</summary>
    private static string Describe(FomStandard standard) => standard switch {
        FomStandard.Hla13 => "HLA 1.3",
        FomStandard.Ieee1516_2000 => "IEEE 1516-2000",
        FomStandard.Ieee1516_2010 => "IEEE 1516-2010 (Evolved)",
        FomStandard.Ieee1516_2025 => "IEEE 1516-2025",
        _ => "Unknown",
    };

    /// <summary>
    /// True when the XML reader rejected the encoding named in the XML declaration, as opposed to
    /// bytes that are invalid in a supported encoding.
    /// </summary>
    private static bool IsUnsupportedEncoding(XmlException ex) =>
        ex.InnerException is NotSupportedException
        || (ex.InnerException is ArgumentException && ex.InnerException is not DecoderFallbackException);

    /// <summary>Settings for loading a document.</summary>
    /// <remarks>
    /// A DTD is allowed, because IEEE 1516-2000 files name theirs in a <c>DOCTYPE</c>, and entities the
    /// document itself declares are expanded. With no resolver, nothing outside the document is ever
    /// opened: an external DTD is skipped and an external entity stands for nothing. The limit is on the
    /// characters entities add to the document, not on the size of what is read from it; going over it is
    /// an <see cref="XmlException"/>.
    /// </remarks>
    private static readonly XmlReaderSettings LoadSettings = new() {
        DtdProcessing = DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = 100_000,
        IgnoreWhitespace = true,
    };

    /// <summary>Loads the document <paramref name="reader"/> reads, keeping line numbers, and closes the reader.</summary>
    private static XDocument LoadXml(XmlReader reader) {
        using (reader) {
            return XDocument.Load(new DepthLimitedXmlReader(reader, MaxElementDepth), LoadOptions.SetLineInfo);
        }
    }

    /// <summary>Settings for reading a source again to see whether it holds any element.</summary>
    /// <remarks>
    /// Fragment conformance, so the reader reaches the end of a document with no root element instead
    /// of throwing. A fragment cannot hold a DTD, so one is prohibited here, unlike in <see cref="LoadSettings"/>.
    /// </remarks>
    private static readonly XmlReaderSettings ElementScanSettings = new() {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
    };

    /// <summary>
    /// True when <paramref name="reader"/> reaches the end having met nothing but an XML declaration,
    /// comments, processing instructions and whitespace: an empty file counts, plain text does not.
    /// </summary>
    private static bool HoldsNoElement(XmlReader reader) {
        using (reader) {
            try {
                while (reader.Read()) {
                    if (reader.NodeType is not (XmlNodeType.XmlDeclaration or XmlNodeType.Comment
                        or XmlNodeType.ProcessingInstruction or XmlNodeType.Whitespace)) {
                        return false;
                    }
                }

                return true;
            } catch (XmlException) {
                // Markup that is broken before any element is malformed XML, not a missing root.
                return false;
            }
        }
    }

    /// <summary>The empty document for XML that could not be loaded, after any <paramref name="note"/>.</summary>
    private FomDocument LoadFailed(string? sourcePath, XmlException ex, FomDiagnostic? note, Func<bool>? holdsNoElement) {
        int? line = ex.LineNumber > 0 ? ex.LineNumber : null;
        int? column = line is not null && ex.LinePosition > 0 ? ex.LinePosition : null;

        // Otherwise malformed markup, bytes invalid in the document's encoding, or a document over the entity or depth limit.
        var error = IsUnsupportedEncoding(ex)
            ? FomDiagnostic.Create(FomDiagnosticCodes.EncodingNotSupported, DiagnosticSeverity.Error,
                $"The document declares an encoding this system cannot read: {ex.Message}", line, column)
            : holdsNoElement?.Invoke() == true
                ? FomDiagnostic.Create(FomDiagnosticCodes.XmlRootMissing, DiagnosticSeverity.Error,
                    "The document has no root element.")
                : FomDiagnostic.Create(FomDiagnosticCodes.MalformedXml, DiagnosticSeverity.Error,
                    $"The file could not be read as XML: {ex.Message}", line, column);
        var doc = Failed(sourcePath, error);

        if (note is not null) {
            doc.Diagnostics.Insert(0, note);
        }

        return doc;
    }

    /// <summary>Builds the empty document returned when the file cannot be loaded.</summary>
    private FomDocument Failed(string? sourcePath, FomDiagnostic error) {
        var doc = new FomDocument {
            SourcePath = sourcePath,
            Standard = GuessStandardFromPath(sourcePath),
        };
        doc.Diagnostics.Add(error);
        return doc;
    }

    // ---------------------------------------------------------------- model identification

    /// <summary>Reads <c>&lt;modelIdentification&gt;</c> into <see cref="FomDocument.Identification"/>.</summary>
    private static void ReadModelIdentification(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/modelIdentification";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        var id = new ModelIdentificationBuilder {
            Name = Value(section, "name"),
            Type = Value(section, "type"),
            Version = Value(section, "version"),
            ModificationDate = Value(section, "modificationDate"),
            SecurityClassification = Value(section, "securityClassification"),
            ReleaseRestriction = Value(section, "releaseRestriction"),
            Purpose = Value(section, "purpose"),
            ApplicationDomain = Value(section, "applicationDomain"),
            Description = Value(section, "description"),
            UseLimitation = Value(section, "useLimitation"),
            Other = Value(section, "other"),
            Glyph = Value(section, "glyph"),
        };

        foreach (var reference in ReadReferences(section)) {
            id.References.Add(reference);
        }

        foreach (var keyword in Elements(section, "keyword")) {
            // 1516-2010 writes <keyword><taxonomy/><taxonomyValue/></keyword>; older tools just
            // put the word in the element.
            var text = Value(keyword, "taxonomyValue") ?? OwnText(keyword) ?? AllText(keyword);
            if (text is not null) {
                id.Keywords.Add(text);
            } else {
                WarnIfEmpty(keyword, doc, $"{path}/keyword");
            }
        }

        foreach (var poc in Elements(section, "poc")) {
            var text = FlattenPointOfContact(poc);
            if (text is not null) {
                id.PointsOfContact.Add(text);
            } else {
                WarnIfEmpty(poc, doc, $"{path}/poc");
            }
        }

        foreach (var use in Elements(section, "useHistory")) {
            var text = OwnText(use) ?? AllText(use);
            if (text is not null) {
                id.UseHistory.Add(text);
            } else {
                WarnIfEmpty(use, doc, $"{path}/useHistory");
            }
        }

        doc.Identification = id.Build();
    }

    /// <summary>
    /// Reads the identification IEEE 1516-2000 keeps in the attributes of <c>&lt;objectModel&gt;</c>
    /// into <see cref="FomDocument.Identification"/>.
    /// </summary>
    private static void ReadRootIdentification(XElement root, FomDocument doc) {
        var id = new ModelIdentificationBuilder {
            Name = Value(root, "name"),
            Type = Value(root, "type"),
            Version = Value(root, "version"),
            ModificationDate = ValueAny(root, "date", "modificationDate"),
            Purpose = Value(root, "purpose"),
            ApplicationDomain = Value(root, "appDomain"),

            // The model has no sponsor field; the HLA 1.3 OMT reader keeps the sponsor here too.
            Other = Join("; ", Value(root, "sponsor"), Value(root, "other")),
        };

        var references = Value(root, "references");
        if (references is not null) {
            id.References.Add(new ModelReference(null, references));
        }

        var contact = JoinContactDetails(
            Value(root, "pocName"), Value(root, "pocOrg"), Value(root, "pocPhone"), Value(root, "pocEmail"));
        if (contact is not null) {
            id.PointsOfContact.Add(contact);
        }

        doc.Identification = id.Build();
    }

    /// <summary>
    /// Reads the <c>&lt;reference&gt;</c> entries, which nest
    /// <c>&lt;reference&gt;&lt;type/&gt;&lt;identification/&gt;&lt;/reference&gt;</c>. An entry
    /// with neither part keeps its own text as an untyped reference, and a section with no entries
    /// falls back to a <c>reference</c> attribute. Joining the result's
    /// <see cref="ModelReference.ToString"/> texts with "; " gives them as one flat text.
    /// </summary>
    private static List<ModelReference> ReadReferences(XElement section) {
        var references = new List<ModelReference>();

        foreach (var reference in Elements(section, "reference")) {
            var type = Value(reference, "type");
            var identification = Value(reference, "identification");
            if (type is not null || identification is not null) {
                references.Add(new ModelReference(type, identification ?? ""));
                continue;
            }

            var text = OwnText(reference) ?? AllText(reference);
            if (text is not null) {
                references.Add(new ModelReference(null, text));
            }
        }

        if (references.Count == 0) {
            var attribute = Norm(Attr(section, "reference")?.Value);
            if (attribute is not null) {
                references.Add(new ModelReference(null, attribute));
            }
        }

        return references;
    }

    /// <summary>Renders one <c>&lt;poc&gt;</c> as "type: name, org, telephone, email".</summary>
    private static string? FlattenPointOfContact(XElement poc) {
        var type = ValueAny(poc, "pocType", "type");
        var name = ValueAny(poc, "pocName", "name");
        var org = ValueAny(poc, "pocOrg", "pocOrgName", "organization");
        var telephone = ValueAny(poc, "pocTelephone", "telephone", "pocPhone");
        var email = ValueAny(poc, "pocEmail", "email");

        var body = JoinContactDetails(name, org, telephone, email) ?? OwnText(poc);
        return Join(": ", type, body);
    }

    /// <summary>Renders contact details as "name, org, telephone, email", or null when all are missing.</summary>
    private static string? JoinContactDetails(string? name, string? org, string? telephone, string? email) =>
        Norm(string.Join(", ", new[] { name, org, telephone, email }
            .Where(part => !StringChecks.IsNullOrEmpty(part))));

    // ---------------------------------------------------------------- objects

    /// <summary>Reads the <c>&lt;objects&gt;</c> class tree.</summary>
    private static void ReadObjects(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/objects";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "objectClass")) {
            var objectClass = ReadObjectClass(element, null, doc, path, depth: 1);
            if (objectClass is not null) {
                doc.ObjectClasses.Add(objectClass);
            }
        }
    }

    /// <summary>Reads one <c>&lt;objectClass&gt;</c> and, recursively, its nested classes.</summary>
    private static FomObjectClass? ReadObjectClass(
        XElement element, FomObjectClass? parent, FomDocument doc, string parentPath, int depth) {
        var name = Value(element, "name");
        var path = $"{parentPath}/objectClass[{name ?? UnnamedName}]";
        if (WarnIfEmpty(element, doc, path)) {
            return null;
        }

        name ??= WarnUnnamed(element, doc, path);

        var objectClass = new FomObjectClass {
            Name = name,
            QualifiedName = parent is null ? name : $"{parent.QualifiedName}.{name}",
            Sharing = Value(element, "sharing"),
            Parent = parent,
        };
        ReadCommon(objectClass, element);

        foreach (var attributeElement in Elements(element, "attribute")) {
            var attribute = ReadAttribute(attributeElement, objectClass, doc, path);
            if (attribute is not null) {
                objectClass.Attributes.Add(attribute);
            }
        }

        if (depth >= MaxClassDepth) {
            WarnIfChildrenSkipped(element, "objectClass", "Object class", objectClass, doc, path);
            return objectClass;
        }

        foreach (var childElement in Elements(element, "objectClass")) {
            var child = ReadObjectClass(childElement, objectClass, doc, path, depth + 1);
            if (child is not null) {
                objectClass.Children.Add(child);
            }
        }

        return objectClass;
    }

    /// <summary>Reports a class at the depth limit whose nested classes are not read, when it has any.</summary>
    private static void WarnIfChildrenSkipped(
        XElement element, string childName, string kind, FomNode node, FomDocument doc, string path) {
        if (Element(element, childName) is not null) {
            doc.Diagnostics.Add(At(element, FomDiagnosticCodes.XmlNestingTooDeep, DiagnosticSeverity.Warning,
                $"{kind} '{node.QualifiedName}' is nested {MaxClassDepth} levels deep; the classes below it were not read.", path));
        }
    }

    /// <summary>Reads one <c>&lt;attribute&gt;</c> of an object class.</summary>
    private static FomAttribute? ReadAttribute(XElement element, FomObjectClass owner, FomDocument doc, string parentPath) {
        var name = Value(element, "name");
        var path = $"{parentPath}/attribute[{name ?? UnnamedName}]";
        if (WarnIfEmpty(element, doc, path)) {
            return null;
        }

        name ??= WarnUnnamed(element, doc, path);

        var attribute = new FomAttribute {
            Name = name,
            QualifiedName = $"{owner.QualifiedName}.{name}",
            DataType = Value(element, "dataType"),
            UpdateType = Value(element, "updateType"),
            UpdateCondition = Value(element, "updateCondition"),
            Ownership = Value(element, "ownership"),
            Sharing = Value(element, "sharing"),
            Transportation = Value(element, "transportation"),
            Order = Value(element, "order"),
            // RoutingSpace is an HLA 1.3 concept; 1516 expresses the same idea with dimensions.
        };
        ReadCommon(attribute, element);
        ReadDimensionRefs(element, attribute.Dimensions);

        return attribute;
    }

    // ---------------------------------------------------------------- interactions

    /// <summary>Reads the <c>&lt;interactions&gt;</c> class tree.</summary>
    private static void ReadInteractions(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/interactions";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "interactionClass")) {
            var interaction = ReadInteractionClass(element, null, doc, path, depth: 1);
            if (interaction is not null) {
                doc.InteractionClasses.Add(interaction);
            }
        }
    }

    /// <summary>Reads one <c>&lt;interactionClass&gt;</c> and, recursively, its nested classes.</summary>
    private static FomInteractionClass? ReadInteractionClass(
        XElement element, FomInteractionClass? parent, FomDocument doc, string parentPath, int depth) {
        var name = Value(element, "name");
        var path = $"{parentPath}/interactionClass[{name ?? UnnamedName}]";
        if (WarnIfEmpty(element, doc, path)) {
            return null;
        }

        name ??= WarnUnnamed(element, doc, path);

        var interaction = new FomInteractionClass {
            Name = name,
            QualifiedName = parent is null ? name : $"{parent.QualifiedName}.{name}",
            Sharing = Value(element, "sharing"),
            Transportation = Value(element, "transportation"),
            Order = Value(element, "order"),
            Parent = parent,
        };
        ReadCommon(interaction, element);
        ReadDimensionRefs(element, interaction.Dimensions);

        foreach (var parameterElement in Elements(element, "parameter")) {
            var parameter = ReadParameter(parameterElement, interaction, doc, path);
            if (parameter is not null) {
                interaction.Parameters.Add(parameter);
            }
        }

        if (depth >= MaxClassDepth) {
            WarnIfChildrenSkipped(element, "interactionClass", "Interaction class", interaction, doc, path);
            return interaction;
        }

        foreach (var childElement in Elements(element, "interactionClass")) {
            var child = ReadInteractionClass(childElement, interaction, doc, path, depth + 1);
            if (child is not null) {
                interaction.Children.Add(child);
            }
        }

        return interaction;
    }

    /// <summary>Reads one <c>&lt;parameter&gt;</c> of an interaction class.</summary>
    private static FomParameter? ReadParameter(XElement element, FomInteractionClass owner, FomDocument doc, string parentPath) {
        var name = Value(element, "name");
        var path = $"{parentPath}/parameter[{name ?? UnnamedName}]";
        if (WarnIfEmpty(element, doc, path)) {
            return null;
        }

        name ??= WarnUnnamed(element, doc, path);

        var parameter = new FomParameter {
            Name = name,
            QualifiedName = $"{owner.QualifiedName}.{name}",
            DataType = Value(element, "dataType"),
        };
        ReadCommon(parameter, element);

        return parameter;
    }

    /// <summary>
    /// Collects the dimension names referenced by an attribute or interaction class. Both shapes are
    /// accepted: the nested <c>&lt;dimensions&gt;&lt;dimension&gt;</c> list and a flat
    /// <c>dimensions="A B"</c> / <c>dimensions="A,B"</c> XML attribute.
    /// </summary>
    private static void ReadDimensionRefs(XElement owner, FomReadOnlyList<string> target) {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        AddSplit(Attr(owner, "dimensions")?.Value, target, seen);

        foreach (var list in Elements(owner, "dimensions")) {
            var entries = Elements(list, "dimension").ToList();
            if (entries.Count == 0) {
                // <dimensions>A B</dimensions> — the whole list written as text.
                AddSplit(OwnText(list), target, seen);
                continue;
            }

            foreach (var entry in entries) {
                var name = OwnText(entry) ?? Value(entry, "name");
                AddUnique(name, target, seen);
            }
        }
    }

    // ---------------------------------------------------------------- dimensions

    /// <summary>Reads the <c>&lt;dimensions&gt;</c> table.</summary>
    private static void ReadDimensionTable(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/dimensions";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "dimension")) {
            var name = Value(element, "name");
            var entryPath = $"{path}/dimension[{name ?? UnnamedName}]";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            name ??= WarnUnnamed(element, doc, entryPath);

            var dimension = new FomDimension {
                Name = name,
                QualifiedName = name,
                DataType = Value(element, "dataType"),
                UpperBound = Value(element, "upperBound"),
                Normalization = Value(element, "normalization"),
                Value = Value(element, "value"),
            };
            ReadCommon(dimension, element);

            doc.Dimensions.Add(dimension);
        }
    }

    // ---------------------------------------------------------------- time

    /// <summary>Reads the <c>&lt;time&gt;</c> representation table.</summary>
    private static void ReadTime(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/time";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        var time = new FomTime();

        var timeStamp = Element(section, "timeStamp");
        if (timeStamp is not null) {
            time.TimeStampDataType = Value(timeStamp, "dataType") ?? BareText(timeStamp);
            time.TimeStampSemantics = Value(timeStamp, "semantics");
        }

        var lookahead = Element(section, "lookahead");
        if (lookahead is not null) {
            time.LookaheadDataType = Value(lookahead, "dataType") ?? BareText(lookahead);
            time.LookaheadSemantics = Value(lookahead, "semantics");
        }

        doc.Time = time;
    }

    // ---------------------------------------------------------------- tags

    /// <summary>
    /// Reads the <c>&lt;tags&gt;</c> table. Every child element is a tag slot
    /// (<c>updateReflectTag</c>, <c>sendReceiveTag</c>, …); the slot name is the element's own name,
    /// so slots added by later revisions are picked up without a code change.
    /// </summary>
    private static void ReadTags(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/tags";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in section.Elements()) {
            var name = element.Name.LocalName;
            var entryPath = $"{path}/{name}";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            var tag = new FomTag {
                Name = name,
                QualifiedName = name,
                DataType = Value(element, "dataType") ?? BareText(element),
            };
            ReadCommon(tag, element);

            doc.Tags.Add(tag);
        }
    }

    // ---------------------------------------------------------------- synchronizations

    /// <summary>Reads the <c>&lt;synchronizations&gt;</c> table.</summary>
    private static void ReadSynchronizations(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/synchronizations";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "synchronization")) {
            var name = ValueAny(element, "name", "label");
            var entryPath = $"{path}/synchronization[{name ?? UnnamedName}]";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            name ??= WarnUnnamed(element, doc, entryPath);

            var synchronization = new FomSynchronization {
                Name = name,
                QualifiedName = name,
                Capability = Value(element, "capability"),
                DataType = Value(element, "dataType"),
            };
            ReadCommon(synchronization, element);

            doc.Synchronizations.Add(synchronization);
        }
    }

    // ---------------------------------------------------------------- transportations

    /// <summary>Reads the <c>&lt;transportations&gt;</c> table.</summary>
    private static void ReadTransportations(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/transportations";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "transportation")) {
            var name = Value(element, "name");
            var entryPath = $"{path}/transportation[{name ?? UnnamedName}]";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            name ??= WarnUnnamed(element, doc, entryPath);

            var transportation = new FomTransportation {
                Name = name,
                QualifiedName = name,
                Reliable = Value(element, "reliable"),
            };
            ReadCommon(transportation, element);

            // IEEE 1516-2000 calls it a description.
            transportation.Semantics ??= Value(element, "description");

            doc.Transportations.Add(transportation);
        }
    }

    // ---------------------------------------------------------------- update rates

    /// <summary>Reads the <c>&lt;updateRates&gt;</c> table (1516-2010 and later).</summary>
    private static void ReadUpdateRates(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/updateRates";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        foreach (var element in Elements(section, "updateRate")) {
            var name = Value(element, "name");
            var entryPath = $"{path}/updateRate[{name ?? UnnamedName}]";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            name ??= WarnUnnamed(element, doc, entryPath);

            var updateRate = new FomUpdateRate {
                Name = name,
                QualifiedName = name,
                Rate = Value(element, "rate"),
            };
            ReadCommon(updateRate, element);

            doc.UpdateRates.Add(updateRate);
        }
    }

    // ---------------------------------------------------------------- switches

    /// <summary>
    /// Reads the <c>&lt;switches&gt;</c> table. One switch per child element, named after the
    /// element, so unknown switches survive; its value is an <c>isEnabled</c> attribute or the
    /// element's text. IEEE 1516-2000 has no child elements: each switch is an attribute of
    /// <c>&lt;switches&gt;</c> itself (<c>autoProvide="Enabled"</c>).
    /// </summary>
    private static void ReadSwitches(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/switches";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        ReadSwitchAttributes(section, doc);

        foreach (var element in section.Elements()) {
            var name = element.Name.LocalName;
            var entryPath = $"{path}/{name}";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            var isEnabled = Value(element, "isEnabled");
            var resign = ValueAny(element, "resignAction", "value");
            var text = BareText(element);

            if (text is not null) {
                // A bare value belongs to the resign action for the resign switch, and to the
                // enabled flag for everything else.
                if (name.Contains("resign", Cmp)) {
                    resign ??= text;
                } else {
                    isEnabled ??= text;
                }
            }

            var fomSwitch = new FomSwitch {
                Name = name,
                QualifiedName = name,
                IsEnabled = isEnabled,
                ResignSwitch = resign,
            };
            ReadCommon(fomSwitch, element);

            doc.Switches.Add(fomSwitch);
        }
    }

    /// <summary>
    /// Reads the switches IEEE 1516-2000 writes as attributes of <c>&lt;switches&gt;</c>. A
    /// <c>…Notes</c> attribute holds the notes of the switch it is named after. Attributes in a
    /// namespace (<c>xsi:…</c>) and namespace declarations are not part of the table.
    /// </summary>
    private static void ReadSwitchAttributes(XElement section, FomDocument doc) {
        const string NotesSuffix = "Notes";

        // Collected first: looking each one up among the attributes would take time that grows with the square of their number.
        var notes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var attribute in section.Attributes().Where(a => a.Name.LocalName.EndsWith(NotesSuffix, Cmp))) {
            notes.TryAdd(attribute.Name.LocalName, Norm(attribute.Value));
        }

        foreach (var attribute in section.Attributes()) {
            var name = attribute.Name.LocalName;
            var value = Norm(attribute.Value);
            if (attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None
                || name.EndsWith(NotesSuffix, Cmp) || value is null) {
                continue;
            }

            doc.Switches.Add(new FomSwitch {
                Name = name,
                QualifiedName = name,
                IsEnabled = value,
                Notes = notes.TryGetValue(name + NotesSuffix, out var note) ? note : null,
            });
        }
    }

    // ---------------------------------------------------------------- notes

    /// <summary>Reads the <c>&lt;notes&gt;</c> table.</summary>
    private static void ReadNotes(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/notes";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        var index = 0;
        foreach (var element in Elements(section, "note")) {
            index++;
            var label = ValueAny(element, "label", "name");
            var entryPath = $"{path}/note[{label ?? index.ToString(CultureInfo.InvariantCulture)}]";
            if (WarnIfEmpty(element, doc, entryPath)) {
                continue;
            }

            // An unlabelled note is still referenceable by position, so number it instead of
            // dropping it.
            label ??= index.ToString(CultureInfo.InvariantCulture);

            var note = new FomNote {
                Name = label,
                QualifiedName = label,
                Label = label,
                Text = ValueAny(element, "semantics", "text") ?? BareText(element),
            };
            ReadCommon(note, element);

            doc.Notes.Add(note);
        }
    }

    // ---------------------------------------------------------------- datatypes

    /// <summary>
    /// Reads the six <c>&lt;dataTypes&gt;</c> tables, and the reference datatypes IEEE 1516-2025 adds,
    /// and reports any other table.
    /// </summary>
    private static void ReadDataTypes(XElement? section, FomDocument doc, string parentPath) {
        if (section is null) {
            return;
        }

        var path = $"{parentPath}/dataTypes";
        if (WarnIfEmpty(section, doc, path)) {
            return;
        }

        var tables = doc.DataTypes;
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (element, entryPath) in TableEntries(section, "basicDataRepresentations", "basicData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "basicDataRepresentations", seen);
            var basic = new BasicDataType {
                Name = name,
                QualifiedName = name,
                Size = Value(element, "size"),
                Interpretation = Value(element, "interpretation"),
                Endian = Value(element, "endian"),
                Encoding = Value(element, "encoding"),
            };
            ReadCommon(basic, element);
            tables.BasicDataRepresentations.Add(basic);
        }

        foreach (var (element, entryPath) in TableEntries(section, "simpleDataTypes", "simpleData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "simpleDataTypes", seen);
            var simple = new SimpleDataType {
                Name = name,
                QualifiedName = name,
                Representation = Value(element, "representation"),
                Units = Value(element, "units"),
                Resolution = Value(element, "resolution"),
                Accuracy = Value(element, "accuracy"),
            };
            ReadCommon(simple, element);
            tables.SimpleDataTypes.Add(simple);
        }

        foreach (var (element, entryPath) in TableEntries(section, "referenceDataTypes", "referenceDataType", doc, path)) {
            tables.SimpleDataTypes.Add(ReadReferenceDataType(element, RequireDataTypeName(element, doc, entryPath, "referenceDataTypes", seen)));
        }

        foreach (var (element, entryPath) in TableEntries(section, "enumeratedDataTypes", "enumeratedData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "enumeratedDataTypes", seen);
            var enumerated = new EnumeratedDataType {
                Name = name,
                QualifiedName = name,
                Representation = Value(element, "representation"),
            };
            ReadCommon(enumerated, element);

            foreach (var enumeratorElement in Elements(element, "enumerator")) {
                var enumeratorPath = $"{entryPath}/enumerator";
                if (WarnIfEmpty(enumeratorElement, doc, enumeratorPath)) {
                    continue;
                }

                var enumeratorName = RequireName(enumeratorElement, doc, enumeratorPath);
                var enumerator = new EnumeratorValue {
                    Name = enumeratorName,
                    QualifiedName = $"{name}.{enumeratorName}",
                    Values = EnumeratorValues(enumeratorElement),
                };
                ReadCommon(enumerator, enumeratorElement);
                enumerated.Enumerators.Add(enumerator);
            }

            tables.EnumeratedDataTypes.Add(enumerated);
        }

        foreach (var (element, entryPath) in TableEntries(section, "arrayDataTypes", "arrayData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "arrayDataTypes", seen);
            var array = new ArrayDataType {
                Name = name,
                QualifiedName = name,
                DataType = Value(element, "dataType"),
                CardinalityText = Value(element, "cardinality"),
                Encoding = Value(element, "encoding"),
            };
            ReadCommon(array, element);
            tables.ArrayDataTypes.Add(array);
        }

        foreach (var (element, entryPath) in TableEntries(section, "fixedRecordDataTypes", "fixedRecordData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "fixedRecordDataTypes", seen);
            var record = new FixedRecordDataType {
                Name = name,
                QualifiedName = name,
                Encoding = Value(element, "encoding"),
                // A record may inherit from several others; keep them all in one readable string.
                Include = Joined(element, "include"),
            };
            ReadCommon(record, element);

            foreach (var fieldElement in Elements(element, "field")) {
                var fieldPath = $"{entryPath}/field";
                if (WarnIfEmpty(fieldElement, doc, fieldPath)) {
                    continue;
                }

                var fieldName = RequireName(fieldElement, doc, fieldPath);
                var field = new RecordField {
                    Name = fieldName,
                    QualifiedName = $"{name}.{fieldName}",
                    DataType = Value(fieldElement, "dataType"),
                };
                ReadCommon(field, fieldElement);
                record.Fields.Add(field);
            }

            tables.FixedRecordDataTypes.Add(record);
        }

        foreach (var (element, entryPath) in TableEntries(section, "variantRecordDataTypes", "variantRecordData", doc, path)) {
            var name = RequireDataTypeName(element, doc, entryPath, "variantRecordDataTypes", seen);
            var variant = new VariantRecordDataType {
                Name = name,
                QualifiedName = name,
                Discriminant = Value(element, "discriminant"),
                DataType = Value(element, "dataType"),
                Encoding = Value(element, "encoding"),
            };
            ReadCommon(variant, element);

            foreach (var alternativeElement in Elements(element, "alternative")) {
                var alternativePath = $"{entryPath}/alternative";
                if (WarnIfEmpty(alternativeElement, doc, alternativePath)) {
                    continue;
                }

                var alternativeName = RequireName(alternativeElement, doc, alternativePath);
                var alternative = new VariantAlternative {
                    Name = alternativeName,
                    QualifiedName = $"{name}.{alternativeName}",
                    Enumerator = Value(alternativeElement, "enumerator"),
                    DataType = Value(alternativeElement, "dataType"),
                };
                ReadCommon(alternative, alternativeElement);
                variant.Alternatives.Add(alternative);
            }

            tables.VariantRecordDataTypes.Add(variant);
        }

        ReportSkippedTables(section, DataTypeTables, DiagnosticSeverity.Warning, doc, path);
    }

    /// <summary>
    /// Reads one IEEE 1516-2025 <c>&lt;referenceDataType&gt;</c>, a value that identifies an object
    /// instance, as a simple datatype over its representation. The model has no place for the class and
    /// attribute it refers to, so they follow the semantics as <c>(referenceClass=…; referencedAttribute=…)</c>.
    /// </summary>
    private static SimpleDataType ReadReferenceDataType(XElement element, string name) {
        var reference = new SimpleDataType {
            Name = name,
            QualifiedName = name,
            Representation = Value(element, "representation"),
        };
        ReadCommon(reference, element);

        var target = string.Join("; ", ReferenceTargetParts
            .Select(part => (Part: part, Value: Value(element, part)))
            .Where(part => part.Value is not null)
            .Select(part => $"{part.Part}={part.Value}"));
        if (target.Length != 0) {
            reference.Semantics = Join(" ", reference.Semantics, $"({target})");
        }

        return reference;
    }

    /// <summary>Reports, once per name, each child element of <paramref name="owner"/> that is none of <paramref name="known"/>.</summary>
    private static void ReportSkippedTables(
        XElement owner, string[] known, DiagnosticSeverity severity, FomDocument doc, string path) {
        var reported = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        foreach (var element in owner.Elements()) {
            var name = element.Name.LocalName;
            if (reported.Add(name)) {
                doc.Diagnostics.Add(At(element, FomDiagnosticCodes.XmlTableSkipped, severity,
                    $"<{owner.Name.LocalName}> has a <{name}> element this library does not read; its content was skipped.", $"{path}/{name}"));
            }
        }
    }

    /// <summary>
    /// Yields the entries of one datatype table together with their diagnostic path. Both layouts
    /// are accepted: the entries wrapped in their plural element, and a bare run of entries directly
    /// under <c>&lt;dataTypes&gt;</c>.
    /// </summary>
    private static List<(XElement Element, string Path)> TableEntries(
        XElement dataTypes, string plural, string singular, FomDocument doc, string parentPath) {
        var results = new List<(XElement, string)>();

        var wrapper = Element(dataTypes, plural);
        if (wrapper is not null && !WarnIfEmpty(wrapper, doc, $"{parentPath}/{plural}")) {
            foreach (var entry in Elements(wrapper, singular)) {
                results.Add((entry, $"{parentPath}/{plural}/{singular}[{Value(entry, "name") ?? UnnamedName}]"));
            }
        }

        foreach (var entry in Elements(dataTypes, singular)) {
            results.Add((entry, $"{parentPath}/{singular}[{Value(entry, "name") ?? UnnamedName}]"));
        }

        // Empty entries are reported once here so every table body can assume usable content.
        return results.Where(candidate => !WarnIfEmpty(candidate.Item1, doc, candidate.Item2)).ToList();
    }

    /// <summary>
    /// Reads the literal values of one <c>&lt;enumerator&gt;</c>. The value may be a single
    /// <c>&lt;value&gt;</c> element, several of them, or an XML attribute, which IEEE 1516-2000 calls
    /// <c>values</c> and later files <c>value</c>; several values are joined with ", ". The items of a
    /// <c>values</c> attribute are separated by white space, as its DTD type NMTOKENS says.
    /// </summary>
    private static string? EnumeratorValues(XElement enumerator) {
        var parts = new List<string>();

        foreach (var value in Elements(enumerator, "value")) {
            var text = (value.HasElements ? OwnText(value) : Norm(value.Value)) ?? Norm(Attr(value, "value")?.Value);
            if (text is not null) {
                parts.Add(text);
            }
        }

        if (parts.Count == 0) {
            var attribute = Norm(Attr(enumerator, "value")?.Value);
            if (attribute is not null) {
                parts.Add(attribute);
            } else {
                parts.AddRange((Attr(enumerator, "values")?.Value ?? "").Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries));
            }
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    // ---------------------------------------------------------------- XML helpers

    /// <summary>True when the element's local name matches, whatever namespace it lives in.</summary>
    private static bool IsNamed(XElement element, string localName) =>
        element.Name.LocalName.Equals(localName, Cmp);

    /// <summary>Direct child elements with the given local name, in document order.</summary>
    private static IEnumerable<XElement> Elements(XElement owner, string localName) =>
        owner.Elements().Where(child => child.Name.LocalName.Equals(localName, Cmp));

    /// <summary>First direct child element with the given local name, or null.</summary>
    private static XElement? Element(XElement owner, string localName) =>
        Elements(owner, localName).FirstOrDefault();

    /// <summary>XML attribute with the given local name, or null.</summary>
    private static XAttribute? Attr(XElement owner, string localName) =>
        owner.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(localName, Cmp));

    /// <summary>
    /// Reads one scalar property, wherever the serialiser chose to put it: the XML attribute first,
    /// then the child element of the same local name. Returns null for a missing or blank value.
    /// A child that has element children of its own contributes only its own text, so a structured
    /// element never collapses into a run of concatenated descendants.
    /// </summary>
    private static string? Value(XElement owner, string localName) {
        var attribute = Norm(Attr(owner, localName)?.Value);
        if (attribute is not null) {
            return attribute;
        }

        var child = Element(owner, localName);
        if (child is null) {
            return null;
        }

        return child.HasElements ? OwnText(child) : Norm(child.Value);
    }

    /// <summary>
    /// <see cref="Value(XElement,string)"/> over several spellings of the same property; the first
    /// one that yields a value wins.
    /// </summary>
    private static string? ValueAny(XElement owner, params string[] localNames) {
        foreach (var localName in localNames) {
            var value = Value(owner, localName);
            if (value is not null) {
                return value;
            }
        }

        return null;
    }

    /// <summary>All values of a repeatable scalar property, joined with ", ".</summary>
    private static string? Joined(XElement owner, string localName) {
        var parts = new List<string>();

        var attribute = Norm(Attr(owner, localName)?.Value);
        if (attribute is not null) {
            parts.Add(attribute);
        }

        foreach (var child in Elements(owner, localName)) {
            var text = child.HasElements ? OwnText(child) : Norm(child.Value);
            if (text is not null) {
                parts.Add(text);
            }
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>The element's own text nodes, ignoring the text of any child elements.</summary>
    private static string? OwnText(XElement element) =>
        Norm(string.Concat(element.Nodes().OfType<XText>().Select(text => text.Value)));

    /// <summary>
    /// All text inside the element, child elements included. <see cref="XElement.Value"/> gives the same
    /// but recurses once per nested element, so a deep document could overflow the call stack.
    /// </summary>
    private static string? AllText(XElement element) =>
        Norm(string.Concat(element.DescendantNodes().OfType<XText>().Select(text => text.Value)));

    /// <summary>The text of an element that carries no child elements, otherwise null.</summary>
    private static string? BareText(XElement element) =>
        element.HasElements ? null : Norm(element.Value);

    /// <summary>Trims a raw XML value and maps blank to null.</summary>
    private static string? Norm(string? value) {
        if (value is null) {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    /// <summary>Joins two optional parts with a separator, dropping the separator when one is blank.</summary>
    private static string? Join(string separator, string? first, string? second) {
        if (first is null) {
            return second;
        }

        if (second is null) {
            return first;
        }

        return first + separator + second;
    }

    /// <summary>Adds a value to a list unless it is blank or among the values already <paramref name="seen"/>.</summary>
    private static void AddUnique(string? value, FomReadOnlyList<string> target, HashSet<string> seen) {
        var text = Norm(value);
        if (text is not null && seen.Add(text)) {
            target.Add(text);
        }
    }

    /// <summary>Characters that separate the items of a list-valued field.</summary>
    private static readonly char[] ListSeparators = { ',', ';', ' ', '\t', '\r', '\n' };

    /// <summary>Splits a comma- or whitespace-separated list into a target list, without duplicates.</summary>
    private static void AddSplit(string? value, FomReadOnlyList<string> target, HashSet<string> seen) {
        if (value is null) {
            return;
        }

        foreach (var part in value.Split(ListSeparators,
                     StringSplitOptions.RemoveEmptyEntries)) {
            AddUnique(part, target, seen);
        }
    }

    /// <summary>Copies the properties every OMT element may carry onto the node.</summary>
    private static void ReadCommon(FomNode node, XElement element) {
        node.Semantics = Value(element, "semantics");

        // IEEE 1516-2000 attaches notes to each property on its own; the name's stand for the element.
        node.Notes = ValueAny(element, "notes", "nameNotes");
    }

    /// <summary>
    /// A diagnostic placed at <paramref name="element"/>: its line, and the column of its opening
    /// <c>&lt;</c>, when the document was loaded with line information.
    /// </summary>
    private static FomDiagnostic At(XElement element, string code, DiagnosticSeverity severity, string message, string path) {
        if (element is not IXmlLineInfo info || !info.HasLineInfo()) {
            return FomDiagnostic.Create(code, severity, message, path: path);
        }

        // The reader places an element at the first character of its name, just after the '<'.
        int? column = info.LinePosition > 1 ? info.LinePosition - 1 : null;
        return FomDiagnostic.Create(code, severity, message, info.LineNumber, column, path);
    }

    /// <summary>
    /// Reports an element that exists but carries nothing at all — no attributes, no children and no
    /// text — and tells the caller to skip it.
    /// </summary>
    private static bool WarnIfEmpty(XElement element, FomDocument doc, string path) {
        if (element.HasAttributes || element.HasElements || !StringChecks.IsNullOrWhiteSpace(element.Value)) {
            return false;
        }

        doc.Diagnostics.Add(At(element, FomDiagnosticCodes.XmlElementEmpty, DiagnosticSeverity.Warning,
            $"<{element.Name.LocalName}> is present but empty; it was ignored.", path));
        return true;
    }

    /// <summary>Reports a named element that has no name and returns the placeholder used instead.</summary>
    private static string WarnUnnamed(XElement element, FomDocument doc, string path) {
        doc.Diagnostics.Add(At(element, FomDiagnosticCodes.XmlElementUnnamed, DiagnosticSeverity.Warning,
            $"<{element.Name.LocalName}> has no name; it was read as \"{UnnamedName}\".", path));
        return UnnamedName;
    }

    /// <summary>
    /// The datatype's name, as <see cref="RequireName"/> gives it, with a warning when an earlier entry of
    /// this file already defined the name (ignoring case, as datatype lookups do): lookups and merges
    /// keep the first definition, so the later one is unreachable.
    /// </summary>
    private static string RequireDataTypeName(
        XElement element, FomDocument doc, string path, string table, Dictionary<string, string> seen) {
        var name = RequireName(element, doc, path);
        if (name == UnnamedName) {
            return name;
        }

        if (seen.TryGetValue(name, out var firstTable)) {
            var where = firstTable == table ? $"earlier in <{table}>" : $"in <{firstTable}>";
            doc.Diagnostics.Add(At(element, FomDiagnosticCodes.XmlDataTypeRepeated, DiagnosticSeverity.Warning,
                $"Datatype '{name}' is defined again in <{table}>; it is already defined {where}, and lookups find that first definition.",
                path));
        } else {
            seen.Add(name, table);
        }

        return name;
    }

    /// <summary>The element's name, or the placeholder plus a warning when it has none.</summary>
    private static string RequireName(XElement element, FomDocument doc, string path) =>
        Value(element, "name") ?? WarnUnnamed(element, doc, path);
}
