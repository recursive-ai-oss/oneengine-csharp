using System.Numerics;
using OneRender.Painting;
using AlphaComposition = OneImage.AlphaComposition;
using Brush = OneImage.Drawing.Brush;
using Canvas = OneImage.Canvas;
using ImageRect = OneImage.ImageRect;
using IntersectionRule = OneImage.Drawing.IntersectionRule;
using OBlend = OneImage.BlendMode;
using Path = OneImage.Drawing.Path;
using PixelFormat = OneImage.PixelFormat;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// A curved clip whose coverage is multiplied into each draw by itself lets what lies under a later draw show through its edge: two
// draws at coverage a leave 1 - (1 - a)^2 of the edge pixel covered. The commonest case is a box's background followed by the clip
// of the same outline (overflow or background-clip, CSS Backgrounds 3 section 4.3): the two are drawn over a copy of what is under
// them and the clip is applied once.
internal sealed partial class Rasterizer
{
    // Each level holds two canvases of its size; deeper clips are applied draw by draw.
    private const int MaxGroupClips = 8;

    // A longer clip, or one holding a transform, is one a compositor may draw in parts (a scroller among them), and parts must give
    // the pixels of the whole. This also bounds the search made for every pair.
    private const int MaxGroupClipItems = 64;

    private int _groupClips;

    // A fill with the very outline of the clip that follows it (an element's background under its own overflow or background clip) is
    // painted inside that clip's group, so its edge is not covered twice. False: the fill is drawn as usual.
    private bool TryFillUnderClip(int i, in DisplayItem fill)
    {
        if (i + 1 >= _list.Count || _clip.IsEmpty)
        {
            return false;
        }

        DisplayItem push = _list[i + 1];
        bool same = fill.Kind == ItemKind.FillRoundedRect
            ? push.Kind == ItemKind.PushClipRoundedRect && push.Rect == fill.Rect && push.Radii.Equals(fill.Radii)
            : push.Kind == ItemKind.PushClipPath && push.PathVerbs.SequenceEqual(fill.PathVerbs) && push.PathCoords.SequenceEqual(fill.PathCoords)
                && (push.FillRule == fill.FillRule || fill.PathVerbs.LastIndexOf((byte)PathVerb.Move) == 0);
        if (!same || !EdgeIsShared(i + 1, in push))
        {
            return false;
        }

        Path local = push.Kind == ItemKind.PushClipPath ? Shapes.FromItem(push) : Shapes.RoundedRect(push.Rect, push.Radii);
        PushClip(push, local, false, default, push.Kind == ItemKind.PushClipPath && push.FillRule == FillRule.EvenOdd);
        if (!OpenClipGroup(i, in push))
        {
            Restore();
            return false;
        }

        _target.Fill(MakeBrush(fill), RectPaths.Get(0, 0, _width, _height), false, IntersectionRule.NonZero, 1f, OBlend.Normal, AlphaComposition.SrcOver, false, null, null, IntersectionRule.NonZero);
        _next = i + 1;
        return true;
    }

