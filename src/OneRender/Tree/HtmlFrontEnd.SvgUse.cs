using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// SVG 2 section 5.6 (use) and HTML (an id names an element anywhere in its tree): a use, gradient or clip path of one inline svg can name an
// element of another, and a use can name an element of a separate SVG file. The SVG renderer, hit testing and geometry queries each read one
// svg's markup, so what an svg names but does not hold is copied into a <defs> at the end of its markup. A copy carries only what is declared
// on the element itself, so that it inherits from the use that shows it.
public sealed partial class HtmlFrontEnd
{
    /// <summary>The attribute that marks the appended definitions, which no element of the svg corresponds to.</summary>
    internal const string SvgCopyMarker = "data-or-copies";

    private const int MaxSvgCopies = 64;
    private const int MaxSvgFileDepth = 4;
    private const int MaxSvgCopyChars = 1 << 18;
    private const int MaxSvgCopiedCharsPerDocument = 1 << 24;
    private const int MaxSpriteFiles = 64;
    private const int MaxSpriteFileChars = 1 << 21;
    private const int MaxSpriteCharsPerDocument = 1 << 23;
    private const int MaxSpriteStyles = 64;

    // The ids some svg takes from outside itself with the copy each was last given (null: nothing drawable had the id), and the styled nodes of
    // those svgs: when a copy would now differ they are drawn again.
    private readonly Dictionary<(string Id, bool Dark), string?> _svgOutsideIds = new();
    private readonly Dictionary<int, int> _svgBorrowers = [];
    private int _svgCopiedChars;

    // The cascade of a referenced file for one target, null where the file has no style sheet.
    private readonly Dictionary<(Document File, int Target), DocumentStyles?> _spriteStyles = [];

    // Copies of the current cascade, by source node index; cleared whenever the cascade or the document changes.
    private readonly Dictionary<(int Node, bool Dark), string?> _svgCopies = new();
    private readonly Dictionary<(string Address, ImageRequestKind Kind), Document?> _spriteFiles = [];
    private int _spriteChars;

    // The files asked for that the host did not have, and the styled nodes of the svgs waiting for them.
    private readonly HashSet<(string Address, ImageRequestKind Kind)> _spriteMissing = [];
    private readonly HashSet<int> _spriteWaiters = [];

    // The svg image elements whose size is their picture's and whose picture had not arrived, with the svg that waits.
    private readonly Dictionary<int, (int Waiter, Node Image)> _pictureWaiters = [];

    private Func<Node, (double Width, double Height, double Ratio)?>? PictureSizes(int waiter, bool storedOrientation) =>
        Images is null ? null : image =>
        {
            if (TryPictureSize(image, storedOrientation, out (double Width, double Height, double Ratio) size))
            {
                return size;
            }

            if (_pictureWaiters.Count < MaxSpriteFiles)
            {
                _pictureWaiters[image.Index] = (waiter, image);
            }

            return null;
        };

    // The natural size of the picture an svg image element shows: the host's choice for the element, as for an img, else its href. False while
    // there is none to tell; true with a size of 0 for one that has no size of its own, with its ratio when it has only that.
    private bool TryPictureSize(Node image, bool storedOrientation, out (double Width, double Height, double Ratio) size)
    {
        size = default;
        if (!Images!.TryGetElementSource(image, out string address))
        {
            address = (image.GetAttribute("href") ?? image.GetAttribute("xlink:href"))?.Trim() ?? string.Empty;
            if (address.StartsWith('#'))
            {
                return false;
            }
        }

        if (address.Length == 0 || !Images.TryGetImage(address, storedOrientation, out Painting.ImageInfo picture))
        {
            return false;
        }

        size = Images.TryGetImageRatio(address, out double ratio) ? (0, 0, ratio) : (picture.Width, picture.Height, 0);

        return true;
    }

