using System.Numerics;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Painting;

// The captured picture of part of a page: its items in the coordinates of the page, and the border box they show (CSS View
// Transitions 1 section 7.7). What the items draw outside the box is its ink overflow.
internal sealed class Picture
{
    public readonly DisplayList List = new();
    public RectF Box;

    // The page's own picture ends at the edges of its box (the snapshot containing block): what lies beyond was not on show.
    public bool Bounded;

    // Nothing transforms the element, so its place is the layout's and lands on whole pixels as the page's boxes do.
    public bool Snaps;

    // The canvas under the page, for a picture of the whole page.
    public (RectF Rect, PaintColor Color)? Canvas;
}

// An element whose picture follows the page: it is painted again at every paint.
internal sealed record LiveCapture(int Node, bool Root, Picture Picture);

// What the painter needs to know about an active view transition.
internal sealed class ViewTransitionPaint
{
    // While the new state is not yet captured the page shows the picture taken of the old one.
    public Picture? Frozen;

    // The document element is captured: the page is seen only through the pseudo-elements.
    public bool HideDocument;

    // The other captured elements, which the pseudo-elements show in their place.
    public readonly HashSet<int> Hidden = [];

    public readonly List<LiveCapture> Live = [];

    // The tree of pseudo-elements, laid out in the viewport, and the pictures its replaced boxes show.
    public FragmentTree? Overlay;
    public readonly Dictionary<int, Picture> Pictures = [];

    public readonly Painter OverlayPainter = new();
    public readonly Painter CapturePainter = new();

    // The transitions of single elements, by the element's node: each is painted where its element is.
    public readonly Dictionary<int, ViewTransitionPaint> Scopes = [];

    // Every element the pseudo-elements of a running transition show in its place.
    public readonly HashSet<int> AllHidden = [];
}

public sealed partial class Painter
{
    private const ulong FrozenSalt = 0x9E3779B97F4A7C15UL;
    private const ulong OverlaySalt = 0xC2B2AE3D27D4EB4FUL;
    private const ulong PictureSalt = 0x165667B19E3779F9UL;
    private const int PartPicture = 38;

    private HashSet<int>? _hidden;
    private Dictionary<int, Picture>? _pictures;
    private Dictionary<int, ViewTransitionPaint>? _scopedViewTransitions;
    private ViewTransitionPaint? _ownScope;
    private PaintOptions _scopedPage;
    private int _captureRoot = -1;
    private bool _barsAbove;
    private bool _pagePicture;
    private bool _inFrame;
    private (RectF Rect, PaintColor Color)? _canvasBacking;

    // Where the tree this painter draws over another one starts in it.
    private Vector2 _nestedOrigin;

    int IBoxMatrixSource.CapturedRoot => _captureRoot;

    // The page as the transition shows it: what is left of the document, then the pseudo-element tree above everything (CSS View
    // Transitions 1 section 4.2).
    private void PaintTransition(ViewTransitionPaint transition, FragmentTree fragments, DisplayList list, PaintOptions options, CancellationToken cancellationToken)
    {
        _cullUsed = false;
        if (transition.Frozen is { } frozen)
        {
            PaintCanvasOf(frozen, list, ItemId.Of(0, 5, 1), options.InFrame);
            list.Append(frozen.List, list.IdSalt ^ FrozenSalt);
            PaintViewportBarsAbove(fragments, list, in options, painted: false);
            return;
        }

        HashSet<int> hidden = transition.Hidden;
        if (transition.Scopes.Count > 0)
        {
            hidden = transition.AllHidden;
            hidden.Clear();
            hidden.UnionWith(transition.Hidden);
            foreach (ViewTransitionPaint scope in transition.Scopes.Values)
            {
                hidden.UnionWith(scope.Hidden);
                CaptureLive(scope, fragments, transition.Scopes, in options, cancellationToken);
            }
        }

        if (!transition.HideDocument)
        {
            _scopedViewTransitions = transition.Scopes.Count > 0 ? transition.Scopes : null;
            _scopedPage = options;
            _barsAbove = true;
            try
            {
                PaintCore(fragments, list, options with { Hidden = hidden }, cancellationToken, clear: false);
            }
            finally
            {
                _barsAbove = false;
                if (_scopedViewTransitions is not null)
                {
                    _scopedViewTransitions = null;
                    _journalPending = false;
                    _prepassClean = false;
                }
            }
        }

        CaptureLive(transition, fragments, transition.Scopes, in options, cancellationToken);

        if (transition.Overlay is { } overlay)
        {
            var above = new PaintOptions(options.ViewportWidth, options.ViewportHeight)
            {
                Images = options.Images,
                Fonts = options.Fonts,
                DevicePixelRatio = options.DevicePixelRatio,
                Pictures = transition.Pictures,
                InFrame = options.InFrame,
            };
            // Chrome, observed: the root's stable scrollbar gutters stay the canvas's, above the pseudo-element tree as below it.
            bool clipped = PushViewportGutterClip(list, fragments.Boxes, options.ViewportWidth, options.ViewportHeight, 0, options.ViewportHeight, ItemId.Of(0, 5, 3));
            transition.OverlayPainter.PaintNested(overlay, list, in above, list.IdSalt ^ OverlaySalt, cancellationToken);
            if (clipped)
            {
                list.PopClip();
            }
        }

        PaintViewportBarsAbove(fragments, list, in options, painted: !transition.HideDocument);
    }

