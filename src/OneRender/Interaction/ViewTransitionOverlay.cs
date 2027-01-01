using System.Linq;
using OneRender.Animation;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Interaction;

// The pseudo-element tree of a view transition (CSS View Transitions 1 section 3): a small tree of its own, laid out in the
// viewport and animated on the page's clock. Its styles are the cascade's answers for the pseudo-elements, over the user agent
// declarations of section 5 and those each transition adds.
internal sealed class ViewTransitionOverlay : IPseudoCascade
{
    private const string Inherited = "animation-duration: inherit; animation-fill-mode: inherit; animation-delay: inherit; "
        + "animation-timing-function: inherit; animation-iteration-count: inherit; animation-direction: inherit; animation-play-state: inherit; ";

    private readonly record struct Box(int Node, int Parent, ViewTransitionPseudoElement Pseudo, ViewTransitionGroup? Group, ViewTransitionGroup? Container);

    private readonly HtmlPageOptions _options;
    private readonly StyleTable _table;
    private readonly StyledTree _tree;
    private readonly AnimationController _motion;
    private readonly OneHtmlSource _source = new();
    private readonly List<Box> _boxes = [];
    private readonly Dictionary<int, ComputedStyle> _styles = [];
    private StyleSource _cascade;
    private Node _origin;
    private double _width;
    private double _height;
    private DocumentStyles? _keyframes;
    private FragmentTree? _fragments;

    public ViewTransitionOverlay(HtmlPageOptions options, StyleSource cascade, Node origin, double width, double height, IReadOnlyList<ViewTransitionGroup> groups, double now)
    {
        _options = options;
        _cascade = cascade;
        _table = new StyleTable(groups.Count * 4);
        _table.SetViewport(options.ViewportWidth, options.ViewportHeight);
        _table.PrefersDarkScheme = options.DarkScheme;
        _table.PageSchemes = cascade.PageSchemes;
        _table.SystemColors = options.EffectiveSystemColors;
        _table.ForcedColors = options.ForcedColors;
        _table.DevicePixelRatio = options.DevicePixelRatio;
        _table.Fonts = options.Fonts;
        _tree = new StyledTree(_table);
        _motion = new AnimationController { PseudoCascade = this };

        // ::view-transition is an absolutely positioned box over the viewport, not the root of a document: its tree has a plain root.
        _tree.AddRoot("div");
        Add(-1, new ViewTransitionPseudoElement(ViewTransitionPart.Root), null, null, "div");
        AddGroups(groups);

        SetKeyframes(groups);
        Restyle(cascade, origin, width, height, now);
        _motion.Tick(now);
        Layout();
    }

    // Each group goes under ::view-transition, or into the group-children box of the group that holds it, which has to exist first.
    private void AddGroups(IReadOnlyList<ViewTransitionGroup> groups)
    {
        var byName = new Dictionary<string, ViewTransitionGroup>(StringComparer.Ordinal);
        foreach (ViewTransitionGroup g in groups)
        {
            byName[g.Name] = g;
        }

        var siblings = new Dictionary<string, int>(StringComparer.Ordinal);
        int top = 0;
        foreach (ViewTransitionGroup g in groups)
        {
            if (g.Container is { } name && byName.ContainsKey(name))
            {
                siblings[name] = siblings.GetValueOrDefault(name) + 1;
            }
            else
            {
                top++;
            }
        }

        // The group-children box of each group placed so far that holds others.
        var holders = new Dictionary<string, int>(StringComparer.Ordinal);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        List<ViewTransitionGroup> pending = [.. groups];
        bool forced = false;
        while (pending.Count > 0)
        {
            var later = new List<ViewTransitionGroup>();
            foreach (ViewTransitionGroup g in pending)
            {
                string? wanted = g.Container is { } c && byName.ContainsKey(c) ? c : null;
                if (wanted is not null && !placed.Contains(wanted) && !forced)
                {
                    later.Add(g);
                    continue;
                }

                ViewTransitionGroup? container = wanted is not null && placed.Contains(wanted) ? byName[wanted] : null;
                int parent = container is null ? 0 : holders[wanted!];
                bool alone = (container is null ? top : siblings[wanted!]) == 1;
                bool holds = siblings.ContainsKey(g.Name);
                int group = Add(parent, new(ViewTransitionPart.Group, g.Name, g.Classes, alone), g, container, "div");
                int pair = Add(group, new(ViewTransitionPart.ImagePair, g.Name, g.Classes, !holds), g, container, "div");
                bool both = g.Old is not null && g.New is not null;
                if (g.Old is not null)
                {
                    Add(pair, new(ViewTransitionPart.Old, g.Name, g.Classes, !both), g, container, "canvas");
                }

                if (g.New is not null)
                {
                    Add(pair, new(ViewTransitionPart.New, g.Name, g.Classes, !both), g, container, "canvas");
                }

                // The group-children box comes after the image pair, so nested groups paint over the picture of the one that holds them.
                if (holds)
                {
                    holders[g.Name] = Add(group, new(ViewTransitionPart.GroupChildren, g.Name, g.Classes), g, container, "div");
                }

                placed.Add(g.Name);
            }

            // What is left holds itself, through an old and a new state that disagree: those go to the top.
            forced = later.Count == pending.Count;
            pending = later;
        }
    }

