using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// The XML parser of a document whose scripts run while it is read (HTML 14.2): it stops at the end of each <c>script</c> element of HTML or SVG, so that the
/// host can run it against the document as far as it has been read, then goes on. Nodes are inserted as they are read, so mutation observers and hooks that a
/// script registers see the rest of the document arrive. <see cref="MutableDocument.ParseXml(string, string, MutableDocumentOptions?)"/> reads a document in
/// one call.
/// </summary>
public sealed class XmlDocumentParser
{
    private readonly XmlParser _parser;
    private bool _done;

    /// <summary>Makes an empty XML document and a parser of <paramref name="xml"/> into it. Nothing is read yet.</summary>
    /// <param name="xml">The whole text of the document.</param>
    /// <param name="contentType">Its XML media type.</param>
    /// <param name="options">The document's limits.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The content type is not an XML media type.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/> when the text is over <see cref="MutableDocumentOptions.MaxXmlInputLength"/>.</exception>
    public XmlDocumentParser(string xml, string contentType = "application/xml", MutableDocumentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(contentType);
        int semi = contentType.IndexOf(';', StringComparison.Ordinal);
        string type = MutableDocument.AsciiLower(semi < 0 ? contentType : contentType[..semi].Trim());
        Document = MutableDocument.NewXmlDocument(xml, type, options ?? new MutableDocumentOptions(), windowDocument: true);
        _parser = XmlParser.ForSteps(Document, xml);
        _source = xml;
    }

    /// <summary>As <see cref="XmlDocumentParser(string, string, MutableDocumentOptions?)"/>, for a document that arrived with a <c>Content-Language</c> header.</summary>
    /// <param name="xml">The whole text of the document.</param>
    /// <param name="contentType">Its XML media type.</param>
    /// <param name="options">The document's limits.</param>
    /// <param name="contentLanguage">The header's value, as for <see cref="MutableDocument.ParseXml(string, string, MutableDocumentOptions?, string?)"/>.</param>
    /// <exception cref="ArgumentNullException">The text or the content type is null.</exception>
    /// <exception cref="ArgumentException">The content type is not an XML media type.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/> as for the other constructor.</exception>
    public XmlDocumentParser(string xml, string contentType, MutableDocumentOptions? options, string? contentLanguage)
        : this(xml, contentType, options) => Document.SetTransportLanguage(contentLanguage);

    private readonly string _source;

    /// <summary>The document being read. It has the global custom element registry, as one a window shows does.</summary>
    public MutableDocument Document { get; }

    /// <summary>
    /// The error that stopped the parser, or null. The document then holds what was read before it; a host that shows the error in its place parses the
    /// text with <see cref="MutableDocument.ParseXml(string, string, MutableDocumentOptions?)"/>.
    /// </summary>
    public XmlParseError? Error { get; private set; }

    /// <summary>
    /// The elements whose end tags have not been read, outermost first. A host that releases detached nodes must keep these: the parser stops with an
    /// error when one of them is gone.
    /// </summary>
    public IReadOnlyList<MutableNode> OpenElements => _parser.OpenElements();

    /// <summary>
    /// Reads on until a <c>script</c> element ends or the document does, and commits what was read.
    /// </summary>
    /// <param name="script">The script element that has just ended, with its text; the null node when the parser is finished.</param>
    /// <returns>True at a script; call again once it has run. False when the document is read or <see cref="Error"/> is set.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public bool ParseToNextScript(out MutableNode script)
    {
        script = default;
        if (_done)
        {
            return false;
        }

        // A limit throws out of the parser, which cannot go on after it.
        _done = true;
        Error = _parser.Step(out script);
        if (Error is null)
        {
            _done = script.IsNull;
            if (_done)
            {
                Document.KeepXmlSource(_source);
            }
        }

        Document.Commit();
        _parser.CommitAdopted();
        return !script.IsNull;
    }
}