    // The viewport's scrollbars belong to the window, not to the page: no picture holds them, they stay above the pseudo-element tree, and
    // they show while the document itself is seen only through pictures.
    private void PaintViewportBarsAbove(FragmentTree fragments, DisplayList list, in PaintOptions options, bool painted)
    {
        int n = fragments.Count;
        if (n == 0)
        {
            return;
        }

        _tree = fragments;
        _undecoratedStamp++;
        _list = list;
        _boxes = fragments.Boxes;
        EnsureCapacity(n);
        _vw = options.ViewportWidth;
        _vh = options.ViewportHeight;
        _scroll = options.Scroll;
        if (!painted)
        {
            _patchCount = 0;
            _scopes = 0;
        }

        PaintViewportScrollbars();
        _vbStart = -1;
    }

    // A picture holds the transitions running on elements inside what it shows, as they look now.
    private static void CaptureLive(ViewTransitionPaint transition, FragmentTree fragments, Dictionary<int, ViewTransitionPaint> scopes, in PaintOptions options, CancellationToken cancellationToken)
    {
        if (transition.Live.Count == 0)
        {
            return;
        }

        var wanted = new Dictionary<int, LiveCapture>(transition.Live.Count);
        foreach (LiveCapture live in transition.Live)
        {
            live.Picture.List.Clear();
            wanted[live.Node] = live;
        }

        foreach ((LiveCapture live, int fragment) in FragmentsOf(fragments, wanted))
        {
            Painter painter = transition.CapturePainter;
            // The transitions of scopes inside what is captured show in its picture, but not the pseudo-elements of this one.
            if (scopes.Count > 0)
            {
                painter._ownScope = transition;
                painter._scopedViewTransitions = scopes;
                painter._scopedPage = options;
            }

            try
            {
                painter.Capture(fragments, live.Root ? -1 : fragment, live.Picture, transition.Hidden, in options, cancellationToken);
            }
            finally
            {
                painter._scopedViewTransitions = null;
                painter._ownScope = null;
            }
        }
    }

    private ViewTransitionPaint? ScopedViewTransitionOf(int f) =>
        _scopedViewTransitions is { } scopes && _tree.BoxOf(f) is int box && box >= 0 && scopes.TryGetValue(_boxes.NodeIndexOf(box), out ViewTransitionPaint? scope) && scope != _ownScope ? scope : null;

    // A scope whose old state still shows, or which takes part in its own transition, is painted as a picture or as its pseudo-elements
    // alone, under its own transforms; its content is not walked.
    private bool PaintScopeInstead(int top)
    {
        int f = _stack[top].Fragment;
        if (ScopedViewTransitionOf(f) is not { } scope || (scope.Frozen is null && !scope.HideDocument))
        {
            return false;
        }

        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(f)).Values;
        _stack[top].Outer = _scroll is not null && PushOuterTransform(f, in v);
        if (v.CreatesEffectContext)
        {
            _stack[top].FxOuter = EnterTransform(f, in v);
        }

        // The picture or the pseudo-elements show the outlines of the scope and of what is in it.
        _outlineHead[f] = -1;
        if (scope.Frozen is { } frozen)
        {
            _list.Append(frozen.List, FrozenSalt ^ (ulong)f);
        }
        else
        {
            PaintScopeOverlay(f, scope);
        }

