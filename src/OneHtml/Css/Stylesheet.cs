using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The WHATWG Encoding services CSS Syntax §3.2 needs. Implemented by the encoding layer; kept as an interface so
/// the stylesheet parser does not depend on it.
/// </summary>
public interface ICssEncodingProvider
{
    /// <summary>"Get an encoding" from a label: the canonical encoding name (for example <c>utf-8</c>, <c>utf-16le</c>), or <c>null</c> for an unknown label.</summary>
    /// <param name="label">An encoding label.</param>
    string? GetEncodingName(string label);

    /// <summary>
    /// The Encoding Standard's "decode": a byte order mark wins over <paramref name="fallbackEncodingName"/>, which is
    /// used only when there is none. Malformed sequences become U+FFFD.
    /// </summary>
    /// <param name="bytes">The stylesheet bytes.</param>
    /// <param name="fallbackEncodingName">A canonical encoding name returned by <see cref="GetEncodingName"/>.</param>
    string Decode(ReadOnlySpan<byte> bytes, string fallbackEncodingName);
}

/// <summary>CSS Syntax §3.2 "determine the fallback encoding of a stylesheet".</summary>
public static class CssEncoding
{
    private static ReadOnlySpan<byte> CharsetPrefix => "@charset \""u8;

    /// <summary>
    /// Determines the fallback encoding: the protocol's label if it is known, else a leading <c>@charset "..."; </c>
    /// declaration (exactly that byte form, in the first 1024 bytes), else the environment's label, else UTF-8.
    /// </summary>
    /// <param name="bytes">The stylesheet bytes.</param>
    /// <param name="protocolLabel">Encoding label from the transport (for example the <c>charset</c> of a <c>Content-Type</c>), or null.</param>
    /// <param name="environmentLabel">The referring document's encoding label, or null.</param>
    /// <param name="provider">Encoding label lookup.</param>
    /// <returns>A canonical encoding name.</returns>
    public static string DetermineFallbackEncoding(ReadOnlySpan<byte> bytes, string? protocolLabel, string? environmentLabel, ICssEncodingProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (protocolLabel is not null && provider.GetEncodingName(protocolLabel) is { } fromProtocol)
        {
            return fromProtocol;
        }

        ReadOnlySpan<byte> head = bytes.Length > 1024 ? bytes[..1024] : bytes;
        if (head.StartsWith(CharsetPrefix))
        {
            int i = CharsetPrefix.Length;
            int start = i;
            while (i < head.Length && (head[i] <= 0x21 || (head[i] >= 0x23 && head[i] <= 0x7F)))
            {
                i++;
            }

            if (i + 1 < head.Length && head[i] == 0x22 && head[i + 1] == 0x3B)
            {
                string label = Encoding.ASCII.GetString(head[start..i]);
                string? name = provider.GetEncodingName(label);
                if (name is not null)
                {
                    // The declaration is ASCII, so a UTF-16 label must be a lie.
                    return name is "utf-16be" or "utf-16le" ? "utf-8" : name;
                }
            }
        }

        if (environmentLabel is not null && provider.GetEncodingName(environmentLabel) is { } fromEnvironment)
        {
            return fromEnvironment;
        }

        return "utf-8";
    }
}

/// <summary>
/// An immutable stylesheet: the source text and its parse. Rules are <see cref="CssNode"/> views over flat arrays;
/// every rule, declaration, token and comment has a source range, and the unedited sheet serializes back to the exact
/// source text.
/// </summary>
public sealed partial class Stylesheet
{
    private Stylesheet(CssTree tree, string? location)
    {
        _tree = tree;
        Location = location;
    }

    // A renderer's own default sheet: the same for every document and never changed, so its rules are gathered and indexed once,
    // with the user-agent sheet's, and shared (SharedUserAgentRules).
    internal bool EngineOwned { get; set; }

    private System.Collections.Concurrent.ConcurrentDictionary<CssNode, Selectors.SelectorList>? _keptSelectors;

    // The parsed selectors of the sheet's rules, kept by a cascade that takes the sheet as a user sheet.
    internal System.Collections.Concurrent.ConcurrentDictionary<CssNode, Selectors.SelectorList> KeptSelectors =>
        _keptSelectors ?? System.Threading.Interlocked.CompareExchange(ref _keptSelectors, new(), null) ?? _keptSelectors!;

    private string? _namespaceKey;

    private int _implicitScope;

    private int _apart;

    // Whether the sheet declares or may declare a cascade layer (@layer, or @import, which can name one).
    internal bool MayLayer => (Apartness() & 2) != 0;

