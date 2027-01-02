using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

// Markup that needs none of tree construction's repairs, written into the document's columns as it is tokenized: no parser arena and no copy.
//
// Taken: an HTML context that parses in the "in body" insertion mode, and markup whose every end tag closes the current node and whose start
// tags close nothing by implication (HTML 13.2.6.4.7 "in body"). Anything else (tables, selects, foreign content, scripts, styles, templates,
// raw text, misnested or stray tags, U+0000) makes the parse give up, release what it made and leave the markup to the tree builder, which
// then does all of it. Nothing is called out to before that is decided, so giving up is not observable.
public sealed partial class MutableDocument
{
    // Also bounds the walks of the open elements made for some start tags.
    private const int DirectMaxDepth = 256;

    // The open elements, the top-level nodes and the pending text of a direct parse. No hook runs while the first and last are in use; the
    // top-level list is taken out while the hooks run, as a hook may set markup too.
    private int[]? _directOpen;
    private List<int>? _directTops;
    private char[]? _directText;

    // For tests: whether the last markup was written directly.
    internal bool WroteFragmentDirectly { get; private set; }

    private static bool ParsesInBody(FragmentContext context) =>
        context.Namespace == ElementNamespace.Html && context.LocalName is not (
            "table" or "tbody" or "thead" or "tfoot" or "tr" or "caption" or "colgroup" or "template" or "select" or "option" or "optgroup" or
            "selectedcontent" or "head" or "html" or "frameset" or "textarea" or "title" or "style" or "script" or "xmp" or "iframe" or
            "noembed" or "noframes" or "noscript" or "plaintext");

    // The fragment, or the null node when the markup is the tree builder's.
    private MutableNode TryWriteFragment(SourceText source, ParseOptions options)
    {
        ParseLimits limits = options.Limits ?? source.Limits;
        var tokenizer = new HtmlTokenizer(source, new HtmlTokenizerOptions { Limits = limits });
        int[] open = _directOpen ??= new int[DirectMaxDepth];
        char[] text = _directText ??= new char[256];
        List<int> tops = _directTops ?? [];
        _directTops = null;
        int depth = 0;
        int textLength = 0;
        // The tree builder counts its fragment and its context's root against MaxNodes and MaxOpenElements.
        int nodes = 2;
        int attributes = 0;
        int formatting = 0;
        MutableNode fragment = CreateDocumentFragment();
        bool done = false;
        try
        {
            while (true)
            {
                HtmlTokenKind kind = tokenizer.Next(default);
                if (kind == HtmlTokenKind.Character)
                {
                    ReadOnlySpan<char> data = tokenizer.Data;
                    if (data.Contains('\0'))
                    {
                        break;
                    }

                    if (textLength + data.Length > text.Length)
                    {
                        Array.Resize(ref text, Math.Max(text.Length * 2, textLength + data.Length));
                    }

                    data.CopyTo(text.AsSpan(textLength));
                    textLength += data.Length;
                    continue;
                }

                if (textLength > 0)
                {
                    if (++nodes > limits.MaxNodes)
                    {
                        break;
                    }

                    DirectData(NodeKind.Text, text.AsSpan(0, textLength), open, depth, tops);
                    textLength = 0;
                }

                if (kind == HtmlTokenKind.StartTag)
                {
                    // Custom element reactions are queued in the order the copy from the parser's arena takes its slots: a document
                    // with a registry leaves elements that may be custom to it.
                    if (_ceRegistry is not null && tokenizer.Name.Contains('-'))
                    {
                        break;
                    }

                    int name = InternName(tokenizer.Name);
                    if (++nodes > limits.MaxNodes || depth + 1 >= Math.Min(DirectMaxDepth, limits.MaxOpenElements)
                        || !DirectStart(name, open, depth, out bool isVoid, out bool isFormatting))
                    {
                        break;
                    }

                    AttributeViewList list = tokenizer.Attributes;
                    int count = list.Count;
                    attributes += count;
                    if (attributes > limits.MaxTotalAttributes || (isFormatting && ++formatting >= limits.MaxActiveFormattingElements))
                    {
                        break;
                    }

                    int element = CreateElementAtom(ElementNamespace.Html, name);
                    DirectAdd(element, open, depth, tops);
                    if (!DirectAttributes(element, list, count))
                    {
                        break;
                    }

                    if (tokenizer.DuplicateAttributes.Count > 0)
                    {
                        _flags[element] |= F.DuplicateAttribute;
                    }

                    if (!isVoid)
                    {
                        open[depth++] = element;
                    }
                }
                else if (kind == HtmlTokenKind.EndTag)
                {
                    // Only the current node's own end tag: every other one has rules of its own.
                    if (depth == 0 || !tokenizer.Name.SequenceEqual(_names.NameOf(_name[open[depth - 1]])))
                    {
                        break;
                    }

                    DirectPop(open, --depth);
                }
                else if (kind == HtmlTokenKind.Comment)
                {
                    if (++nodes > limits.MaxNodes)
                    {
                        break;
                    }

                    DirectData(NodeKind.Comment, tokenizer.Data, open, depth, tops);
                }
                else if (kind == HtmlTokenKind.EndOfFile)
                {
                    done = true;
                    break;
                }
                else
                {
                    break;
                }
            }
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.LimitExceeded)
        {
            // The tree builder's path meets the same limit and reports it.
        }
        finally
        {
            _directText = text.Length <= 1 << 16 ? text : null;
            if (!done)
            {
                foreach (int top in tops)
                {
                    Release(Make(top));
                }

                Release(fragment);
                ReturnTops(tops);
            }
        }

        if (!done)
        {
            return default;
        }

        while (depth > 0)
        {
            DirectPop(open, --depth);
        }

        // As the copy from the parser's arena does: each top-level subtree has its attribute steps run while still detached.
        foreach (int top in tops)
        {
            FireAppendedAttributesInTree(top);
            AppendRaw(fragment.Slot, top);
        }

        ReturnTops(tops);
        return fragment;
    }

