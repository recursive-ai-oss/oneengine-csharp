using OneRender.Animation;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// The elements of an inline svg that CSS Animations 1 or CSS Transitions 1 can move, and the markup of a drawing with what their
// effects show.
public sealed partial class HtmlFrontEnd
{
    private readonly List<LayoutNode> _svgMoving = [];
    private Func<Node, Animation.Smil.SmilOverride?>? _svgTimed;

    /// <summary>The page's SVG animations; drawings are written with what they show.</summary>
    internal Animation.Smil.SmilController? Smil { get; set; }

    private Func<Node, Animation.Smil.SmilOverride?>? SvgTimed => Smil is { HasAnimations: true } smil ? _svgTimed ??= smil.Of : null;

    /// <summary>
    /// Has the drawings that show a changed element written again: the svg it is in, and those that copy what it defines.
    /// </summary>
    internal void MarkTimed(StyledTree tree, Node element)
    {
        Node container = Animation.Smil.SmilController.Container(element);
        if (container.IsNull)
        {
            return;
        }

        StyledNode drawn = tree.FindBySource(container.Index);
        if (!drawn.IsNull)
        {
            tree.MarkSvgDirty(drawn.Index);
        }

        for (Node n = element; !n.IsNull && n.Index != container.Index; n = n.Parent)
        {
            if (drawn.IsNull || n.HasAttribute("id") || n.LocalName is "defs" or "symbol")
            {
                // Other drawings hold copies of it: they are read and written again.
                _svgDefsStale = true;
                RemakeUses(tree);
                break;
            }
        }
    }

    // The drawings with a use element are written again, from new copies of what they name.
    private void RemakeUses(StyledTree tree)
    {
        if (_svgCopies.Count == 0)
        {
            return;
        }

        _svgCopies.Clear();
        MarkUseDrawings(tree);
    }

    // Also after the rules changed: an instance may be styled otherwise although no element's own style is.
    internal static void MarkUseDrawings(StyledTree tree)
    {
        int node = tree.Root.IsNull ? -1 : 0;
        while (node >= 0)
        {
            if (tree.ReplacedOf(node) == ReplacedKind.Svg && tree.ReplacedSourceOf(node)?.Contains("<use", StringComparison.Ordinal) == true)
            {
                tree.MarkSvgDirty(node);
            }

            int next = tree.FirstChildOf(node);
            while (next < 0 && node >= 0)
            {
                next = tree.NextSiblingOf(node);
                node = next < 0 ? tree.ParentOf(node) : node;
            }

            node = next;
        }
    }

    // The elements of drawings that script has just animated, while their nodes are made.
    private HashSet<int>? _svgScripted;

    /// <summary>
    /// Gives each of these elements of a drawing a node, as declared motion does, so that effects made by script reach it (Web Animations 1
    /// section 4.5: any element can be a target). Each drawing is read once, however many of its elements are named.
    /// </summary>
    internal void ReachDrawn(StyledTree tree, HashSet<int> elements)
    {
        StyleSource styles = _current;
        var drawings = new SortedSet<int>();
        foreach (int source in elements)
        {
            LayoutNode element = styles.Document.GetNode(source);
            if (element.IsNull || element.Namespace != ElementNamespace.Svg || !tree.FindBySource(source).IsNull || tree.SvgMotionNodeOf(source) >= 0)
            {
                continue;
            }

            for (LayoutNode above = element.Parent; !above.IsNull; above = above.Parent)
            {
                StyledNode box = tree.FindBySource(above.Index);
                if (!box.IsNull)
                {
                    if (tree.ReplacedOf(box.Index) == ReplacedKind.Svg)
                    {
                        drawings.Add(box.Index);
                    }

                    break;
                }
            }
        }

        _svgScripted = elements;
        foreach (int node in drawings)
        {
            LayoutNode svg = styles.Document.GetNode(tree.SourceIndexOf(node));
            SvgMarkup(tree, node, svg, styles, tree.StyleOf(node), null, sync: true);
        }

        _svgScripted = null;
    }

    // The markup of an inline svg; with `sync`, the nodes of the elements that can move are brought up to date from what it was made of.
    private static readonly int SvgAnimationNameId = PropertyIds.Get("animation-name"), SvgTransitionDurationId = PropertyIds.Get("transition-duration"),
        SvgTransitionDelayId = PropertyIds.Get("transition-delay");