    // Whether the sheet's rules read the same whichever sheets stand beside it: it has style rules, conditions and @keyframes only,
    // nothing else that names something for its tree, orders layers or is rooted by its owner.
    internal bool CanStandApart => (Apartness() & 4) == 0;

    // 1 once looked, 2 layers, 4 something that keeps the sheet with its neighbours.
    private int Apartness()
    {
        int known = Volatile.Read(ref _apart);
        if (known != 0)
        {
            return known;
        }

        known = 1;
        var lists = new Stack<CssNodeList>();
        lists.Push(Rules);
        while (lists.Count > 0)
        {
            foreach (CssNode n in lists.Pop())
            {
                if (n.Kind == CssNodeKind.AtRule)
                {
                    switch (n.AtRuleKind)
                    {
                        case AtRuleKind.Media or AtRuleKind.Supports or AtRuleKind.Container or AtRuleKind.Namespace or AtRuleKind.Charset:
                            break;
                        case AtRuleKind.FontFace or AtRuleKind.Keyframes:
                            continue;
                        case AtRuleKind.Layer or AtRuleKind.Import:
                            known |= 6;
                            break;
                        default:
                            if (!n.Name.Equals("starting-style", StringComparison.OrdinalIgnoreCase))
                            {
                                known |= 4;
                            }

                            break;
                    }
                }

                lists.Push(n.Children);
            }
        }

        Volatile.Write(ref _apart, known);
        return known;
    }

    // Whether the sheet may have an @scope without a scope-start, whose root is found from the sheet's owner node (CSS Cascade 6 section 3.5.4).
    // A look at the text: saying so of a sheet that has none only costs sharing its rules between trees.
    internal bool MayScopeByOwner
    {
        get
        {
            if (_implicitScope == 0)
            {
                _implicitScope = 1;
                string text = Text;
                for (int at = text.IndexOf("@scope", StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf("@scope", at + 6, StringComparison.OrdinalIgnoreCase))
                {
                    int i = at + 6;
                    while (i < text.Length && char.IsWhiteSpace(text[i]))
                    {
                        i++;
                    }

                    if (i >= text.Length || text[i] != '(')
                    {
                        _implicitScope = 2;
                        break;
                    }
                }
            }

            return _implicitScope == 2;
        }
    }

    // Whether some @namespace comes too late to count, which a change of the rules before it can alter.
    private bool _lateNamespace;

    // Whether a rule closes the part of a style sheet where @import and @namespace may stand.
    internal static bool EndsPrelude(CssNode n) => n.Kind != CssNodeKind.AtRule
        || n.AtRuleKind switch
        {
            AtRuleKind.Charset or AtRuleKind.Import or AtRuleKind.Namespace => false,
            AtRuleKind.Unknown => n.HasBlock && RuleGatherer.KnownBlockAtRule(n.Name),
            _ => n.HasBlock,
        };

    /// <summary>The sheet's <c>@namespace</c> declarations as one string: the same selector text means something else under other declarations.</summary>
    internal string NamespaceKey
    {
        get
        {
            if (_namespaceKey is null)
            {
                var key = new System.Text.StringBuilder();
                bool ended = false, late = false;
                foreach (CssNode n in Rules)
                {
                    if (n.Kind == CssNodeKind.AtRule && n.AtRuleKind == AtRuleKind.Namespace && n.AsNamespace() is { } rule && rule.Uri is not null)
                    {
                        // One that comes after another rule declares nothing.
                        if (ended)
                        {
                            late = true;
                        }
                        else
                        {
                            key.Append(rule.Prefix).Append('\0').Append(rule.Uri).Append('\0');
                        }
                    }
                    else
                    {
                        ended |= EndsPrelude(n);
                    }
                }

                _lateNamespace = late;
                _namespaceKey = key.ToString();
            }

            return _namespaceKey;
        }
    }

    private Dictionary<string, MediaQueryList>? _media;

    /// <summary>
    /// The media query list of one of this sheet's rules, parsed once for each way of writing it: the rules are gathered again after
    /// every change to the page's style sheets or media, and parsing the queries would be a large part of that.
    /// </summary>
    internal MediaQueryList MediaOf(CssNode rule)
    {
        ComponentValueList prelude = rule.Prelude.Trimmed();

        // Past the nesting limit what a query means depends on where its text stands.
        if (Tree.NestingOverflowAt >= 0)
        {
            return MediaQueryList.Parse(prelude);
        }

        lock (Tree)
        {
            _media ??= new Dictionary<string, MediaQueryList>(StringComparer.Ordinal);
            Dictionary<string, MediaQueryList>.AlternateLookup<ReadOnlySpan<char>> lookup = _media.GetAlternateLookup<ReadOnlySpan<char>>();
            if (!lookup.TryGetValue(prelude.Raw, out MediaQueryList? list))
            {
                lookup[prelude.Raw] = list = MediaQueryList.Parse(prelude);
            }

            return list;
        }
    }

    /// <summary>The URL or name the caller gave the sheet, or <c>null</c>. The library never fetches it.</summary>
    public string? Location { get; }

    /// <summary>The decoded source text; all ranges index into it.</summary>
    public string Text => Tree.Text;

    /// <summary>
    /// The top-level nodes in source order. Qualified rules here are style rules; nodes of kind
    /// <see cref="CssNodeKind.Invalid"/> mark discarded source.
    /// </summary>
    public CssNodeList Rules => Tree.Nodes;

    /// <summary>Parses decoded stylesheet text (CSS Syntax §5.4.3). Malformed CSS never throws; see <see cref="CssParseOptions"/> for the limits that do.</summary>
    /// <param name="text">The stylesheet text, already decoded to UTF-16.</param>
    /// <param name="location">Optional URL or name, stored as <see cref="Location"/>.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    /// <exception cref="CssLimitExceededException">A limit was exceeded.</exception>
    public static Stylesheet Parse(string text, string? location = null, CssParseOptions? options = null, CancellationToken cancellationToken = default)
        => new(CssTree.ParseStylesheet(text, options, cancellationToken), location);

    /// <summary>
    /// Decodes stylesheet bytes (CSS Syntax §3.2) with the given encoding services, then parses them. The text is
    /// decoded once and ranges refer to the decoded text.
    /// </summary>
    /// <param name="bytes">The stylesheet bytes.</param>
    /// <param name="provider">Encoding label lookup and decoder.</param>
    /// <param name="protocolEncodingLabel">Encoding label from the transport, or null.</param>
    /// <param name="environmentEncodingLabel">The referring document's encoding label, or null.</param>
    /// <param name="location">Optional URL or name, stored as <see cref="Location"/>.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    public static Stylesheet Parse(ReadOnlySpan<byte> bytes, ICssEncodingProvider provider, string? protocolEncodingLabel = null,
        string? environmentEncodingLabel = null, string? location = null, CssParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        CssParseOptions o = options ?? CssParseOptions.Default;
        if (bytes.Length > o.MaxInputLength * 4L)
        {
            throw new CssLimitExceededException(CssLimit.InputLength, o.MaxInputLength);
        }

        string fallback = CssEncoding.DetermineFallbackEncoding(bytes, protocolEncodingLabel, environmentEncodingLabel, provider);
        return Parse(provider.Decode(bytes, fallback), location, o, cancellationToken);
    }

