using System.Numerics;
using System.Runtime.InteropServices;
using OneRender.Painting;
using Brush = OneImage.Drawing.Brush;
using Canvas = OneImage.Canvas;
using Gray8 = OneImage.Gray8;
using IntersectionRule = OneImage.Drawing.IntersectionRule;
using Path = OneImage.Drawing.Path;
using PathBoolean = OneImage.Drawing.PathBoolean;
using PixelFormat = OneImage.PixelFormat;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

internal sealed partial class Rasterizer
{
    private const float MaxSigma = 256f;

    // CSS Backgrounds 3 §7. The shadow shape is drawn as an opaque mask into a small layer, blurred with a Gaussian whose
    // standard deviation is half the blur radius (§7.2), and the result is laid down in the shadow color. The layer holds
    // only a coverage value, so a colored shadow never fringes.
    private void DrawShadow(in DisplayItem it)
    {
        PaintColor color = it.ShadowColor;
        if (color.IsTransparent || _clip.IsEmpty)
        {
            return;
        }

        RectF box = it.Rect;
        CornerRadii radii = it.Radii;
        float dx = it.ShadowOffsetX, dy = it.ShadowOffsetY, spread = it.ShadowSpread;
        float scale = MathF.Sqrt(MathF.Abs(_ctm.GetDeterminant()));
        float sigma = Math.Min(it.ShadowBlur * 0.5f * scale, MaxSigma);
        bool blurred = sigma > 0.05f;
        int margin = blurred ? (int)MathF.Ceiling(3f * sigma) : 0;

        if (it.ShadowInset)
        {
            DrawInsetShadow(color, box, radii, dx, dy, spread, sigma, blurred, margin);
        }
        else
        {
            DrawOuterShadow(color, box, radii, dx, dy, spread, sigma, blurred, margin);
        }
    }

    // The mask of a text shadow is kept with the glyph outlines it was drawn from, which the same run at the same size shares.
    private void DrawTextShadow(in PaintColor color, Path glyphs, RectI region, in RectF dev, float sigma, int margin, bool keep)
    {
        if (keep && WholeRegion(dev, margin) is { } whole && (long)whole.Width * whole.Height <= ShadowMasks.MaxEntry)
        {
            region = whole;
        }

        var key = new ShadowKey(
            false, false, 0, 0, default, Steady(_ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y)), sigma, region.Width, region.Height,
            default, default, glyphs);
        ShadowMask mask;
        if (keep && ShadowMasks.Find(key) is { } kept)
        {
            mask = kept;
        }
        else
        {
            byte[] drawn = BlurredMask(region, sigma, white: false, glyphs, _ctm);
            mask = keep ? ShadowMasks.Keep(key, drawn, region.Width * region.Height) : new ShadowMask(drawn, true);
        }