    private string? SvgMarkup(StyledTree tree, int node, LayoutNode element, StyleSource styles, StyleId style, Func<Node, ComputedStyle, string?>? motion, bool sync)
    {
        _svgMoving.Clear();
        Action<Node, ComputedStyle>? visit = null;
        if (sync)
        {
            visit = (n, cascaded) =>
            {
                if (cascaded.IsDeclared(SvgAnimationNameId) || cascaded.IsDeclared(SvgTransitionDurationId) || cascaded.IsDeclared(SvgTransitionDelayId)
                    || _svgScripted?.Contains(n.Index) == true
                    || (tree.HasSvgMotion && (n.Index == element.Index ? tree.SvgStateOf(node) is not null : tree.SvgMotionNodeOf(n.Index) >= 0)))
                {
                    _svgMoving.Add(n);
                }
            };
        }

        Func<Node, StyledTree.SvgMotionState?>? animated = tree.HasSvgMotion
            ? n => n.Index == element.Index ? tree.SvgStateOf(node) : tree.SvgStateOf(tree.SvgMotionNodeOf(n.Index))
            : null;
        bool dark = tree.Styles[style].DarkScheme;
        var percent = new List<SvgPercentTransform>();
        string? markup = SvgSerializer.Serialize(element, _svgText, styles, tree.Styles[style].Color, dark, motion, percent, lengths: SvgLengthsOf(tree, style), styleOf: SvgStyleOf(style), visit: visit, animated: animated, cssMask: SvgCssMaskOf(styles, style), smil: SvgTimed, pictureSize: PictureSizes(node, tree.Styles[style].ImageOrientationNone), retarget: MovingUseTarget(tree, node, LitUseTarget(styles)), cache: tree.SvgWritesOf(node));
        markup = WithSvgReferences(element, node, markup, styles, dark);
        SvgPercentTransforms.Attach(markup, percent);
        if (VisitedSvgStyles(element, styles) is { } visitedStyle)
        {
            var shifts = new List<SvgPercentTransform>();
            string? visited = WithSvgReferences(element, node, SvgSerializer.Serialize(element, _svgText, styles, tree.Styles[style].Color, dark, motion, shifts, lengths: SvgLengthsOf(tree, style), visitedStyle: visitedStyle, styleOf: SvgStyleOf(style), animated: animated, cssMask: SvgCssMaskOf(styles, style), smil: SvgTimed, pictureSize: PictureSizes(node, tree.Styles[style].ImageOrientationNone), retarget: MovingUseTarget(tree, node, LitUseTarget(styles))), styles, dark);
            SvgPercentTransforms.Attach(visited, shifts);
            tree.SetVisitedDrawing(node, SvgPercentTransforms.Same(visited, markup) ? null : visited);
        }
        else
        {
            tree.SetVisitedDrawing(node, null);
        }
        tree.NoteSvgInk(node, markup, tree.Styles[style].Color);
        if (sync && (_svgMoving.Count > 0 || tree.HasSvgMotion))
        {
            SyncSvgMotion(tree, node, element, styles, style);
            if (SyncSvgInstances(tree, node, element, styles, style))
            {
                // The markup above was written before the instances had nodes: once more, with each pointed at its copy.
                return SvgMarkup(tree, node, element, styles, style, motion, sync: false);
            }
        }

        return markup;
    }

    // Gives each element that can move, and each element between it and the svg, its node, with the computed style it has now.
    private void SyncSvgMotion(StyledTree tree, int owner, LayoutNode root, StyleSource styles, StyleId rootStyle)
    {
        var needed = new HashSet<int>();
        var ordered = new List<LayoutNode>();
        bool rootMoves = false;
        foreach (LayoutNode moving in _svgMoving)
        {
            if (moving.Index == root.Index)
            {
                rootMoves = true;
                continue;
            }

            for (LayoutNode n = moving; !n.IsNull && n.Index != root.Index && needed.Add(n.Index); n = n.Parent)
            {
                ordered.Add(n);
            }
        }

        // Document order puts a parent before its children.
        ordered.Sort(static (a, b) => a.Document!.PlaceOf(a.Index).CompareTo(b.Document!.PlaceOf(b.Index)));
        tree.KeepSvgNodes(owner, needed);

        if (!rootMoves && ordered.Count == 0)
        {
            return;
        }

        ComputedStyle rootCascade = styles.GetStyle(root);
        Dictionary<string, string> rootValues = SvgValuesOf(tree, root, rootCascade, rootStyle, null, isRoot: true, out SvgLengthEnv lengths);
        if (rootMoves)
        {
            StyledTree.SvgMotionState state = tree.SvgRootState(owner);
            TakeSvgStyle(tree, state, rootValues, lengths, rootStyle, restyle: false);
        }

        var parents = new Dictionary<int, (StyleId Style, Dictionary<string, string> Values)> { [root.Index] = (rootStyle, rootValues) };
        foreach (LayoutNode n in ordered)
        {
            if (!parents.TryGetValue(n.Parent.Index, out (StyleId Style, Dictionary<string, string> Values) parent))
            {
                continue;
            }

            ComputedStyle cascaded = styles.GetStyle(n);
            int node = tree.SvgMotionNodeOf(n.Index);
            StyleId style = Resolve(cascaded, parent.Style, true, false);
            if (tree.Styles[parent.Style].Display.IsNone && !tree.Styles[style].Display.IsNone)
            {
                // What is under an element that is not rendered runs nothing either.
                style = DisplayNoneStyle(style);
            }

            // What defs and symbol hold is not rendered where it stands, but runs for the use elements that draw it (SVG 2 section 5.5).
            if (n.LocalName is "defs" or "symbol" && tree.Styles[style].Display.IsNone && !tree.Styles[parent.Style].Display.IsNone)
            {
                style = parent.Style;
            }

            StyledTree.SvgMotionState? state = tree.SvgStateOf(node);
            int above = n.Parent.Index == root.Index ? owner : tree.SvgMotionNodeOf(n.Parent.Index);
            if (state is not null && state.Owner != owner && above >= 0)
            {
                tree.MoveSvgMotionNode(state, owner, above);
            }

            if (state is null)
            {
                state = above < 0 ? null : tree.AddSvgMotionNode(owner, above, style, n.Index);
                if (state is null)
                {
                    continue;
                }
            }

            Dictionary<string, string> values = SvgValuesOf(tree, n, cascaded, style, parent.Values, isRoot: false, out SvgLengthEnv own);
            tree.SetComputedSource(state.Node, cascaded);
            TakeSvgStyle(tree, state, values, own, style, restyle: true);
            parents[n.Index] = (style, values);
        }
    }