    /// <summary>
    /// Rebuilds the source text from the tokens and comments. A parse covers every character of the text with exactly
    /// one token or comment, so the result equals <see cref="Text"/>; this method checks that and throws if it does not.
    /// </summary>
    /// <exception cref="InvalidOperationException">The tokens and comments do not tile the text (a bug).</exception>
    public string ToSourceText() => CssSourceWriter.Write(Tree);

    /// <summary>Serializes the sheet from its structure alone (see <see cref="CssSerializer"/>), not from the source text.</summary>
    public string Serialize() => CssSerializer.Serialize(Tree);
}

/// <summary>Rebuilds source text from a parse's tokens and comments.</summary>
public static class CssSourceWriter
{
    /// <summary>Rebuilds the source text of <paramref name="tree"/> by concatenating its tokens and comments in order.</summary>
    /// <param name="tree">A parse.</param>
    /// <returns>The text; always equal to <see cref="CssTree.Text"/>.</returns>
    /// <exception cref="InvalidOperationException">The tokens and comments do not tile the text (a bug).</exception>
    public static string Write(CssTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        string text = tree.Text;
        var sb = new StringBuilder(text.Length);
        int pos = 0;
        int ti = 0;
        int ci = 0;
        while (ti < tree.MainCount || ci < tree.CommentCount)
        {
            int start;
            int end;
            if (ci >= tree.CommentCount || (ti < tree.MainCount && tree.Tokens[ti].Start < tree.CommentOffsets[2 * ci]))
            {
                start = tree.Tokens[ti].Start;
                end = tree.Tokens[ti].End;
                ti++;
            }
            else
            {
                start = tree.CommentOffsets[2 * ci];
                end = tree.CommentOffsets[(2 * ci) + 1];
                ci++;
            }

            if (start != pos)
            {
                throw new InvalidOperationException("The CSS tokens and comments do not cover the text contiguously.");
            }

            sb.Append(text, start, end - start);
            pos = end;
        }

        if (pos != text.Length)
        {
            throw new InvalidOperationException("The CSS tokens and comments do not cover the whole text.");
        }

        return sb.ToString();
    }
}