    // True when something the clip of item i holds reaches the curved or slanted part of its edge, which its background covers too.
    // The answer depends on the list and the transform alone, so that a redraw of a part gives the pixels of a redraw of the whole.
    private bool EdgeIsShared(int i, in DisplayItem push)
    {
        int match = push.MatchIndex;
        if (_plane || _in3D || match <= i || match - i > MaxGroupClipItems || _groupClips >= MaxGroupClips)
        {
            return false;
        }

        // A rounded rectangle kept upright is only soft in its corners and on edges that cut through pixels.
        bool rounded = push.Kind == ItemKind.PushClipRoundedRect && _ctm.M12 == 0f && _ctm.M21 == 0f && _ctm.M11 > 0f && _ctm.M22 > 0f;
        RectF across = default, down = default;
        if (rounded)
        {
            RectF r = push.Rect.Transform(_ctm);
            CornerRadii c = push.Radii;
            float rx = MathF.Max(MathF.Max(c.TopLeftX, c.TopRightX), MathF.Max(c.BottomLeftX, c.BottomRightX)) * _ctm.M11;
            float ry = MathF.Max(MathF.Max(c.TopLeftY, c.TopRightY), MathF.Max(c.BottomLeftY, c.BottomRightY)) * _ctm.M22;
            float left = MathF.Ceiling(r.X), top = MathF.Ceiling(r.Y), right = MathF.Floor(r.Right), bottom = MathF.Floor(r.Bottom);
            across = new RectF(r.X + rx, top, r.Width - (2 * rx), bottom - top);
            down = new RectF(left, r.Y + ry, right - left, r.Height - (2 * ry));
        }

        bool reached = false;
        for (int j = i + 1; j < match; j++)
        {
            DisplayItem inner = _list[j];
            switch (inner.Kind)
            {
                // A transform may move by itself in a compositor; a backdrop filter reads what is behind it across layers.
                case ItemKind.BackdropFilter or ItemKind.PushTransform or ItemKind.PushTransform3D:
                    return false;
                // Text is left as it is drawn under a scroller's clip, which is never grouped, so that a box that clips its text the
                // same way without scrolling (contain: paint beside overflow: hidden) keeps the same edge.
                case ItemKind.GlyphRun or ItemKind.StrokeGlyphRun:
                    return false;
                case ItemKind.FillRect or ItemKind.FillRoundedRect or ItemKind.FillPath or ItemKind.Border or ItemKind.BoxShadow
                    or ItemKind.Image or ItemKind.SvgImage:
                    RectF b = Moved(j, inner.LayerBounds);
                    RectF d = new((b.X * _dpr) - _off.X, (b.Y * _dpr) - _off.Y, b.Width * _dpr, b.Height * _dpr);
                    if (!b.IsEmpty && !(rounded && (Holds(across, d) || Holds(down, d))) && !RingOutsideClip(j, in inner))
                    {
                        reached = true;
                    }

                    break;
            }
        }

        return reached;
    }