    public FragmentTree Fragments => _fragments!;

    /// <summary>The pictures the replaced boxes show, by node of the overlay's tree.</summary>
    public void CollectPictures(Dictionary<int, Painting.Picture> pictures)
    {
        pictures.Clear();
        foreach (Box box in _boxes)
        {
            if (box.Pseudo.Part == ViewTransitionPart.Old)
            {
                pictures[box.Node] = box.Group!.Old!;
            }
            else if (box.Pseudo.Part == ViewTransitionPart.New)
            {
                pictures[box.Node] = box.Group!.New!;
            }
        }
    }

    public bool HasUnfinished => _motion.HasUnfinished;

    public AnimationController Motion => _motion;

    // Samples the animations again after script changed one.
    public void Show(double now)
    {
        _motion.Tick(now, false);
        _motion.ClearChanges();
        Layout();
    }

    public int NodeOf(ViewTransitionPart part, string? name)
    {
        foreach (Box box in _boxes)
        {
            if (box.Pseudo.Part == part && (part == ViewTransitionPart.Root || box.Group!.Name == name))
            {
                return box.Node;
            }
        }

        return -1;
    }

    public string? SelectorOf(int node)
    {
        foreach (Box box in _boxes)
        {
            if (box.Node == node)
            {
                string kind = box.Pseudo.Part switch
                {
                    ViewTransitionPart.Root => "::view-transition",
                    ViewTransitionPart.Group => "::view-transition-group",
                    ViewTransitionPart.GroupChildren => "::view-transition-group-children",
                    ViewTransitionPart.ImagePair => "::view-transition-image-pair",
                    ViewTransitionPart.Old => "::view-transition-old",
                    _ => "::view-transition-new",
                };
                return box.Group is { } g ? kind + "(" + CssNames.Escape(g.Name) + ")" : kind;
            }
        }

        return null;
    }

    // A property of one box as it shows now: the animated value where an animation sets it, else the cascaded one.
    public string Value(int node, string property)
    {
        // The computed color-scheme keeps the order written (CSS Color Adjust 1 section 2.1), which only the cascade's style holds.
        if (property != "color-scheme"
            && Style.Properties.TryGet(property.ToLowerInvariant(), out Style.PropertyId id) && _motion.AffectsProperty(_tree, node, id))
        {
            var wanted = new Dictionary<int, bool> { [node] = true };
            Layout.Fragment fragment = default;
            foreach ((_, int index) in Painting.Painter.FragmentsOf(Fragments, wanted))
            {
                fragment = Fragments.Make(index);
            }

            return Style.ComputedStyleSerializer.Get(_tree.Make(node), Style.Properties.NameOf(id), fragment) ?? string.Empty;
        }

        return _styles.GetValueOrDefault(node)?.GetPropertyValue(property) ?? string.Empty;
    }