    private void ReturnTops(List<int> tops)
    {
        if (tops.Capacity <= 4096)
        {
            tops.Clear();
            _directTops = tops;
        }
    }

    private void DirectAdd(int node, int[] open, int depth, List<int> tops)
    {
        if (depth == 0)
        {
            tops.Add(node);
        }
        else
        {
            AppendRaw(open[depth - 1], node);
        }
    }

    // A node's height is known once it is closed: its parent takes it then.
    private void DirectPop(int[] open, int depth)
    {
        if (depth > 0 && _height[open[depth - 1]] < _height[open[depth]] + 1)
        {
            _height[open[depth - 1]] = _height[open[depth]] + 1;
        }
    }

    private void DirectData(NodeKind kind, ReadOnlySpan<char> data, int[] open, int depth, List<int> tops)
    {
        CheckValue(data.Length);
        int node = NewSlot(kind, ElementNamespace.Html, 0);
        DirectAdd(node, open, depth, tops);
        _dataOff[node] = PoolAdd(data);
        _dataLen[node] = data.Length;
    }

    private bool DirectAttributes(int element, AttributeViewList list, int count)
    {
        ReserveAttrs(element, count);
        for (int i = 0; i < count; i++)
        {
            AttributeView attribute = list[i];
            ReadOnlySpan<char> name = attribute.Name;
            // Both concern the custom element registry, which the copy from the parser's arena deals with.
            if (name.SequenceEqual("customelementregistry") || (_ceRegistry is not null && name.SequenceEqual("is")))
            {
                return false;
            }

            AddAttrCore(element, AttributeNamespace.None, InternName(name), attribute.Value);
        }

        return true;
    }

    // What "in body" does with a start tag, where that is no more than inserting the element into the current node. False for the rest.
    private bool DirectStart(int name, int[] open, int depth, out bool isVoid, out bool isFormatting)
    {
        isVoid = false;
        isFormatting = false;
        switch (name)
        {
            case N.Html or N.Base or N.Basefont or N.Bgsound or N.Link or N.Meta or N.Noframes or N.Script or N.Style or N.Template or N.Title
                or N.Body or N.Frameset or N.Plaintext or N.Form or N.Table or N.Textarea or N.Xmp or N.Iframe or N.Noembed or N.Noscript
                or N.Select or N.Option or N.Optgroup or N.Selectedcontent or N.Caption or N.Col or N.Colgroup or N.Frame or N.Head or N.Tbody
                or N.Td or N.Tfoot or N.Th or N.Thead or N.Tr or N.Math or N.Svg or N.Pre or N.Listing or N.Applet or N.Marquee or N.Object
                or N.Nobr or N.Rb or N.Rtc or N.Rp or N.Rt or N.Image:
                return false;

            case N.Area or N.Br or N.Embed or N.Img or N.Keygen or N.Wbr or N.Input or N.Param or N.Source or N.Track:
                isVoid = true;
                return true;

            case N.Hr:
                isVoid = true;
                return !DirectOpen(N.P, open, depth);

            case N.Address or N.Article or N.Aside or N.Blockquote or N.Center or N.Details or N.Dialog or N.Dir or N.Div or N.Dl
                or N.Fieldset or N.Figcaption or N.Figure or N.Footer or N.Header or N.Hgroup or N.Main or N.Menu or N.Nav or N.Ol or N.P
                or N.Search or N.Section or N.Summary or N.Ul:
                return !DirectOpen(N.P, open, depth);

            case >= N.H1 and <= N.H6:
                return !DirectOpen(N.P, open, depth) && (depth == 0 || _name[open[depth - 1]] is < N.H1 or > N.H6);

            case N.Li:
                // An open li is closed unless a list (a special element) stands between.
                for (int i = depth - 1; i >= 0 && _name[open[i]] is not (N.Ul or N.Ol); i--)
                {
                    if (_name[open[i]] == N.Li)
                    {
                        return false;
                    }
                }

                return !DirectOpen(N.P, open, depth);

            case N.Dd or N.Dt:
                for (int i = depth - 1; i >= 0 && _name[open[i]] != N.Dl; i--)
                {
                    if (_name[open[i]] is N.Dd or N.Dt)
                    {
                        return false;
                    }
                }

                return !DirectOpen(N.P, open, depth);

            case N.Button:
                return !DirectOpen(N.Button, open, depth);

            case N.A:
                isFormatting = true;
                return !DirectOpen(N.A, open, depth);

            case N.B or N.Big or N.Code or N.Em or N.Font or N.I or N.S or N.Small or N.Strike or N.Strong or N.Tt or N.U:
                isFormatting = true;
                return true;

            default:
                return true;
        }
    }

    private bool DirectOpen(int name, int[] open, int depth)
    {
        for (int i = 0; i < depth; i++)
        {
            if (_name[open[i]] == name)
            {
                return true;
            }
        }

        return false;
    }
}