    // What the node was becomes its before-change style (CSS Transitions 1 section 3). The effects look at the node again in any case:
    // its row may have to be made again from the new style.
    private static void TakeSvgStyle(StyledTree tree, StyledTree.SvgMotionState state, Dictionary<string, string> values, SvgLengthEnv lengths, StyleId style, bool restyle)
    {
        state.OldStyle = tree.StyleOf(state.Node);
        state.OldValues = state.Added || !SameSvgValues(state.Values, values) ? state.Values : values;
        state.Values = values;
        state.Lengths = lengths;
        if (restyle)
        {
            tree.ReplaceStyle(state.Node, style);
        }

        tree.SvgRestyled.Add(state.Node);
    }

    private static bool SameSvgValues(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> kv in a)
        {
            if (!b.TryGetValue(kv.Key, out string? other) || !string.Equals(kv.Value, other, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // The custom properties and the computed SVG properties of one element: the cascade, then the presentation attribute, then (for the
    // inherited ones) the parent's value (SVG 2 section 6).
    private static Dictionary<string, string> SvgValuesOf(StyledTree tree, LayoutNode element, ComputedStyle cascaded, StyleId style, Dictionary<string, string>? parent, bool isRoot, out SvgLengthEnv lengths)
    {
        // Sized at once: one is made for each element that can move, at every look at its drawing.
        var values = new Dictionary<string, string>(SvgValues.Names.Length + (cascaded.CustomProperties?.Count ?? 0), StringComparer.Ordinal);
        if (cascaded.CustomProperties is { } custom)
        {
            foreach (KeyValuePair<string, string> kv in custom)
            {
                values[kv.Key] = kv.Value;
            }
        }

        lengths = SvgLengthsOf(tree, style);
        ref readonly ComputedValues v = ref tree.Styles[style];
        double fontSize = v.Zoom > 0 ? v.FontSize / v.Zoom : v.FontSize;
        foreach (string name in SvgValues.Names)
        {
            string? text = null;
            if (cascaded.IsDeclared(name) && cascaded.GetValue(name) is { IsInitial: false } declared)
            {
                text = declared.Text;
            }
            else if (element.GetAttribute(name) is { } attribute)
            {
                text = attribute;
            }
            else if (isRoot && cascaded.GetValue(name) is { IsInitial: false } inherited)
            {
                text = inherited.Text;
            }
            else if (parent is not null && SvgValues.IsInherited(name))
            {
                values[name] = parent[name];
                continue;
            }

            values[name] = text is null ? SvgValues.Initial(name) : SvgValues.Normalize(name, text, lengths, fontSize, v.Color, v.DarkScheme);
        }

        return values;
    }

    /// <summary>
    /// Makes the markup of the drawings whose animated values or current colour changed again; true when any did. The cost is that
    /// drawing's alone: no style of the page is computed and no box made.
    /// </summary>
    internal bool RemakeSvgs(StyledTree tree, bool noteChange)
    {
        StyleSource styles = _current;
        tree.MarkRecolouredSvgs();
        bool reread = _svgDefsStale;
        if (reread)
        {
            RereadSvgDefs(tree);
        }

        if (tree.SvgDirty.Count == 0)
        {
            return reread;
        }

        foreach (int node in tree.SvgDirty)
        {
            int source = tree.IsFreeSlot(node) ? -1 : tree.SourceIndexOf(node);
            if (source < 0 || styles.IsNull || tree.ReplacedOf(node) != ReplacedKind.Svg)
            {
                continue;
            }

            tree.SvgRemakes++;
            LayoutNode element = styles.Document.GetNode(source);
            StyleId style = tree.StyleOf(node);
            Func<Node, ComputedStyle, string?>? motion = null;
            SvgSerializer.ReadSize(element, out double w, out double h, out _);
            double vw = double.IsNaN(w) ? 300 : w, vh = double.IsNaN(h) ? 150 : h;
            motion = (n, cs) => OffsetTransformOf(n, cs, style, vw, vh);
            string? markup = SvgMarkup(tree, node, element, styles, style, motion, sync: false);
            if (!SvgPercentTransforms.Same(markup, tree.ReplacedSourceOf(node)))
            {
                tree.SetReplacedSource(node, markup);
                if (noteChange)
                {
                    tree.NoteReplaced(node);
                }
            }
        }

        tree.SvgSettled();
        return true;
    }
}