        FillMask(color, mask.Bytes, region, _clip.Path);
        mask.Done();
    }

    private void DrawOuterShadow(in PaintColor color, in RectF box, in CornerRadii radii, float dx, float dy, float spread, float sigma, bool blurred, int margin)
    {
        // The shadow shape is the border box moved by the offset and grown by the spread; radii grow with it but a square
        // corner stays square (§7.1).
        RectF s = new(box.X + dx - spread, box.Y + dy - spread, box.Width + (2f * spread), box.Height + (2f * spread));
        if (s.IsEmpty)
        {
            return;
        }

        CornerRadii grown = spread > 0f ? radii.Outset(spread, box.Width, box.Height) : GrowRadii(radii, spread);
        RectF dev = s.Transform(_ctm);
        RectI region = LayerRegion(dev, margin);
        if (region.IsEmpty)
        {
            return;
        }

        // Only the area outside the border box is shadowed (§7.1: the shadow is clipped inside the border-box edge).
        Path basis = _clip.Path ?? RectPaths.Get(region.X, region.Y, region.Width, region.Height);
        if (!blurred)
        {
            Path around = PathBoolean.Subtract(basis, Shapes.RoundedRect(box, radii).Transform(_ctm));
            if (around.IsEmpty)
            {
                return;
            }

            Brush solid = Brush.Solid(ToRgba(color));
            _target.Fill(solid, Shapes.RoundedRect(s, grown), true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, _ctm, around, IntersectionRule.NonZero);
            return;
        }

        // Under a clip that is a path, the border box is taken out of that path. Otherwise it is taken out of the mask once, and the
        // mask is filled with no path to clip by.
        bool cut = _clip.Path is null;
        Path? clip = cut ? null : PathBoolean.Subtract(basis, Shapes.RoundedRect(box, radii).Transform(_ctm));
        if (clip is { IsEmpty: true } || !PayForBlurredShape(region))
        {
            return;
        }

        // The straight stretch between the corners is one line of pixels repeated, so the mask holds it once: its size, and the
        // cost of the blur, follow the corners and the blur radius and not the box, and one mask serves boxes of every size.
        Stretch across = default, down = default;
        if (WholeRegion(dev, margin) is { } whole)
        {
            Stretch x = default, y = default;
            if (CanStretch(grown, s) && (!cut || CanStretch(radii, box)))
            {
                Lines straightX = AlikeColumns(dev, grown, whole, Reach(sigma));
                Lines straightY = AlikeRows(dev, grown, whole, Reach(sigma));
                if (cut)
                {
                    RectF b = box.Transform(_ctm);
                    straightX = straightX.And(AlikeColumns(b, radii, whole, 0));
                    straightY = straightY.And(AlikeRows(b, radii, whole, 0));
                }

                x = straightX.Folded(Period(sigma));
                y = straightY.Folded(Period(sigma));
            }

            if ((long)(whole.Width - x.Count) * (whole.Height - y.Count) <= ShadowMasks.MaxEntry)
            {
                (region, across, down) = (whole, x, y);
            }
        }

        RectI held = new(region.X, region.Y, region.Width - across.Count, region.Height - down.Count);
        RectF small = Shorter(s, across, down), smallBox = Shorter(box, across, down);
        Matrix3x2 local = Matrix3x2.CreateTranslation(s.X, s.Y) * _ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
        var key = new ShadowKey(
            false, cut, Steady(small.Width), Steady(small.Height), grown, Steady(local), sigma, held.Width, held.Height,
            cut ? new RectF(Steady(box.X - s.X), Steady(box.Y - s.Y), Steady(smallBox.Width), Steady(smallBox.Height)) : default, cut ? radii : default);
        if (ShadowMasks.Find(key) is not { } mask)
        {
            byte[] drawn = BlurredMask(held, sigma, white: false, Shapes.RoundedRect(small, grown), _ctm);
            if (cut)
            {
                CutOut(drawn, held, Shapes.RoundedRect(smallBox, radii).Transform(_ctm));
            }

            mask = ShadowMasks.Keep(key, drawn, held.Width * held.Height);
        }

        RectI empty = cut ? CutInterior(box, radii) : default;
        FillMask(color, mask.Bytes, region, clip, empty, across, down);
        mask.Done();
    }

    private void DrawInsetShadow(in PaintColor color, in RectF box, in CornerRadii radii, float dx, float dy, float spread, float sigma, bool blurred, int margin)
    {
        // The inset shadow is what is left of the padding box after cutting out the offset, shrunk box (§7.1).
        RectF hole = new(box.X + dx + spread, box.Y + dy + spread, box.Width - (2f * spread), box.Height - (2f * spread));
        Path padDevice = Shapes.RoundedRect(box, radii).Transform(_ctm);
        RectF padDev = box.Transform(_ctm);
        RectI region = LayerRegion(padDev, margin);
        if (region.IsEmpty)
        {
            return;
        }

        Path basis = _clip.Path ?? RectPaths.Get(region.X, region.Y, region.Width, region.Height);
        Path clip = PathBoolean.Intersect(basis, padDevice);
        if (clip.IsEmpty)
        {
            return;
        }

        Path? holePath = hole.IsEmpty ? null : Shapes.RoundedRect(hole, spread < 0f ? radii.Outset(-spread, box.Width, box.Height) : GrowRadii(radii, -spread));
        if (!blurred)
        {
            Brush solid = Brush.Solid(ToRgba(color));
            if (holePath is null)
            {
                _target.Fill(solid, Shapes.Rect(box), true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, _ctm, clip, IntersectionRule.NonZero);
            }
            else
            {
                float grow = Math.Abs(dx) + Math.Abs(dy) + Math.Abs(spread) + 1f;
                Path frame = Path.Combine(Shapes.Rect(box.Inflate(grow)), holePath);
                _target.Fill(solid, frame, true, IntersectionRule.EvenOdd, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, _ctm, clip, IntersectionRule.NonZero);
            }

            return;
        }

        if (!PayForBlurredShape(region))
        {
            return;
        }

        CornerRadii inner = hole.IsEmpty ? default : spread < 0f ? radii.Outset(-spread, box.Width, box.Height) : GrowRadii(radii, -spread);
        Stretch across = default, down = default;
        if (WholeRegion(padDev, margin) is { } whole)
        {
            Stretch x = default, y = default;
            if (holePath is not null && CanStretch(inner, hole))
            {
                RectF h = hole.Transform(_ctm);
                x = AlikeColumns(h, inner, whole, Reach(sigma)).Folded(Period(sigma));
                y = AlikeRows(h, inner, whole, Reach(sigma)).Folded(Period(sigma));
            }

            if ((long)(whole.Width - x.Count) * (whole.Height - y.Count) <= ShadowMasks.MaxEntry)
            {
                (region, across, down) = (whole, x, y);
            }
        }

        RectI held = new(region.X, region.Y, region.Width - across.Count, region.Height - down.Count);
        RectF small = Shorter(hole, across, down);
        Matrix3x2 local = Matrix3x2.CreateTranslation(hole.X, hole.Y) * _ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
        var key = new ShadowKey(
            true, false, hole.IsEmpty ? 0 : Steady(small.Width), hole.IsEmpty ? 0 : Steady(small.Height), inner, hole.IsEmpty ? default : Steady(local), sigma,
            held.Width, held.Height, default, default);
        if (ShadowMasks.Find(key) is not { } mask)
        {
            Path? drawn = holePath is null ? null : Shapes.RoundedRect(small, inner);
            mask = ShadowMasks.Keep(key, BlurredMask(held, sigma, white: true, drawn, _ctm), held.Width * held.Height);
        }

        FillMask(color, mask.Bytes, region, clip, default, across, down);
        mask.Done();
    }

    // A mask of the whole shadow, not only of what is on the surface, serves it wherever it is drawn next. One that stays too large
    // to keep is left as cut to the surface.
    private static RectI? WholeRegion(in RectF dev, int margin)
    {
        double x0 = Math.Floor(dev.X) - margin, y0 = Math.Floor(dev.Y) - margin;
        double w = Math.Ceiling(dev.Right) + margin - x0, h = Math.Ceiling(dev.Bottom) + margin - y0;
        return w > 0 && h > 0 && w < 1e7 && h < 1e7 && Math.Abs(x0) < 1e8 && Math.Abs(y0) < 1e8 ? new RectI((int)x0, (int)y0, (int)w, (int)h) : null;
    }

    // To a 64th of a pixel: the same shadow at the same place within its mask, whatever the arithmetic that put it there.
    private static float Steady(float v) => MathF.Round(v * 64) / 64;

    private static Matrix3x2 Steady(in Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, Steady(m.M31), Steady(m.M32));

    // Set by tests, to compare a stretched mask with the mask drawn whole.
    [ThreadStatic]
    internal static bool t_wholeMasks;

    // Only an upright, unmirrored rectangle has straight sides along the pixel grid; radii that overlap are scaled down by the
    // size of the rectangle, which a shorter one would change.
    private bool CanStretch(in CornerRadii r, in RectF rect) =>
        !t_wholeMasks && _ctm.M12 == 0f && _ctm.M21 == 0f && _ctm.M11 > 0f && _ctm.M22 > 0f
        && r.TopLeftX + r.TopRightX <= rect.Width && r.BottomLeftX + r.BottomRightX <= rect.Width
        && r.TopLeftY + r.BottomLeftY <= rect.Height && r.TopRightY + r.BottomRightY <= rect.Height;

    // The image library blurs exactly up to a sigma of 16. Above that it averages blocks of ceil(sigma / 4) pixels first, so a stretch
    // must be a whole number of blocks and further from the ends.
    private static int Period(float sigma) => sigma > 16f ? (int)MathF.Ceiling(sigma / 4f) : 1;

    private static int Reach(float sigma) => (int)MathF.Ceiling(3f * sigma) + (sigma > 16f ? 4 * Period(sigma) : 1);

    private Lines AlikeColumns(in RectF dev, in CornerRadii r, in RectI region, int reach) => Lines.Straight(
        dev.X, dev.Right, Math.Max(r.TopLeftX, r.BottomLeftX) * _ctm.M11, Math.Max(r.TopRightX, r.BottomRightX) * _ctm.M11, region.X, region.Width, reach);

    private Lines AlikeRows(in RectF dev, in CornerRadii r, in RectI region, int reach) => Lines.Straight(
        dev.Y, dev.Bottom, Math.Max(r.TopLeftY, r.TopRightY) * _ctm.M22, Math.Max(r.BottomLeftY, r.BottomRightY) * _ctm.M22, region.Y, region.Height, reach);

    // The rectangle that draws the mask without the folded lines.
    private RectF Shorter(in RectF r, in Stretch across, in Stretch down) => new(
        r.X, r.Y, across.Count == 0 ? r.Width : r.Width - (across.Count / _ctm.M11), down.Count == 0 ? r.Height : r.Height - (down.Count / _ctm.M22));

    // Columns or rows of a mask, first to last.
    private readonly record struct Lines(int First, int Last)
    {
        // Those that a side running from lo to hi covers alike: clear of its corners and of what the blur takes from beyond them.
        public static Lines Straight(float lo, float hi, float loCorner, float hiCorner, int origin, int length, int reach)
        {
            double first = Math.Ceiling((double)lo + loCorner) + reach - origin, last = Math.Floor((double)hi - hiCorner) - 1 - reach - origin;
            return new Lines((int)Math.Clamp(first, 0, length), (int)Math.Clamp(last, -1, length - 1));
        }

        public Lines And(Lines other) => new(Math.Max(First, other.First), Math.Min(Last, other.Last));

        // Short stretches are not worth a mask of their own shape.
        public Stretch Folded(int period)
        {
            int count = (Last - First) / period * period;
            return count >= 16 ? new Stretch(First, count) : default;
        }
    }

    private void CutOut(byte[] mask, in RectI region, Path boxDevice)
    {
        using Canvas layer = new(region.Width, region.Height, PixelFormat.Gray8);
        layer.Fill(new Rgba32(0, 0, 0, 255), 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver);
        layer.Fill(new Rgba32(255, 255, 255, 255), boxDevice, true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, Matrix3x2.CreateTranslation(-region.X, -region.Y));
        int length = region.Width * region.Height;
        byte[] box = EffectArrays<byte>.Take(length);
        layer.AsImage().CopyPixelsTo<Gray8>(MemoryMarshal.Cast<byte, Gray8>(box.AsSpan()), new OneImage.ImageRect(0, 0, region.Width, region.Height), 0, _ct);
        for (int i = 0; i < length; i++)
        {
            mask[i] = (byte)(((mask[i] * (255 - box[i])) + 127) / 255);
        }

        EffectArrays<byte>.Give(box);
    }

    // A spread moves every edge by the same distance, so radii change by it too; a corner with no radius stays square.
    private static CornerRadii GrowRadii(in CornerRadii r, float by) => new(
        G(r.TopLeftX, by), G(r.TopLeftY, by), G(r.TopRightX, by), G(r.TopRightY, by),
        G(r.BottomRightX, by), G(r.BottomRightY, by), G(r.BottomLeftX, by), G(r.BottomLeftY, by));

    private static float G(float v, float by) => v > 0f ? Math.Max(0f, v + by) : 0f;

    // The layer rectangle: the shape's device bounds plus the blur margin, limited to the surface plus the margin so that
    // pixels inside the surface are never closer than three sigma to an artificial layer edge.
    private RectI LayerRegion(in RectF dev, int margin)
    {
        if (dev.IsEmpty)
        {
            return default;
        }

        long x0 = (long)Math.Floor(Math.Max(dev.X, -1e8f)) - margin, y0 = (long)Math.Floor(Math.Max(dev.Y, -1e8f)) - margin;
        long x1 = (long)Math.Ceiling(Math.Min(dev.Right, 1e8f)) + margin, y1 = (long)Math.Ceiling(Math.Min(dev.Bottom, 1e8f)) + margin;
        x0 = Math.Max(x0, -margin);
        y0 = Math.Max(y0, -margin);
        x1 = Math.Min(x1, _width + margin);
        y1 = Math.Min(y1, _height + margin);
        if (x1 <= x0 || y1 <= y0)
        {
            return default;
        }

        if ((x1 - x0) * (y1 - y0) > MaxPixels)
        {
            // Too large a layer: the shadow is left out.
            return default;
        }

        return new RectI((int)x0, (int)y0, (int)(x1 - x0), (int)(y1 - y0));
    }

    private const long MaxPixels = 1L << 26;

    // Renders the shape as 255 on black (or, when white is true, the complement: 255 everywhere except inside the shape), blurs it
    // and returns the 8-bit coverage.
    // A blurred shadow that the effect budget cannot pay for is left out.
    private bool PayForBlurredShape(in RectI region) => _budget.TryCharge((long)region.Width * region.Height, EffectBudget.Shadow, _diagnostics);

    // The blurs this thread has computed, for tests.
    [ThreadStatic]
    internal static int t_blurs;

    // One channel of coverage: a quarter of the work of blurring four equal ones.
    private byte[] BlurredMask(in RectI region, float sigma, bool white, Path? shape, in Matrix3x2 ctm)
    {
        _ct.ThrowIfCancellationRequested();
        t_blurs++;
        using Canvas layer = new(region.Width, region.Height, PixelFormat.Gray8);
        Rgba32 hi = new(255, 255, 255, 255), lo = new(0, 0, 0, 255);
        layer.Fill(white ? hi : lo, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver);
        if (shape is not null)
        {
            Matrix3x2 m = ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
            layer.Fill(white ? lo : hi, shape, true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, m);
        }

        // Blurred from a view, not a snapshot: a snapshot keeps the layer's tiles until a finalizer runs, so every drawing until then
        // allocates its tiles afresh.
        OneImage.Image blurred = layer.AsImage().GaussianBlur(sigma, sigma, false);
        byte[] mask = EffectArrays<byte>.Take(region.Width * region.Height);
        blurred.CopyPixelsTo<Gray8>(MemoryMarshal.Cast<byte, Gray8>(mask.AsSpan()), new OneImage.ImageRect(0, 0, region.Width, region.Height), 0, _ct);
        blurred.ReleaseDecodedPixels();
        return mask;
    }

    // Whole pixels between the corner curves of the border box: the cut mask is zero there.
    private RectI CutInterior(in RectF box, in CornerRadii radii)
    {
        if (_ctm.M12 != 0 || _ctm.M21 != 0)
        {
            return default;
        }

        float left = Math.Max(radii.TopLeftX, radii.BottomLeftX), right = Math.Max(radii.TopRightX, radii.BottomRightX);
        RectF inner = new RectF(box.X + left, box.Y, box.Width - left - right, box.Height);
        if (inner.IsEmpty)
        {
            return default;
        }

        RectF d = inner.Transform(_ctm);
        int x0 = (int)Math.Clamp(Math.Ceiling(d.X), 0, _width), y0 = (int)Math.Clamp(Math.Ceiling(d.Y), 0, _height);
        int x1 = (int)Math.Clamp(Math.Floor(d.Right), 0, _width), y1 = (int)Math.Clamp(Math.Floor(d.Bottom), 0, _height);
        return x1 > x0 && y1 > y0 ? new RectI(x0, y0, x1 - x0, y1 - y0) : default;
    }

    // empty: a part of the surface where the mask is zero, left out so that a large box with a shadow costs only its edges.
    // A clip of null: the mask's rectangle is all the clip there is.
    private void FillMask(in PaintColor color, byte[] mask, in RectI region, Path? clip, in RectI empty = default, in Stretch across = default, in Stretch down = default)
    {
        Brush brush = new MaskBrush(color, mask, region.X, region.Y, region.Width, region.Height, across, down);
        int x0 = Math.Max(region.X, 0), y0 = Math.Max(region.Y, 0);
        int x1 = Math.Min(region.Right, _width), y1 = Math.Min(region.Bottom, _height);
        if (empty.IsEmpty || empty.X < x0 || empty.Y < y0 || empty.Right > x1 || empty.Bottom > y1)
        {
            FillPart(brush, x0, y0, x1, y1, clip);
            return;
        }

        FillPart(brush, x0, y0, x1, empty.Y, clip);
        FillPart(brush, x0, empty.Bottom, x1, y1, clip);
        FillPart(brush, x0, empty.Y, empty.X, empty.Bottom, clip);
        FillPart(brush, empty.Right, empty.Y, x1, empty.Bottom, clip);
    }

    private void FillPart(Brush brush, int x0, int y0, int x1, int y1, Path? clip)
    {
        if (x1 > x0 && y1 > y0)
        {
            _target.Fill(brush, RectPaths.Get(x0, y0, x1 - x0, y1 - y0), true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, null, clip, IntersectionRule.NonZero);
        }
    }
}