    /// <summary>True when <paramref name="element"/> or an ancestor of it is something an svg copies from outside itself.</summary>
    internal bool IsCopiedIntoSvg(LayoutNode element)
    {
        if (_svgOutsideIds.Count == 0)
        {
            return false;
        }

        for (LayoutNode a = element; !a.IsNull && a.IsElement; a = a.Parent)
        {
            if (a.GetAttribute("id") is { } id && (_svgOutsideIds.ContainsKey((id, false)) || _svgOutsideIds.ContainsKey((id, true))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// After an edit of the document: marks the borrowing svgs when an element one of them copies was added, removed, renamed or changed. Elements
    /// in shadow trees are not looked up again; such a page redraws them after any edit.
    /// </summary>
    internal void RefreshSvgCopies(StyleSource styles)
    {
        if (_svgOutsideIds.Count == 0)
        {
            return;
        }

        bool changed = HasShadowContent;
        foreach (((string id, bool dark), string? last) in _svgOutsideIds)
        {
            if (changed)
            {
                break;
            }

            LayoutNode target = styles.Document.GetElementById(id);
            changed = !string.Equals(target.IsNull || target.Namespace != ElementNamespace.Svg ? null : SvgCopyOf(target, styles, dark), last, StringComparison.Ordinal);
        }

        if (changed)
        {
            MarkSvgBorrowers();
        }
    }

    // A use instance (a symbol or a shape) inherits from the use, so only what is declared on the copied elements goes with it. A paint server,
    // clip path, mask, filter or marker keeps inheriting from where it stands.
    private string? SvgCopyOf(LayoutNode target, StyleSource styles, bool dark)
    {
        if (_svgCopies.TryGetValue((target.Index, dark), out string? copy))
        {
            return copy;
        }

        bool definition = target.LocalName is "linearGradient" or "radialGradient" or "pattern" or "clipPath" or "mask" or "filter" or "marker";
        ColorValue color = default;
        if (definition && !styles.IsNull && styles.GetStyle(target).GetValue("color") is { } value
            && CssColor.TryParse(value.Tokens, out CssColor parsed, dark ? SvgSerializer.DarkOptions : ColorParseOptions.Default))
        {
            color = SvgSerializer.ToColorValue(in parsed, dark);
        }

        return _svgCopies[(target.Index, dark)] = SvgSerializer.Serialize(target, _svgText, styles, color, dark, referenced: !definition, styleOf: definition ? null : SvgStyleOf(default), smil: SvgTimed,
            cascade: definition || styles.IsNull ? null : InstanceCascade(target, styles));
    }

    // SVG 2 section 5.6: what a use shows of an element is a shadow tree with that element as its root, so a rule reaches into it only by what
    // it says of the tree itself. The values it takes from the use are the renderer's inheritance; a var() or `inherit` reads where the element stands.
    private static Func<Node, ComputedStyle> InstanceCascade(Node root, StyleSource styles, Node hover = default, Node active = default)
    {
        var made = new Dictionary<int, ComputedStyle>();
        ComputedStyle Of(Node n)
        {
            if (made.TryGetValue(n.Index, out ComputedStyle? style))
            {
                return style;
            }

            // Down from the nearest styled ancestor, without recursion: the page decides how deep the tree is.
            var pending = new Stack<Node>();
            for (Node a = n; !made.ContainsKey(a.Index); a = a.Parent)
            {
                pending.Push(a);
                if (a.Index == root.Index)
                {
                    break;
                }
            }

            while (pending.TryPop(out Node next))
            {
                ComputedStyle parent = next.Index != root.Index ? made[next.Parent.Index] : styles.GetStyle(next.Parent.IsElement ? next.Parent : next);
                made[next.Index] = style = styles.GetInstanceStyle(next, root, parent, hover, active);
            }

            return style!;
        }

        return Of;
    }

    // The id the copy drawn for the use under the pointer goes by.
    private const string LitCopy = "or-use-lit";

    // SVG 2 section 5.6: :hover and :active match in the instance the user points at, not in the element it was made from, nor in other
    // instances. The pointer reaches the use element, so that is the one instance that has the states.
    private static (Node Use, bool Hover, bool Active) LitUse(StyleSource styles)
    {
        if (styles.IsNull)
        {
            return default;
        }

        (Node hover, Node active) = styles.Pointer;
        Node over = UseAbove(hover), pressed = UseAbove(active);
        Node use = over.IsNull ? pressed : over;
        return use.IsNull ? default : (use, !over.IsNull && over.Index == use.Index, !pressed.IsNull && pressed.Index == use.Index);

        static Node UseAbove(Node n)
        {
            while (n.IsElement && !(n.Namespace == ElementNamespace.Svg && n.LocalName == "use"))
            {
                n = n.FlatParent;
            }

            return n.IsElement ? n : default;
        }
    }

    // Whether the lit use shows something of this document that a copy can be made of.
    private static LayoutNode LocalTarget(LayoutNode svg, LayoutNode use)
    {
        if ((use.GetAttribute("href") ?? XLinkHref(use)) is not { Length: > 1 } href || href[0] != '#')
        {
            return default;
        }

        LayoutNode scope = svg.ContainingShadowRoot;
        LayoutNode target = scope.IsNull ? svg.Document!.GetElementById(href[1..]) : scope.GetElementById(href[1..]);
        return target.IsNull || target.Namespace != ElementNamespace.Svg || Contains(target, use) ? default : target;
    }

    private static Func<Node, string?>? LitUseTarget(StyleSource styles)
    {
        Node lit = LitUse(styles).Use;
        if (lit.IsNull)
        {
            return null;
        }

        return n => n.Index == lit.Index && !LocalTarget(n, n).IsNull ? "#" + LitCopy : null;
    }

    // The pointer is over, or presses, the one shape of an instance: the root and what is alone under it. Which of several shapes is under the
    // pointer is not told apart, so the states stop where the tree branches.
    private static Node PointedAt(Node root)
    {
        for (int depth = 0; depth < 64; depth++)
        {
            Node only = default;
            int count = 0;
            for (Node c = root.FirstChild; !c.IsNull && count < 2; c = c.NextSibling)
            {
                if (c.IsElement && c.LocalName is not ("title" or "desc" or "metadata"))
                {
                    only = c;
                    count++;
                }
            }

            if (count != 1)
            {
                break;
            }

            root = only;
        }

        return root;
    }

    // The target as this instance shows it now. Animations that run on the referenced elements show in the instance too.
    private string? InstanceCopy(LayoutNode target, StyleSource styles, bool dark, bool hover, bool active)
    {
        Node pointed = hover || active ? PointedAt(target) : default;
        Func<Node, StyledTree.SvgMotionState?>? animated = _tree.HasSvgMotion ? n => _tree.SvgStateOf(_tree.SvgMotionNodeOf(n.Index)) : null;
        return SvgSerializer.Serialize(target, _svgText, styles, dark: dark, referenced: true, styleOf: SvgStyleOf(default), smil: SvgTimed, animated: animated,
            cascade: InstanceCascade(target, styles, hover ? pointed : default, active ? pointed : default));
    }

    // Appends the copy under a name of its own; false when it has no id to rename or is over the limit.
    private static bool AppendNamed(StringBuilder copies, string copy, string id, string name)
    {
        var written = new StringBuilder(" id=\"");
        SvgSerializer.Escape(written, id, true);
        string original = written.Append('"').ToString();
        int at = copy.IndexOf(original, StringComparison.Ordinal);
        if (at < 0 || copies.Length + copy.Length > MaxSvgCopyChars)
        {
            return false;
        }

        copies.Append(copy, 0, at).Append(" id=\"").Append(name).Append('"').Append(copy, at + original.Length, copy.Length - at - original.Length);
        return true;
    }

    // A use of an element of its own svg is drawn from that element where it stands, styled for that place. Where its instance is styled
    // otherwise, the use is pointed at a copy styled as the instance.
    private string CopyLocalInstances(LayoutNode svg, int idx, string markup, StyleSource styles, bool dark, StringBuilder copies)
    {
        if (styles.IsNull)
        {
            return markup;
        }

        LayoutNode scope = svg.ContainingShadowRoot;
        HashSet<string>? done = null;
        // What the targets are written as is bounded together: a page chooses how many there are and how large.
        int guard = 0, made = 0, examined = 0;
        (Node litUse, bool hover, bool active) = LitUse(styles);
        List<int>? moving = _tree.SvgMovingUses(idx);
        for (LayoutNode n = svg; !n.IsNull && examined <= MaxSvgCopyChars && guard++ < SvgSerializer.MaxNodes; n = NextWithin(n, svg))
        {
            if (n.Kind != NodeKind.Element || n.LocalName != "use" || (!litUse.IsNull && n.Index == litUse.Index) || moving?.Contains(n.Index) == true || (n.GetAttribute("href") ?? XLinkHref(n)) is not { Length: > 1 } href
                || href[0] != '#' || !(done ??= new(StringComparer.Ordinal)).Add(href) || done.Count > MaxSvgCopies)
            {
                continue;
            }

            string id = href[1..];
            LayoutNode target = scope.IsNull ? svg.Document!.GetElementById(id) : scope.GetElementById(id);
            if (target.IsNull || target.Namespace != ElementNamespace.Svg || !Contains(svg, target) || Contains(target, n)
                || SvgCopyOf(target, styles, dark) is not { } instance || (examined += instance.Length) > MaxSvgCopyChars || copies.Length + instance.Length > MaxSvgCopyChars
                || string.Equals(instance, SvgSerializer.Serialize(target, _svgText, styles, dark: dark, referenced: true, styleOf: SvgStyleOf(default), smil: SvgTimed), StringComparison.Ordinal))
            {
                continue;
            }

            string name = "or-use-" + (made + 1);
            string? shown = _tree.HasSvgMotion ? InstanceCopy(target, styles, dark, false, false) : instance;
            if (shown is null || !AppendNamed(copies, shown, id, name))
            {
                continue;
            }

            made++;
            markup = UsesPointedAt(markup, href, name);
        }

        if (moving is not null)
        {
            markup = CopyMovingInstances(svg, moving, markup, styles, dark, copies);
        }

        // The use under the pointer has a copy of its own, which the serializer has already pointed it at.
        if (!litUse.IsNull && moving?.Contains(litUse.Index) != true && Contains(svg, litUse) && LocalTarget(svg, litUse) is { IsNull: false } pointed
            && (InstanceCopy(pointed, styles, dark, hover, active) is not { } litCopy
                || (!_tree.HasSvgMotion && string.Equals(litCopy, SvgSerializer.Serialize(pointed, _svgText, styles, dark: dark, referenced: true, styleOf: SvgStyleOf(default), smil: SvgTimed), StringComparison.Ordinal))
                || !AppendNamed(copies, litCopy, pointed.GetAttribute("id")!, LitCopy)))
        {
            // The states change nothing, or there is no copy to show: the use goes back to the element.
            markup = UsesPointedAt(markup, "#" + LitCopy, pointed.GetAttribute("id")!);
        }

        return markup;
    }

    private static LayoutNode NextWithin(LayoutNode n, LayoutNode root)
    {
        if (!n.FirstChild.IsNull)
        {
            return n.FirstChild;
        }

        while (n.Index != root.Index && n.NextSibling.IsNull)
        {
            n = n.Parent;
        }

        return n.Index == root.Index ? default : n.NextSibling;
    }

    // Repoints the use elements alone: a gradient or a textPath that names the same id still means the element itself.
    private static string UsesPointedAt(string markup, string href, string id)
    {
        var sb = new StringBuilder(markup.Length + 32);
        int from = 0;
        for (int at = markup.IndexOf("<use ", StringComparison.Ordinal); at >= 0; at = markup.IndexOf("<use ", from, StringComparison.Ordinal))
        {
            int end = markup.IndexOf('>', at);
            if (end < 0)
            {
                break;
            }

            sb.Append(markup, from, at - from).Append(PointedAtCopy(markup[at..end], href, id));
            from = end;
        }

        return sb.Append(markup, from, markup.Length - from).ToString();
    }

    /// <summary>Marks every svg that copies something from outside itself, so that its markup is made again.</summary>
    internal void MarkSvgBorrowers()
    {
        foreach (int i in _svgBorrowers.Keys)
        {
            if (i < _tree.Capacity && !_tree.IsFreeSlot(i) && _tree.ReplacedOf(i) == ReplacedKind.Svg)
            {
                _tree.MarkStyleDirty(i);
            }
        }
    }

    // The markup of an inline svg with what it takes from elsewhere (the fonts of its text too), and then the transforms that depend on its elements' bounds.
    private string? WithSvgReferences(LayoutNode svg, int idx, string? markup, StyleSource styles, bool dark)
    {
        markup = WithSvgCopies(svg, idx, markup, styles, dark);
        // SVG text is not shaped here, so nothing else would ask for the @font-face files only it names.
        if (markup is not null && markup.Contains("<text", StringComparison.Ordinal))
        {
            (_tree.Styles.Fonts as Text.TextFontProvider)?.Catalog.LoadFacesNamedIn(markup);
        }

        if (markup is null || !markup.Contains(Interaction.SvgHitScene.TransformMarker, StringComparison.Ordinal))
        {
            return markup;
        }

        // The markup of an inline svg has no size where only CSS gives it one; the rasterizer writes it later.
        SvgSerializer.TransformReference(svg, styles.IsNull ? null : styles.GetStyle(svg), out double width, out double height);
        return Interaction.SvgHitScene.ResolveTransforms(markup, _tree.Styles, width, height);
    }

    private string? WithSvgCopies(LayoutNode svg, int idx, string? markup, StyleSource styles, bool dark)
    {
        if (markup is null || !(markup.Contains("href=", StringComparison.Ordinal) || markup.Contains("url(", StringComparison.Ordinal)))
        {
            return markup;
        }

        int close = markup.LastIndexOf("</svg>", StringComparison.Ordinal);
        if (close < 0)
        {
            return markup;
        }

        var copies = new StringBuilder();
        markup = CopySpriteFileTargets(svg, idx, markup, dark, copies);
        markup = CopyLocalInstances(svg, idx, markup, styles, dark, copies);
        close = markup.LastIndexOf("</svg>", StringComparison.Ordinal);

        var ids = new List<string>();
        CollectReferencedIds(markup, ids);
        CollectReferencedIds(copies.ToString(), ids);
        LayoutNode scope = svg.ContainingShadowRoot;
        int taken = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            if (Defines(markup, id) || Defines(copies.ToString(), id))
            {
                continue;
            }

            LayoutNode target = scope.IsNull ? svg.Document!.GetElementById(id) : scope.GetElementById(id);
            string? copy = target.IsNull || target.Namespace != ElementNamespace.Svg ? null : SvgCopyOf(target, styles, dark);

            // Recorded also when nothing has the id: an element added later must redraw this svg.
            _svgBorrowers.TryAdd(idx, 0);
            _svgOutsideIds[(id, dark)] = copy;
            if (copy is null || Contains(target, svg))
            {
                continue;
            }

            if (copy is null)
            {
                continue;
            }

            if (taken == MaxSvgCopies || copies.Length + copy.Length > MaxSvgCopyChars)
            {
                _tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "inline svg: the elements it takes from other svgs are over the limit; the rest are not drawn");
                break;
            }

            copies.Append(copy);
            taken++;
            CollectReferencedIds(copy, ids);
        }

        // Every svg holds its own copy, so what all of them hold together is bounded too.
        int held = _svgBorrowers.GetValueOrDefault(idx);
        if (_svgCopiedChars - held + copies.Length > MaxSvgCopiedCharsPerDocument)
        {
            _tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "inline svg: the document's svgs take too much from one another; some icons are not drawn");
            copies.Clear();
        }

        if (held != 0 || copies.Length != 0)
        {
            _svgCopiedChars += copies.Length - held;
            _svgBorrowers[idx] = copies.Length;
        }

        return copies.Length == 0
            ? markup
            : new StringBuilder(markup.Length + copies.Length + 32).Append(markup, 0, close).Append("<defs ").Append(SvgCopyMarker).Append("=\"\">")
                .Append(copies).Append("</defs>").Append(markup, close, markup.Length - close).ToString();
    }

    private static bool Contains(LayoutNode ancestor, LayoutNode node)
    {
        for (LayoutNode a = node; !a.IsNull; a = a.Parent)
        {
            if (a.Index == ancestor.Index)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Defines(string markup, string id) => markup.Contains(" id=\"" + id + "\"", StringComparison.Ordinal);

    // The ids a piece of markup names: url(#id) in any attribute or style, and href="#id" or xlink:href="#id". The list is also the worklist
    // of the copies, so it only grows.
    private static void CollectReferencedIds(string s, List<string> ids)
    {
        foreach (string prefix in (ReadOnlySpan<string>)["href=\"#", "url(#", "url(&quot;#", "url('#"])
        {
            for (int i = s.IndexOf(prefix, StringComparison.Ordinal); i >= 0 && ids.Count < 256; i = s.IndexOf(prefix, i, StringComparison.Ordinal))
            {
                int start = i + prefix.Length, end = start;
                while (end < s.Length && end - start <= 128 && s[end] is not (')' or '"' or '\'' or '&' or ' ' or ';'))
                {
                    end++;
                }

                if (end > start && end - start <= 128)
                {
                    string id = s.Substring(start, end - start);
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }

                i = start;
            }
        }
    }

    // A use of "file.svg#name": the element is copied under a name of its own and the use is pointed at the copy. Only a file of the
    // document's origin is asked for, and only the host supplies it.
    private string CopySpriteFileTargets(LayoutNode svg, int idx, string markup, bool dark, StringBuilder copies)
    {
        if (_tree.Lookups is not { } resolver)
        {
            return markup;
        }

        HashSet<string>? done = null;
        LayoutNode n = svg.FirstChild;
        int guard = 0, files = 0;
        while (!n.IsNull && guard++ < SvgSerializer.MaxNodes)
        {
            if (n.Kind == NodeKind.Element && n.LocalName == "use" && (n.GetAttribute("href") ?? XLinkHref(n)) is { } href
                && IsFileReference(href) && (done ??= new(StringComparer.Ordinal)).Add(href) && done.Count <= MaxSvgCopies
                && CopyFileTarget(resolver, idx, null, href, dark, copies, ref files, 0) is { } local)
            {
                markup = PointedAtCopy(markup, href, local);
            }

            if (!n.FirstChild.IsNull)
            {
                n = n.FirstChild;
                continue;
            }

            while (!n.IsNull)
            {
                LayoutNode next = n.NextSibling;
                if (!next.IsNull)
                {
                    n = next;
                    break;
                }

                n = n.Parent;
                if (n.Index == svg.Index)
                {
                    n = default;
                }
            }
        }

        return CopyPaintFileTargets(resolver, idx, markup, dark, copies, ref files);
    }

    // "file.svg#name", or a file alone: SVG 2 section 5.5 then has the use stand for the file's root element.
    private static bool IsFileReference(string href) =>
        href.IndexOf('#', StringComparison.Ordinal) is int hash && (hash < 0 ? href.Trim().EndsWith(".svg", StringComparison.OrdinalIgnoreCase) : hash > 0 && hash < href.Length - 1);

    // Copies what a use names in another file and returns the id the copy goes by; null when there is nothing to copy. References the
    // copied elements make to further files are relative to the file they stand in.
    private string? CopyFileTarget(IResourceResolver resolver, int idx, string? from, string href, bool dark, StringBuilder copies, ref int files, int depth)
    {
        if (ResourceAddress.IsDangling(href, from ?? _tree.DocumentBaseUrl))
        {
            return null;
        }

        int hash = href.IndexOf('#', StringComparison.Ordinal);
        string reference = (hash < 0 ? href : href[..hash]).Trim();
        if (from is not null)
        {
            reference = ResourceAddress.Resolve(from, reference);
        }

        if (depth > MaxSvgFileDepth || SpriteAddress(reference) is not { } address || SpriteFile(resolver, address, idx) is not { } file)
        {
            return null;
        }

        LayoutNode target = hash < 0 ? RootSvg(file) : file.GetElementById(href[(hash + 1)..]);
        if (target.IsNull || target.Namespace != ElementNamespace.Svg)
        {
            return null;
        }

        string name = "or-file-" + (++files) + "-" + target.GetAttribute("id");
        StyleSource styles = hash < 0 ? default : SpriteStyles(file, target);
        if (SvgSerializer.Serialize(target, _svgText, styles, dark: dark, referenced: true, idOverride: name) is not { } copy || copies.Length + copy.Length > MaxSvgCopyChars)
        {
            return null;
        }

        if (target.GetAttribute("id") is null && copy.StartsWith("<" + target.LocalName, StringComparison.Ordinal))
        {
            var id = new StringBuilder(" id=\"");
            SvgSerializer.Escape(id, name, true);
            copy = copy.Insert(1 + target.LocalName.Length, id.Append('"').ToString());
        }

        int guard = 0;
        var walk = new Stack<LayoutNode>();
        walk.Push(target);
        while (walk.Count > 0 && guard++ < SvgSerializer.MaxNodes)
        {
            LayoutNode n = walk.Pop();
            for (LayoutNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                walk.Push(c);
            }

            if (n.Kind != NodeKind.Element || n.LocalName is not ("use" or "image") || (n.GetAttribute("href") ?? XLinkHref(n)) is not { } inner
                || inner.StartsWith('#') || inner.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (n.LocalName == "image")
            {
                copy = WithReference(copy, inner, ResourceAddress.IsDangling(inner, address) ? "data:," : ResourceAddress.Resolve(address, inner));
            }
            else if (files < MaxSvgCopies && IsFileReference(inner) && CopyFileTarget(resolver, idx, address, inner, dark, copies, ref files, depth + 1) is { } further)
            {
                copy = PointedAtCopy(copy, inner, further);
            }
        }

        copies.Append(copy);
        CopyNamedInFile(file, target, copy, dark, copies);
        return name;
    }

    // SVG 2 section 5.6.1: the style sheets of the referenced file style what is copied from it, and Selectors 4 section 9.5 makes the element the
    // reference's fragment names that file's :target. Only a file that has a style element is cascaded; nothing further is fetched for it.
    private StyleSource SpriteStyles(Document file, LayoutNode target)
    {
        if (_spriteStyles.TryGetValue((file, target.Index), out DocumentStyles? known))
        {
            return known is null ? default : new StyleSource(known);
        }

        if (_spriteStyles.Count >= MaxSpriteStyles)
        {
            return default;
        }

        bool styled = false;
        for (LayoutNode n = file.DocumentElement; !n.IsNull && !styled; n = NextInTree(n))
        {
            styled = n.Kind == NodeKind.Element && n.LocalName == "style";
        }

        DocumentStyles? made = styled
            ? DocumentStyles.Create(file, new StyleContext { Target = target }, new StyleSourceOptions { DeclarationValidator = StyleValidation.Validator })
            : null;
        _spriteStyles[(file, target.Index)] = made;
        return made is null ? default : new StyleSource(made);
    }

    private static LayoutNode NextInTree(LayoutNode n)
    {
        if (!n.FirstChild.IsNull)
        {
            return n.FirstChild;
        }

        while (!n.IsNull && n.NextSibling.IsNull)
        {
            n = n.Parent;
        }

        return n.IsNull ? default : n.NextSibling;
    }

    private static string PointedAtCopy(string markup, string href, string id) => WithReference(markup, href, "#" + id);

    private static string WithReference(string markup, string written, string now)
    {
        var from = new StringBuilder("href=\"");
        SvgSerializer.Escape(from, written, true);
        var to = new StringBuilder("href=\"");
        SvgSerializer.Escape(to, now, true);
        return markup.Replace(from.Append('"').ToString(), to.Append('"').ToString(), StringComparison.Ordinal);
    }

    private static LayoutNode RootSvg(Document file)
    {
        LayoutNode root = file.DocumentElement;
        LayoutNode body = root.FirstChild;
        while (!body.IsNull && body.LocalName != "body")
        {
            body = body.NextSibling;
        }

        for (LayoutNode n = body.IsNull ? default : body.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (n.Kind == NodeKind.Element && n.Namespace == ElementNamespace.Svg && n.LocalName == "svg")
            {
                return n;
            }
        }

        return default;
    }

    // What a copied element names (a gradient, another symbol) is in the same file.
    private void CopyNamedInFile(Document file, LayoutNode target, string copy, bool dark, StringBuilder copies)
    {
        var ids = new List<string>();
        CollectReferencedIds(copy, ids);
        for (int i = 0; i < ids.Count && i < MaxSvgCopies; i++)
        {
            LayoutNode inner = file.GetElementById(ids[i]);
            if (!inner.IsNull && inner.Namespace == ElementNamespace.Svg && !Contains(inner, target) && !Defines(copies.ToString(), ids[i])
                && SvgSerializer.Serialize(inner, _svgText, dark: dark, referenced: true) is { } more && copies.Length + more.Length <= MaxSvgCopyChars)
            {
                copies.Append(more);
                CollectReferencedIds(more, ids);
            }
        }
    }

    // SVG 2 section 13.1: fill, stroke, the markers and the effects of an element may name a paint server or effect in another file,
    // as url(file.svg#id). It is copied like a use target and the reference pointed at the copy.
    private string CopyPaintFileTargets(IResourceResolver resolver, int idx, string markup, bool dark, StringBuilder copies, ref int files)
    {
        Dictionary<string, string?>? done = null;
        for (int at = markup.IndexOf("url(", StringComparison.Ordinal); at >= 0 && (done?.Count ?? 0) < MaxSvgCopies; at = markup.IndexOf("url(", at + 4, StringComparison.Ordinal))
        {
            int end = markup.IndexOf(')', at + 4);
            if (end < 0 || end - at > 2048)
            {
                continue;
            }

            ReadOnlySpan<char> inner = markup.AsSpan(at + 4, end - at - 4).Trim();
            foreach (string quote in (ReadOnlySpan<string>)["&quot;", "&apos;", "&#39;", "\"", "'"])
            {
                if (inner.Length >= 2 * quote.Length && inner.StartsWith(quote, StringComparison.Ordinal) && inner.EndsWith(quote, StringComparison.Ordinal))
                {
                    inner = inner[quote.Length..^quote.Length].Trim();
                    break;
                }
            }

            // The markup is XML around CSS: the address is what both spell, and dangling markup is judged on the whole of it.
            string address = ComputedValueText.Unescaped(ResourceAddress.DecodeMarkup(inner));
            int hash = address.IndexOf('#');
            if (hash <= 0 || hash == address.Length - 1)
            {
                continue;
            }

            string written = markup.Substring(at, end + 1 - at);
            if ((done ??= new(StringComparer.Ordinal)).ContainsKey(written))
            {
                continue;
            }

            done[written] = null;
            if (ResourceAddress.IsDangling(address, _tree.DocumentBaseUrl) || SpriteAddress(address[..hash]) is not { } fileAddress
                || SpriteFile(resolver, fileAddress, idx) is not { } file)
            {
                continue;
            }

            LayoutNode target = file.GetElementById(Uri.UnescapeDataString(address[(hash + 1)..]));
            if (target.IsNull || target.Namespace != ElementNamespace.Svg
                || target.LocalName is not ("linearGradient" or "radialGradient" or "pattern" or "marker" or "filter" or "clipPath" or "mask"))
            {
                continue;
            }

            string name = "or-file-" + (++files).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (SvgSerializer.Serialize(target, _svgText, dark: dark, referenced: true, idOverride: name) is not { } copy || copies.Length + copy.Length > MaxSvgCopyChars)
            {
                continue;
            }

            done[written] = "url(#" + name + ")";
            copies.Append(copy);
            CopyNamedInFile(file, target, copy, dark, copies);
        }

        if (done is not null)
        {
            foreach ((string written, string? local) in done)
            {
                if (local is not null)
                {
                    markup = markup.Replace(written, local, StringComparison.Ordinal);
                }
            }
        }

        return markup;
    }

    // The address to ask the host for, or null when it is another origin's (browsers do not load a use across origins, nor from data:).
    private string? SpriteAddress(string reference)
    {
        if (reference.Length == 0 || reference.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (ResourceAddress.IsDangling(reference, _tree.DocumentBaseUrl))
        {
            return null;
        }

        string address = ResourceAddress.Resolve(_tree.DocumentBaseUrl, reference);
        bool relative = address.IndexOf(':', StringComparison.Ordinal) is var colon && (colon < 0 || address.AsSpan(0, colon).IndexOfAny('/', '?') >= 0)
            && !address.StartsWith("//", StringComparison.Ordinal);
        if (relative)
        {
            return address;
        }

        return Uri.TryCreate(_tree.DocumentAddress, UriKind.Absolute, out Uri? page) && Uri.TryCreate(address, UriKind.Absolute, out Uri? file)
            && string.Equals(page.Scheme, file.Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(page.Host, file.Host, StringComparison.OrdinalIgnoreCase)
            && page.Port == file.Port
            ? address
            : null;
    }

    // HTML's parser puts xlink:href in the XLink namespace, where a plain attribute lookup does not find it.
    private static string? XLinkHref(LayoutNode element)
    {
        foreach (Attr a in element.Attributes)
        {
            if (a.QualifiedName == "xlink:href")
            {
                return a.Value.ToString();
            }
        }

        return null;
    }

    private Document? SpriteFile(IResourceResolver resolver, string address, int waiter, ImageRequestKind kind = ImageRequestKind.Default)
    {
        (string, ImageRequestKind) key = (address, kind);
        if (_spriteFiles.TryGetValue(key, out Document? known))
        {
            return known;
        }

        // Files that are missing count too, so that a page cannot have the host asked without end.
        if (!_spriteMissing.Contains(key) && _spriteFiles.Count + _spriteMissing.Count >= MaxSpriteFiles)
        {
            _tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "inline svg: the document names too many SVG files; the rest are not read");
            return null;
        }

        if (!TryGetSvgFile(resolver, address, kind, out string? source) || source is null)
        {
            _spriteMissing.Add(key);
            _spriteWaiters.Add(waiter);
            return null;
        }

        _spriteMissing.Remove(key);
        if (source.Length > MaxSpriteFileChars || source.Length > MaxSpriteCharsPerDocument - _spriteChars)
        {
            _tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "inline svg: a referenced SVG file is over the size limit and is not read");
            return _spriteFiles[key] = null;
        }

        _spriteChars += source.Length;
        // An XML file whose root is some other element is read inside an svg element, so that its svg elements are read as such.
        bool foreign = source.StartsWith("<html", StringComparison.Ordinal) || source.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase)
            || (!source.Contains("<svg", StringComparison.Ordinal) && source.TrimStart().StartsWith('<'));
        return _spriteFiles[key] = Document.Parse("<!DOCTYPE html><body>" + (foreign ? "<svg>" : "") + source);
    }

    private static bool TryGetSvgFile(IResourceResolver resolver, string address, ImageRequestKind kind, out string? source) =>
        kind == ImageRequestKind.Default ? resolver.TryGetSvg(address, out source) : resolver.TryGetSvg(address, kind, out source);

    /// <summary>
    /// Asks again for the SVG files that were not there when a <c>use</c> named them, and marks the svgs that waited when one is there now.
    /// </summary>
    internal bool SpriteFilesArrived(IResourceResolver resolver)
    {
        bool arrived = false;
        if (_pictureWaiters.Count > 0 && Images is not null)
        {
            foreach ((int key, (int waiter, Node image)) in _pictureWaiters)
            {
                if (TryPictureSize(image, storedOrientation: false, out _))
                {
                    _pictureWaiters.Remove(key);
                    if (waiter < _tree.Capacity && !_tree.IsFreeSlot(waiter) && _tree.ReplacedOf(waiter) == ReplacedKind.Svg)
                    {
                        _tree.MarkStyleDirty(waiter);
                        arrived = true;
                    }
                }
            }
        }

        if (_spriteMissing.Count == 0)
        {
            return arrived;
        }

        bool files = false;
        foreach ((string address, ImageRequestKind kind) in _spriteMissing)
        {
            files |= TryGetSvgFile(resolver, address, kind, out string? source) && source is not null;
        }

        if (files)
        {
            foreach (int i in _spriteWaiters)
            {
                if (i == ReferenceWaiter)
                {
                    _tree.SvgDefsVersion++;
                }
                else if (i < _tree.Capacity && !_tree.IsFreeSlot(i) && _tree.ReplacedOf(i) == ReplacedKind.Svg)
                {
                    _tree.MarkStyleDirty(i);
                }
            }

            _spriteWaiters.Clear();
        }

        return arrived || files;
    }
}