    // What the cascade gave one box, no animation applied.
    public string Cascaded(int node, string property) => _styles.GetValueOrDefault(node)?.GetPropertyValue(property) ?? string.Empty;

    // The user agent declarations of a part that shows no group yet.
    public static string UserAgentOf(ViewTransitionPart part) => UserAgent(new Box(0, -1, new ViewTransitionPseudoElement(part), null, null));

    // Cascades every box again: at the start, and when what a group shows moved or changed size.
    public void Restyle(StyleSource cascade, Node origin, double width, double height, double now)
    {
        _cascade = cascade;
        _origin = origin;
        _width = width;
        _height = height;
        _styles.Clear();
        ComputedStyle rootStyle = _cascade.GetStyle(_origin);
        StyleId root = Resolve(rootStyle, default, false, true);
        // The plain root takes what the document element hands down, its writing mode among it, so the pseudo-elements are laid out
        // in the same frame as the boxes they are contained in.
        StyleId plain = _table.GetAnonymous(root, DisplayType.Block);
        ComputedValues sized = _table[plain];
        sized.Height = Length.FromPx(_height);
        _tree.ReplaceStyle(0, _table.Derive(plain, in sized));
        var computed = new ComputedStyle[_boxes.Count];
        var ids = new StyleId[_boxes.Count];
        for (int i = 0; i < _boxes.Count; i++)
        {
            Box box = _boxes[i];
            int parent = box.Parent;
            computed[i] = _cascade.GetViewTransitionStyle(_origin, box.Pseudo, parent < 0 ? rootStyle : computed[parent], UserAgent(box));
            ids[i] = Resolve(computed[i], parent < 0 ? root : ids[parent], true, parent < 0);
            _styles[box.Node] = computed[i];
            _tree.ReplaceStyle(box.Node, ids[i]);
            if (box.Pseudo.Part is ViewTransitionPart.Old or ViewTransitionPart.New)
            {
                Painting.RectF picture = (box.Pseudo.Part == ViewTransitionPart.Old ? box.Group!.Old! : box.Group!.New!).Box;
                _tree.SetNatural(box.Node, picture.Width, picture.Height);
            }
        }

        // A keyframe may take a var() from what the pseudo-element inherits, which this cascade may have changed.
        _motion.KeyframesMayHaveChanged = true;
        _motion.Recalc(_tree, null, now);
        _motion.KeyframesMayHaveChanged = false;
    }

    public bool Tick(double now)
    {
        if (_motion.Tick(now) == MotionLevel.None)
        {
            return false;
        }

        Layout();
        return true;
    }

    public void LayOutAgain() => Layout();

    ComputedStyle? IPseudoCascade.CascadeOf(int node) => _styles.GetValueOrDefault(node);

    IReadOnlyList<ResolvedKeyframes?> IPseudoCascade.KeyframesOf(ComputedStyle style)
    {
        string[] names = style.GetPropertyValue("animation-name").Split(',', StringSplitOptions.TrimEntries);
        var list = new ResolvedKeyframes?[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string name = CssNames.Unescape(names[i].Trim('"'));
            if (name != "none")
            {
                list[i] = _cascade.ResolveKeyframes(style, name, i) ?? _keyframes?.ResolveKeyframes(style, name, i);
            }
        }

        return list;
    }

    // The keyframes of section 5, and each group's from section 7.3.3.
    private void SetKeyframes(IReadOnlyList<ViewTransitionGroup> groups)
    {
        var css = new System.Text.StringBuilder("<style>" + ViewTransitionKeyframes.UserAgent);
        foreach (ViewTransitionGroup g in groups)
        {
            if (g.Old is not null && g.New is not null)
            {
                ViewTransitionGroup? holder = g.Container is { } c ? groups.FirstOrDefault(other => other.Name == c) : null;
                ViewTransitionGeometry? within = holder is null ? null : holder.Old is null ? holder.NewGeometry : holder.OldGeometry;
                css.Append("@keyframes ").Append(CssNames.Escape(GroupKeyframes(g))).Append(" { from { ").Append(g.OldGeometry.Declarations(within)).Append(" } }");
                css.Append("@keyframes ").Append(CssNames.Escape(ChildrenKeyframes(g))).Append(" { from { ").Append(g.OldGeometry.BorderDeclarations).Append(" } }");
            }
        }

        _keyframes = DocumentStyles.Create(Document.Parse(css.Append("</style>").ToString()));
    }

