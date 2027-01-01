using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// SVG 2 section 5.6: the instance a use element makes is a tree of its own, and CSS animations and transitions run on its elements apart
// from those on the elements they were made from. An instance whose cascade declares either gets nodes of its own, as the elements of a
// drawing that can move do, and its use is drawn from a copy written with what those nodes show.
public sealed partial class HtmlFrontEnd
{
    private const int MaxSvgInstanceNodes = 1024;

    // Gives the elements of the drawing's moving instances their nodes, styled as they are now; true when it has any such instance.
    private bool SyncSvgInstances(StyledTree tree, int owner, LayoutNode svg, StyleSource styles, StyleId rootStyle)
    {
        var uses = new List<int>();
        var kept = new HashSet<int>();
        LayoutNode scope = svg.ContainingShadowRoot;
        int guard = 0, examined = 0;
        for (LayoutNode n = svg; !styles.IsNull && !n.IsNull && guard++ < SvgSerializer.MaxNodes && uses.Count < MaxSvgCopies; n = NextWithin(n, svg))
        {
            if (n.Kind != NodeKind.Element || n.LocalName != "use" || LocalTarget(svg, n) is not { IsNull: false } target || !Contains(svg, target))
            {
                continue;
            }

            Func<Node, ComputedStyle> cascade = InstanceCascade(target, styles);
            bool moves = false;
            for (LayoutNode m = target; !m.IsNull && !moves && examined++ < MaxSvgInstanceNodes; m = NextWithin(m, target))
            {
                if (m.IsElement && m.Namespace == ElementNamespace.Svg)
                {
                    ComputedStyle declared = cascade(m);
                    moves = declared.IsDeclared("animation-name") || declared.IsDeclared("transition-duration") || declared.IsDeclared("transition-delay");
                }
            }

            if (moves && AddInstanceNodes(tree, owner, svg, n, target, cascade, styles, rootStyle, kept))
            {
                uses.Add(n.Index);
            }
        }

        tree.KeepSvgInstances(owner, kept, uses);
        return uses.Count > 0;
    }

    private bool AddInstanceNodes(StyledTree tree, int owner, LayoutNode svg, LayoutNode use, LayoutNode target, Func<Node, ComputedStyle> cascade,
        StyleSource styles, StyleId rootStyle, HashSet<int> kept)
    {
        // The instance inherits from the use, so first the style and values the use has, from the svg down.
        var above = new Stack<LayoutNode>();
        for (LayoutNode a = use; !a.IsNull && a.Index != svg.Index; a = a.Parent)
        {
            above.Push(a);
        }

        StyleId style = rootStyle;
        Dictionary<string, string> values = SvgValuesOf(tree, svg, styles.GetStyle(svg), rootStyle, null, isRoot: true, out _);
        while (above.TryPop(out LayoutNode a))
        {
            int node = tree.SvgMotionNodeOf(a.Index);
            if (node >= 0 && tree.SvgStateOf(node) is { } state)
            {
                (style, values) = (tree.StyleOf(node), state.Values);
            }
            else
            {
                ComputedStyle declared = styles.GetStyle(a);
                style = Resolve(declared, style, true, false);
                values = SvgValuesOf(tree, a, declared, style, values, isRoot: false, out _);
            }
        }

        var parents = new Dictionary<int, (StyleId Style, Dictionary<string, string> Values, int Node)>();
        for (LayoutNode m = target; !m.IsNull && kept.Count < MaxSvgInstanceNodes; m = NextWithin(m, target))
        {
            if (!m.IsElement || m.Namespace != ElementNamespace.Svg)
            {
                continue;
            }

            (StyleId Style, Dictionary<string, string> Values, int Node) parent = (style, values, owner);
            if (m.Index != target.Index && !parents.TryGetValue(m.Parent.Index, out parent))
            {
                continue;
            }

            ComputedStyle cascaded = cascade(m);
            StyleId own = Resolve(cascaded, parent.Style, true, false);
            // A symbol is not rendered where it stands, and is as the root of an instance (SVG 2 section 5.5).
            if (m.LocalName == "symbol" && m.Index == target.Index && tree.Styles[own].Display.IsNone)
            {
                own = parent.Style;
            }

            int node = tree.SvgInstanceNodeOf(use.Index, m.Index);
            StyledTree.SvgMotionState? state = tree.SvgStateOf(node);
            if (state is not null && state.Owner != owner)
            {
                tree.MoveSvgMotionNode(state, owner, parent.Node);
            }

            state ??= tree.AddSvgInstanceNode(owner, parent.Node, own, use.Index, m.Index);
            if (state is null)
            {
                continue;
            }

            state.Cascade = cascaded;
            Dictionary<string, string> computed = SvgValuesOf(tree, m, cascaded, own, parent.Values, isRoot: false, out SvgLengthEnv lengths);
            tree.SetComputedSource(state.Node, cascaded);
            TakeSvgStyle(tree, state, computed, lengths, own, restyle: true);
            parents[m.Index] = (own, computed, state.Node);
            kept.Add(state.Node);
        }

        return parents.Count > 0;
    }

    // Points each use with a moving instance at the copy of its own.
    private static Func<Node, string?>? MovingUseTarget(StyledTree tree, int owner, Func<Node, string?>? otherwise) =>
        tree.SvgMovingUses(owner) is not { } moving ? otherwise
            : n => moving.Contains(n.Index) ? "#" + MovingCopy(n.Index) : otherwise?.Invoke(n);

    private static string MovingCopy(int use) => "or-use-of-" + use.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string CopyMovingInstances(LayoutNode svg, List<int> moving, string markup, StyleSource styles, bool dark, StringBuilder copies)
    {
        foreach (int index in moving)
        {
            LayoutNode use = styles.Document.GetNode(index);
            if (use.IsNull || LocalTarget(svg, use) is not { IsNull: false } target)
            {
                continue;
            }

            string? copy = SvgSerializer.Serialize(target, _svgText, styles, dark: dark, referenced: true, styleOf: SvgStyleOf(default), smil: SvgTimed,
                animated: n => _tree.SvgStateOf(_tree.SvgInstanceNodeOf(index, n.Index)), cascade: InstanceCascade(target, styles));
            string id = target.GetAttribute("id")!;
            if (copy is null || !AppendNamed(copies, copy, id, MovingCopy(index)))
            {
                // No copy to show: the use goes back to the element.
                markup = UsesPointedAt(markup, "#" + MovingCopy(index), id);
            }
        }

        return markup;
    }
}
