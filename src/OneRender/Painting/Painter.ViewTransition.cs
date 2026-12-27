using System.Numerics;
using OneRender.Layout;
using OneRender.Tree;

namespace OneRender.Painting;

// The captured picture of part of a page: its items in the coordinates of the page, and the border box they show (CSS View
// Transitions 1 section 7.7). What the items draw outside the box is its ink overflow.
internal sealed class Picture
{
    public readonly DisplayList List = new();
    public RectF Box;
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
}

public sealed partial class Painter
{
    private const ulong FrozenSalt = 0x9E3779B97F4A7C15UL;
    private const ulong OverlaySalt = 0xC2B2AE3D27D4EB4FUL;
    private const ulong PictureSalt = 0x165667B19E3779F9UL;
    private const int PartPicture = 38;

    private HashSet<int>? _hidden;
    private Dictionary<int, Picture>? _pictures;
    private int _captureRoot = -1;
    private bool _opaqueCanvas;

    // The page as the transition shows it: what is left of the document, then the pseudo-element tree above everything (CSS View
    // Transitions 1 section 4.2).
    private void PaintTransition(ViewTransitionPaint transition, FragmentTree fragments, DisplayList list, PaintOptions options, CancellationToken cancellationToken)
    {
        _cullUsed = false;
        if (transition.Frozen is { } frozen)
        {
            list.Append(frozen.List, FrozenSalt);
            return;
        }

        if (!transition.HideDocument)
        {
            PaintCore(fragments, list, options with { Hidden = transition.Hidden }, cancellationToken, clear: false);
        }

        if (transition.Live.Count > 0)
        {
            var wanted = new Dictionary<int, LiveCapture>(transition.Live.Count);
            foreach (LiveCapture live in transition.Live)
            {
                live.Picture.List.Clear();
                wanted[live.Node] = live;
            }

            foreach ((LiveCapture live, int fragment) in FragmentsOf(fragments, wanted))
            {
                transition.CapturePainter.Capture(fragments, live.Root ? -1 : fragment, live.Picture, transition.Hidden, in options, cancellationToken);
            }
        }

        if (transition.Overlay is { } overlay)
        {
            var above = new PaintOptions(options.ViewportWidth, options.ViewportHeight)
            {
                Images = options.Images,
                Fonts = options.Fonts,
                DevicePixelRatio = options.DevicePixelRatio,
                Pictures = transition.Pictures,
            };
            transition.OverlayPainter.PaintNested(overlay, list, in above, OverlaySalt, cancellationToken);
        }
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
        PaintOptions options = page with { Transition = null, Hidden = hidden, CapturePlusOne = fragment + 1, OpaqueCanvas = fragment < 0, Tags = false, Editing = null, HostEditing = null };
        _journalValid = false;
        PaintCore(fragments, picture.List, in options, cancellationToken);
        if (fragment < 0)
        {
            picture.Box = new RectF(0, 0, (float)page.ViewportWidth, (float)page.ViewportHeight);
        }
        else
        {
            Rect box = fragments.BorderBoxOf(fragment);
            picture.Box = new RectF((float)_absX[fragment], (float)_absY[fragment], (float)box.Width, (float)box.Height);
        }
    }

    // The picture's border box fills the destination; its ink overflow comes along.
    private void PaintPicture(int f, Picture picture, in RectF destination)
    {
        if (!ScopeRoom())
        {
            return;
        }

        ItemId id = Id2(f, PartPicture, 0);
        float sx = destination.Width / picture.Box.Width, sy = destination.Height / picture.Box.Height;
        _list.PushTransform(id, new Matrix3x2(sx, 0, 0, sy, destination.X - (picture.Box.X * sx), destination.Y - (picture.Box.Y * sy)));
        _list.Append(picture.List, PictureSalt ^ (ulong)f);
        _list.PopTransform();
    }
}