        return true;
    }

    // The box a scoped transition's pseudo-elements are laid out in, relative to the element's border box: its padding box without the
    // scrollbar gutters, the containing block of an absolutely positioned child of the element (CSS View Transitions 2 section 6.3).
    internal static Rect ScopeBox(FragmentTree fragments, int f)
    {
        Rect box = fragments.BorderBoxOf(f);
        Insets border = fragments.BorderOf(f);
        int index = fragments.BoxOf(f);
        ScrollbarBits.PhysicalGuttersOf(fragments.Boxes, index, in fragments.Boxes.Make(index).Values, out double left, out double right, out double bottom);
        return new Rect(border.Left + left, border.Top,
            Math.Max(0, box.Width - border.Horizontal - left - right), Math.Max(0, box.Height - border.Vertical - bottom));
    }

    // The pseudo-element tree of a scoped transition, over the element's padding box.
    private void PaintScopeOverlay(int f, ViewTransitionPaint scope)
    {
        if (scope.Overlay is not { } overlay || !ScopeRoom())
        {
            return;
        }

        Rect box = ScopeBox(_tree, f);
        var above = new PaintOptions(box.Width, box.Height)
        {
            Images = _scopedPage.Images,
            Fonts = _scopedPage.Fonts,
            DevicePixelRatio = _scopedPage.DevicePixelRatio,
            Pictures = scope.Pictures,
        };
        _list.PushTransform(Id2(f, PartPicture, 1), Matrix3x2.CreateTranslation((float)(_absX[f] + box.X), (float)(_absY[f] + box.Y)));
        scope.OverlayPainter._nestedOrigin = new Vector2((float)(_absX[f] + box.X), (float)(_absY[f] + box.Y));
        scope.OverlayPainter.PaintNested(overlay, _list, in above, OverlaySalt ^ (ulong)(f + 1), default);
        _list.PopTransform();
    }

    // The first fragment of each wanted element.
    internal static IEnumerable<(T Wanted, int Fragment)> FragmentsOf<T>(FragmentTree fragments, Dictionary<int, T> wanted)
    {
        BoxTree boxes = fragments.Boxes;
        var found = new HashSet<int>();
        for (int i = 0; i < fragments.Count && found.Count < wanted.Count; i++)
        {
            if ((FragmentKind)fragments.KindOf(i) == FragmentKind.Box && fragments.BoxOf(i) is int box && box >= 0
                && boxes.NodeIndexOf(box) is int node && wanted.TryGetValue(node, out T? value) && found.Add(node))
            {
                yield return (value, i);
            }
        }
    }

    // Takes the picture of one element (fragment), or of the whole page as the viewport shows it (-1). Elements in <paramref
    // name="hidden"/> have pictures of their own and are left out.
    internal void Capture(FragmentTree fragments, int fragment, Picture picture, HashSet<int>? hidden, in PaintOptions page, CancellationToken cancellationToken)
    {
        PaintOptions options = page with { Transition = null, Hidden = hidden, CapturePlusOne = fragment + 1, PagePicture = fragment < 0, Tags = false, Editing = null, HostEditing = null };
        _journalValid = false;
        PaintCore(fragments, picture.List, in options, cancellationToken);
        picture.Bounded = fragment < 0;
        picture.Canvas = _canvasBacking;
        if (fragment < 0)
        {
            picture.Box = new RectF(0, 0, (float)page.ViewportWidth, (float)page.ViewportHeight);
        }
        else
        {
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            for (int f = fragment; f >= 0; f = fragments.NextOfBoxOf(f))
            {
                Rect box = fragments.BorderBoxOf(f);
                (left, top) = (Math.Min(left, _absX[f]), Math.Min(top, _absY[f]));
                (right, bottom) = (Math.Max(right, _absX[f] + box.Width), Math.Max(bottom, _absY[f] + box.Height));
            }

            picture.Box = new RectF((float)left, (float)top, (float)(right - left), (float)(bottom - top));
        }
    }

    // Whether the fragment is one of the captured element's own.
    private bool IsCaptured(int fragment) =>
        fragment == _captureRoot || (_captureRoot >= 0 && _tree.BoxOf(fragment) is int box && box >= 0 && box == _tree.BoxOf(_captureRoot));

    // CSS View Transitions 1 section 7.9 and CSS Transforms 2 section 4: the map from a fragment's border box, its corner at the origin,
    // to where the transforms and perspective of its ancestors show it, flattened where the 3D rendering context ends. False when the
    // chain stays in the plane. The tree is the one this painter last painted.
    internal bool SpatialMapOf(FragmentTree fragments, int fragment, out Matrix4x4 map)
    {
        (_tree, _boxes) = (fragments, fragments.Boxes);
        Matrix4x4 m = Matrix4x4.Identity;
        bool spatial = false;
        for (int f = fragment, guard = 0; f >= 0 && guard < 512; guard++)
        {
            if ((FragmentKind)_tree.KindOf(f) == FragmentKind.Box && _tree.BoxOf(f) >= 0 && ((IBoxMatrixSource)this).OwnMatrix(f, out Matrix4x4 own))
            {
                m *= own;
                spatial |= own.M13 != 0 || own.M23 != 0 || own.M31 != 0 || own.M32 != 0 || own.M14 != 0 || own.M24 != 0 || own.M43 != 0;
            }

            int parent = ThreeDimensional.ParentOf(this, f);
            if (parent < 0)
            {
                m = ThreeDimensional.Flatten(in m);
                f = _tree.ParentOf(f);
                continue;
            }

            if (((IBoxMatrixSource)this).ChildPerspective(parent, out Matrix4x4 perspective))
            {
                m *= perspective;
                spatial = true;
            }

            Box box = _boxes.Make(_tree.BoxOf(parent));
            if (!box.IsTransformable || !box.Values.UsesPreserve3D)
            {
                m = ThreeDimensional.Flatten(in m);
            }

            f = parent;
        }

        map = Matrix4x4.CreateTranslation((float)_absX[fragment], (float)_absY[fragment], 0) * ThreeDimensional.Flatten(in m);
        return spatial;
    }

    // How far the transforms of a fragment and its ancestors move it, or null when they do more than move it.
    private Vector2? TranslationOf(int f)
    {
        Vector2 moved = _nestedOrigin;
        for (int a = f; a >= 0; a = _tree.ParentOf(a))
        {
            if (_tree.BoxOf(a) >= 0 && ((IBoxMatrixSource)this).OwnMatrix(a, out Matrix4x4 m))
            {
                if (m.M11 != 1 || m.M22 != 1 || m.M12 != 0 || m.M21 != 0 || m.M14 != 0 || m.M24 != 0)
                {
                    return null;
                }

                moved += new Vector2(m.M41, m.M42);
            }
        }

        return moved;
    }

    // The picture of the whole page holds the canvas the host would otherwise draw under it; a frame has none (CSS Color Adjust 1
    // section 2.2), so its page's picture stays transparent where the page is.
    private static void PaintCanvasOf(Picture picture, DisplayList list, ItemId id, bool inFrame)
    {
        if (!inFrame && picture.Canvas is { } canvas)
        {
            list.FillRect(id, canvas.Rect, canvas.Color);
        }
    }

    // The picture's border box fills the destination; its ink overflow comes along.
    private void PaintPicture(int f, Picture picture, in RectF destination, bool snapEdges = false)
    {
        if (!ScopeRoom())
        {
            return;
        }

        ItemId id = Id2(f, PartPicture, 0);
        float sx = destination.Width / picture.Box.Width, sy = destination.Height / picture.Box.Height;
        var map = new Matrix3x2(sx, 0, 0, sy, destination.X - (picture.Box.X * sx), destination.Y - (picture.Box.Y * sy));
        // A picture shown at its own size and only moved lands on whole device pixels, as the boxes it was taken from do.
        if (Math.Abs(destination.Width - picture.Box.Width) < 0.5f && Math.Abs(destination.Height - picture.Box.Height) < 0.5f && picture.Snaps && TranslationOf(f) is { } moved)
        {
            map = Matrix3x2.CreateTranslation(
                (float)(Snap(destination.X + moved.X) - moved.X - Snap(picture.Box.X)),
                (float)(Snap(destination.Y + moved.Y) - moved.Y - Snap(picture.Box.Y)));
        }

        else if (snapEdges && picture.Snaps && TranslationOf(f) is { } at)
        {
            // A view box's part of a picture is fitted like an image, whose edges land on whole device pixels.
            float x = (float)(Snap(destination.X + at.X) - at.X), y = (float)(Snap(destination.Y + at.Y) - at.Y);
            sx = (float)(Snap(destination.Right + at.X) - at.X - x) / picture.Box.Width;
            sy = (float)(Snap(destination.Bottom + at.Y) - at.Y - y) / picture.Box.Height;
            map = new Matrix3x2(sx, 0, 0, sy, x - (picture.Box.X * sx), y - (picture.Box.Y * sy));
        }

        _list.PushTransform(id, map);
        bool bounded = picture.Bounded && ScopeRoom(1);
        if (bounded)
        {
            _list.PushClipRect(Id2(f, PartPicture, 2), picture.Box);
        }

        PaintCanvasOf(picture, _list, Id2(f, PartPicture, 3), _inFrame);
        _list.Append(picture.List, PictureSalt ^ (ulong)f);
        if (bounded)
        {
            _list.PopClip();
        }

        _list.PopTransform();
    }
}