    private static string GroupKeyframes(ViewTransitionGroup g) => "-ua-view-transition-group-anim-" + g.Name;

    private static string ChildrenKeyframes(ViewTransitionGroup g) => "-ua-view-transition-group-children-anim-" + g.Name;

    private static string UserAgent(in Box box)
    {
        ViewTransitionGroup? g = box.Group;
        bool both = g is { Old: not null, New: not null };
        switch (box.Pseudo.Part)
        {
            case ViewTransitionPart.Root:
                return "display: block; position: absolute; inset: 0";
            case ViewTransitionPart.Group:
                // Each state is placed in the holder's box of that same state: an element gone from the new one keeps its place in the holder.
                ViewTransitionGeometry? within = box.Container is not { } holder ? null
                    : holder.New is not null && (g?.New is not null || holder.Old is null) ? holder.NewGeometry : holder.OldGeometry;
                string group = "display: block; position: absolute; top: 0; left: 0; animation-duration: 0.25s; animation-fill-mode: both; "
                    + (g is null ? string.Empty : (g.New is not null ? g.NewGeometry : g.OldGeometry).Declarations(within));
                return both ? group + " animation-name: " + CssNames.Escape(GroupKeyframes(g!)) : group;
            case ViewTransitionPart.GroupChildren:
                return "display: block; position: absolute; inset: 0; border-style: solid; border-color: transparent; " + Inherited
                    + (g is null ? "border-width: 0" : (g.New is not null ? g.NewGeometry : g.OldGeometry).BorderDeclarations)
                    + (g is { ClipsX: true } ? "overflow-x: clip; " : string.Empty) + (g is { ClipsY: true } ? "overflow-y: clip; " : string.Empty)
                    + (both ? "animation-name: " + CssNames.Escape(ChildrenKeyframes(g!)) : string.Empty);
            case ViewTransitionPart.ImagePair:
                return "display: block; position: absolute; inset: 0; " + Inherited + (both ? "isolation: isolate" : string.Empty);
            default:
                string fade = box.Pseudo.Part == ViewTransitionPart.Old ? "-ua-view-transition-fade-out" : "-ua-view-transition-fade-in";
                return "display: block; position: absolute; inset-block-start: 0; inline-size: 100%; block-size: auto; " + Inherited
                    // A pseudo-element that does not exist has no animation of the transition's.
                    + (g is null ? string.Empty : "animation-name: " + fade + (both ? ", -ua-mix-blend-mode-plus-lighter" : string.Empty));
        }
    }

    private int Add(int parent, ViewTransitionPseudoElement pseudo, ViewTransitionGroup? group, ViewTransitionGroup? container, string tag)
    {
        StyledNode node = _tree.AddElement(_tree.Make(parent < 0 ? 0 : _boxes[parent].Node), tag);
        if (node.IsNull)
        {
            return parent;
        }

        _boxes.Add(new Box(node.Index, parent, pseudo, group, container));
        return _boxes.Count - 1;
    }

    private StyleId Resolve(ComputedStyle style, StyleId parent, bool hasParent, bool isRoot)
    {
        _source.Reset(style);
        return _table.Compute(style, 0, _source, parent, hasParent, isRoot);
    }

    private void Layout()
    {
        var boxes = new BoxTree(_tree);
        _fragments = new FragmentTree(boxes);
        var updater = new PipelineUpdater(_tree, boxes, _fragments, new BlockLayoutEngine(), _options.Fonts, _width, _height);
        boxes.Build(default);
        updater.LayoutAll(default);
    }

    internal static Node DocumentElement(Document document)
    {
        for (Node n = document.Root.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (n.IsElement)
            {
                return n;
            }
        }

        return default;
    }
}
