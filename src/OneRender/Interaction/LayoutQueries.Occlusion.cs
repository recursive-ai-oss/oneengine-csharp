using System.Numerics;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

public sealed partial class LayoutQueries
{
    private DisplayList? _occlusionList;
    private Painter? _occlusionPainter;

    /// <summary>
    /// The visibility of Intersection Observer (its <c>isVisible</c>): true only when nothing is known to hide any part of the element.
    /// The element and its ancestors have opacity 1, no filter, mask or clip path and no transform other than a translation or an
    /// upscaling, and nothing that paints over the element's border box belongs to something else. The answer errs to false.
    /// </summary>
    /// <param name="target">The element. For an element of a frame's document, a host asks here and of the frame element in the parent page.</param>
    /// <param name="cancellationToken">Cancels the painting the answer is read from.</param>
    /// <returns>False also for an element with no box.</returns>
    /// <remarks>Paints the whole page, so it is for occasional questions, such as those of an observer with its delay of 100 ms or more.</remarks>
    public bool IsPaintUnobstructed(Node target, CancellationToken cancellationToken = default)
    {
        StyledNode element = StyledOf(target);
        if (_html is null || element.IsNull || element.Values.Visibility != VisibilityKind.Visible)
        {
            return false;
        }

        Fragment fragment = FirstFragment(element);
        if (fragment.IsNull || !_hits.KeepsShape(fragment))
        {
            return false;
        }

        for (StyledNode s = element; !s.IsNull; s = s.Parent)
        {
            ComputedValues v = s.Values;
            if (v.Opacity < 1 || !v.Filter.IsNone || !ReferenceEquals(v.ClipPath, ClipPathSpec.None) || !v.Mask.Equals(MaskSpec.None))
            {
                return false;
            }
        }

        // Inset by a pixel: what only touches the edge, such as the glyph bounds of the text beside an inline box, covers nothing.
        Rect box = GetBoundingClientRect(element);
        RectF inner = new((float)box.X + 1, (float)box.Y + 1, (float)box.Width - 2, (float)box.Height - 2);
        if (inner.IsEmpty)
        {
            return true;
        }

        DisplayList list = _occlusionList ??= new DisplayList();
        // Frames are not painted into the list, since their items could not be told from the page's own; the hit test below finds them.
        (_occlusionPainter ??= new Painter()).Paint(_fragments, list, new PaintOptions(_html.Options.ViewportWidth, _html.Options.ViewportHeight) { Scroll = _scroll, Images = _html.Options.Images, Fonts = _html.Options.Fonts, DevicePixelRatio = _html.Options.DevicePixelRatio, Form = _html.Form, FormTheme = _html.Options.FormTheme }, cancellationToken);
        bool own = false, covered = false, pierced = false;
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind > ItemKind.SvgImage)
            {
                continue;
            }

            // The owner of an id is its box, counted from 1; the ids of a second space keep it in the low bits under the top one.
            uint owner = item.Id.Owner;
            int index = (int)((owner & 0x80000000u) != 0 ? owner & 0x1FFFFF : owner) - 1;
            if (index < 0 || index >= _boxes.Count)
            {
                continue;
            }

            StyledNode painted = _boxes.Make(index).Node;
            if (IsWithin(painted, element))
            {
                // What was painted before the element's first item is under it.
                if (!own)
                {
                    own = true;
                    covered = false;
                }

                continue;
            }

            // The bounds of a run of glyphs leave room for overhang and accents a quarter em and more around the text.
            RectF ink = item.RootBounds;
            if (item.Kind is ItemKind.GlyphRun or ItemKind.StrokeGlyphRun)
            {
                float em = item.GlyphRun.FontSize;
                ink = new RectF(ink.X + (em * 0.25f), ink.Y + (em * 0.1f), ink.Width - (em * 0.5f), ink.Height - (em * 0.35f));
            }

            if (item.Kind == ItemKind.SvgImage && painted.Replaced == ReplacedKind.Svg)
            {
                ink = SvgInk(painted, ink);
            }