    // A border or outline whose inner edge is the outline of the rounded clip right around it lies wholly outside the clip. Its
    // edge is the clip's own seen from the other side, so drawing it by coverage would put half a pixel of it inside.
    private bool RingOutsideClip(int index, in DisplayItem ring)
    {
        int parent = ring.ParentIndex;
        if (ring.Kind != ItemKind.Border || parent < 0 || _list[parent].Kind != ItemKind.PushClipRoundedRect)
        {
            return false;
        }

        DisplayItem clip = _list[parent];
        RectF r = ring.Rect, c = clip.Rect;
        CornerRadii outer = ring.Radii, radii = clip.Radii;
        float top = ring.BorderTop.Width, right = ring.BorderRight.Width, bottom = ring.BorderBottom.Width, left = ring.BorderLeft.Width;
        return Near(r.X + left, c.X) && Near(r.Y + top, c.Y) && Near(r.Right - right, c.Right) && Near(r.Bottom - bottom, c.Bottom)
            && Near(MathF.Max(0, outer.TopLeftX - left), radii.TopLeftX) && Near(MathF.Max(0, outer.TopLeftY - top), radii.TopLeftY)
            && Near(MathF.Max(0, outer.TopRightX - right), radii.TopRightX) && Near(MathF.Max(0, outer.TopRightY - top), radii.TopRightY)
            && Near(MathF.Max(0, outer.BottomRightX - right), radii.BottomRightX) && Near(MathF.Max(0, outer.BottomRightY - bottom), radii.BottomRightY)
            && Near(MathF.Max(0, outer.BottomLeftX - left), radii.BottomLeftX) && Near(MathF.Max(0, outer.BottomLeftY - bottom), radii.BottomLeftY);
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 0.01f;

    private static bool Holds(in RectF outer, in RectF inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    // Swaps in a canvas that starts as a copy of what is under the clip, so draws inside (blend modes among them) see the same backdrop
    // and every pixel wholly inside the clip comes out as it would have. The group is an improvement, not an effect the content asks for:
    // when it cannot be afforded the clip is applied draw by draw and nothing is reported.
    private bool OpenClipGroup(int index, in DisplayItem push)
    {
        if (_clip.Path is null || _groups >= MaxOpenGroups / 2)
        {
            return false;
        }

        var b = _clip.Path.Bounds;
        int x0 = (int)Math.Clamp(Math.Floor(b.Left), 0, _width), y0 = (int)Math.Clamp(Math.Floor(b.Top), 0, _height);
        int x1 = (int)Math.Clamp(Math.Ceiling(b.Right), 0, _width), y1 = (int)Math.Clamp(Math.Ceiling(b.Bottom), 0, _height);
        long px = (long)(x1 - x0) * (y1 - y0);
        if (px <= 0 || _layerPixels + px > MaxLayerPixels || !_budget.CanAfford(px, EffectBudget.Layer))
        {
            return false;
        }

        Canvas under = _target;
        if (BeginLayer(index, push, ItemKind.PushClipRect, false, EffectBudget.Layer, out _, within: new RectI(x0, y0, x1 - x0, y1 - y0), withHead: true) != LayerStart.Opened)
        {
            return false;
        }

        ref Frame f = ref _stack[_sp - 1];
        f.GroupClip = true;
        _groupClips++;
        CopyUnder(under, f.Region);
        return true;
    }

    private void CopyUnder(Canvas under, in RectI region)
    {
        Rgba32[] pixels = EffectArrays<Rgba32>.TakeAtLeast(region.Width * region.Height);
        Span<Rgba32> span = pixels.AsSpan(0, region.Width * region.Height);
        under.CopyTo<Rgba32>(span, new ImageRect(region.X, region.Y, region.Width, region.Height));
        _target.CopyFrom<Rgba32>(span, new ImageRect(0, 0, region.Width, region.Height));
        EffectArrays<Rgba32>.Give(pixels);
    }

    private void PopClip()
    {
        if (_sp == 0 || !_stack[_sp - 1].GroupClip)
        {
            Restore();
            return;
        }

        Frame f = EndLayer(out Canvas layer);
        _groupClips--;
        try
        {
            ApplyClipGroup(layer, f.Region);
        }
        finally
        {
            layer.Dispose();
        }

        // The frame under the group's is the clip's own.
        Restore();
    }

    // Each pixel goes from what was under the clip to what was drawn by the clip's coverage there, in premultiplied colour.
    private void ApplyClipGroup(Canvas layer, in RectI region)
    {
        int w = region.Width, count = w * region.Height;
        var area = new ImageRect(0, 0, w, region.Height);
        var placed = new ImageRect(region.X, region.Y, w, region.Height);
        using Canvas mask = new(w, region.Height, PixelFormat.Rgba8) { SrcOverArithmetic = OneImage.SrcOverArithmetic.Shift };
        mask.Fill(Brush.Solid(new Rgba32(255, 255, 255, 255)), _clip.Path!.Transform(Matrix3x2.CreateTranslation(-region.X, -region.Y)), true, IntersectionRule.NonZero, 1f, OBlend.Normal, AlphaComposition.SrcOver, false, null, null, IntersectionRule.NonZero);
        Rgba32[] drawn = EffectArrays<Rgba32>.TakeAtLeast(count), covered = EffectArrays<Rgba32>.TakeAtLeast(count), under = EffectArrays<Rgba32>.TakeAtLeast(count);
        layer.CopyTo<Rgba32>(drawn.AsSpan(0, count), area);
        mask.CopyTo<Rgba32>(covered.AsSpan(0, count), area);
        _target.CopyTo<Rgba32>(under.AsSpan(0, count), placed);
        for (int i = 0; i < count; i++)
        {
            under[i] = Between(under[i], drawn[i], covered[i].A);
        }

        _target.CopyFrom<Rgba32>(under.AsSpan(0, count), placed);
        EffectArrays<Rgba32>.Give(drawn);
        EffectArrays<Rgba32>.Give(covered);
        EffectArrays<Rgba32>.Give(under);
    }

    private static Rgba32 Between(Rgba32 from, Rgba32 to, int coverage)
    {
        if (coverage == 255)
        {
            return to;
        }

        if (coverage == 0)
        {
            return from;
        }

        int keep = from.A * (255 - coverage), take = to.A * coverage, alpha = keep + take, half = alpha / 2;
        return alpha == 0
            ? default
            : new Rgba32(
                (byte)(((from.R * keep) + (to.R * take) + half) / alpha),
                (byte)(((from.G * keep) + (to.G * take) + half) / alpha),
                (byte)(((from.B * keep) + (to.B * take) + half) / alpha),
                (byte)((alpha + 127) / 255));
    }
}