            // An element that paints nothing has no place in the list, so anything but an ancestor's painting counts against it.
            if (!ink.IsEmpty && !RectF.Intersect(ink, inner).IsEmpty && !IsUnseen(painted) && (own || !IsWithin(element, painted)))
            {
                covered = true;
                pierced |= !own && ComesForward(painted);
            }
        }

        return !covered && !pierced && !IsUnderAFrame(element, box);
    }

    /// <summary><see cref="IsPaintUnobstructed(Node, CancellationToken)"/> for a node of a mutable document, after committing its pending edits.</summary>
    /// <param name="target">The element.</param>
    /// <param name="cancellationToken">Cancels the painting.</param>
    /// <returns>False also for an element with no box.</returns>
    public bool IsPaintUnobstructed(MutableNode target, CancellationToken cancellationToken = default) =>
        Resolve(target, out LayoutQueries q, out Node n) && q.IsPaintUnobstructed(n, cancellationToken);

    // An svg element with visible overflow is drawn over a larger area than it paints. Its ink is its box and its shapes, unless
    // something in it can draw beyond them.
    private RectF SvgInk(StyledNode svg, RectF drawn)
    {
        Rect box = GetBoundingClientRect(svg);
        RectF own = new((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height);
        if (drawn.X >= own.X - 1 && drawn.Y >= own.Y - 1 && drawn.Right <= own.Right + 1 && drawn.Bottom <= own.Bottom + 1)
        {
            return drawn;
        }

        for (StyledNode s = svg; !s.IsNull; s = s.Parent)
        {
            if (!s.Values.Filter.IsNone)
            {
                return drawn;
            }
        }

        string markup = svg.ReplacedSource ?? "";
        foreach (string reaching in (ReadOnlySpan<string>)["filter", "marker", "stroke", "shadow", "foreignObject", "<animate", "<set"])
        {
            if (markup.Contains(reaching, StringComparison.Ordinal))
            {
                return drawn;
            }
        }

        Fragment first = FirstFragment(svg);
        if (first.IsNull || _hits.SvgSceneOf(first.Index, svg, out double ox, out double oy) is not { IsValid: true } scene)
        {
            return drawn;
        }

        if (!scene.TryContentBounds(out double x, out double y, out double w, out double h))
        {
            return own;
        }

        Rect at = _hits.AbsoluteBox(first.Index);
        Rect shapes = _hits.ToViewport(first, new Rect(at.X + ox + x, at.Y + oy + y, w, h));
        float left = Math.Min(own.X, (float)shapes.X - 1), top = Math.Min(own.Y, (float)shapes.Y - 1);
        float right = Math.Max(own.Right, (float)(shapes.X + shapes.Width) + 1), bottom = Math.Max(own.Bottom, (float)(shapes.Y + shapes.Height) + 1);
        return new RectF(left, top, right - left, bottom - top);
    }

    // A plane of a 3D rendering context tilted so that part of it stands in front of the screen plane is painted before an element
    // it pierces, by the depth of its middle (CSS Transforms 2 §4).
    private bool ComesForward(StyledNode node)
    {
        Fragment fragment = FirstFragment(node);
        if (fragment.IsNull || !ThreeDimensional.Participates(_hits, fragment.Index) || !ThreeDimensional.Accumulated(_hits, fragment.Index, out Matrix4x4 m)
            || (m.M13 == 0 && m.M23 == 0))
        {
            return false;
        }

        Rect box = _hits.AbsoluteBox(fragment.Index);
        for (int i = 0; i < 4; i++)
        {
            float x = (float)(box.X + ((i & 1) * box.Width)), y = (float)(box.Y + ((i >> 1) * box.Height));
            Vector4 at = Vector4.Transform(new Vector4(x, y, 0, 1), m);
            if (at.W > 0 && at.Z / at.W > 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWithin(StyledNode node, StyledNode ancestor)
    {
        for (StyledNode s = node; !s.IsNull; s = s.Parent)
        {
            if (s.Equals(ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUnseen(StyledNode node)
    {
        for (StyledNode s = node; !s.IsNull; s = s.Parent)
        {
            if (s.Values.Opacity <= 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsUnderAFrame(StyledNode element, Rect box)
    {
        for (int i = 0; i < 9; i++)
        {
            double x = box.X + 1 + ((box.Width - 2) * (i % 3) / 2), y = box.Y + 1 + ((box.Height - 2) * (i / 3) / 2);
            if (_hits.HitTest(x, y, out HitResult hit) && hit.Element is { IsNull: false, Replaced: ReplacedKind.Embedded } frame && !IsWithin(frame, element) && !IsWithin(element, frame))
            {
                return true;
            }
        }

        return false;
    }
}
