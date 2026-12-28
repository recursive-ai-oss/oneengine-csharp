using System.Numerics;
using OneRender.Painting;
using Brush = OneImage.Drawing.Brush;
using Canvas = OneImage.Canvas;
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

    private void DrawOuterShadow(in PaintColor color, in RectF box, in CornerRadii radii, float dx, float dy, float spread, float sigma, bool blurred, int margin)
    {
        // The shadow shape is the border box moved by the offset and grown by the spread; radii grow with it but a square
        // corner stays square (§7.1).
        RectF s = new(box.X + dx - spread, box.Y + dy - spread, box.Width + (2f * spread), box.Height + (2f * spread));
        if (s.IsEmpty)
        {
            return;
        }

        Path shape = Shapes.RoundedRect(s, spread > 0f ? radii.Outset(spread, box.Width, box.Height) : GrowRadii(radii, spread));
        Path boxDevice = Shapes.RoundedRect(box, radii).Transform(_ctm);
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
            Path around = PathBoolean.Subtract(basis, boxDevice);
            if (around.IsEmpty)
            {
                return;
            }

            Brush solid = Brush.Solid(ToRgba(color));
            _target.Fill(solid, shape, true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, _ctm, around, IntersectionRule.NonZero);
            return;
        }

        // Under a clip that is a path, the border box is taken out of that path. Otherwise it is taken out of the mask once, and the
        // mask is filled with no path to clip by.
        bool cut = _clip.Path is null;
        Path clip = cut ? basis : PathBoolean.Subtract(basis, boxDevice);
        if (clip.IsEmpty || !PayForBlurredShape(region))
        {
            return;
        }

        region = Whole(dev, margin, region);
        Matrix3x2 local = Matrix3x2.CreateTranslation(s.X, s.Y) * _ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
        CornerRadii grown = spread > 0f ? radii.Outset(spread, box.Width, box.Height) : GrowRadii(radii, spread);
        var key = new ShadowKey(
            false, cut, s.Width, s.Height, grown, Steady(local), sigma, region.Width, region.Height,
            cut ? new RectF(Steady(box.X - s.X), Steady(box.Y - s.Y), box.Width, box.Height) : default, cut ? radii : default);
        if (ShadowMasks.Find(key) is not { } mask)
        {
            byte[] drawn = BlurredMask(region, sigma, white: false, shape, _ctm);
            if (cut)
            {
                CutOut(drawn, region, boxDevice);
            }

            mask = ShadowMasks.Keep(key, drawn, region.Width * region.Height);
        }

        RectI empty = default;
        if (cut)
        {
            clip = RectPaths.Get(region.X, region.Y, region.Width, region.Height);
            empty = CutInterior(box, radii);
        }

        FillMask(color, mask.Bytes, region, clip, empty);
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

        region = Whole(padDev, margin, region);
        Matrix3x2 local = Matrix3x2.CreateTranslation(hole.X, hole.Y) * _ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
        CornerRadii inner = hole.IsEmpty ? default : spread < 0f ? radii.Outset(-spread, box.Width, box.Height) : GrowRadii(radii, -spread);
        var key = new ShadowKey(
            true, false, hole.IsEmpty ? 0 : hole.Width, hole.IsEmpty ? 0 : hole.Height, inner, hole.IsEmpty ? default : Steady(local), sigma,
            region.Width, region.Height, default, default);
        if (ShadowMasks.Find(key) is not { } mask)
        {
            mask = ShadowMasks.Keep(key, BlurredMask(region, sigma, white: true, holePath, _ctm), region.Width * region.Height);
        }

        FillMask(color, mask.Bytes, region, clip);
        mask.Done();
    }

    // A mask of the whole shadow, not only of what is on the surface, serves it wherever it is drawn next. A large one is left as cut.
    private static RectI Whole(in RectF dev, int margin, in RectI cut)
    {
        double x0 = Math.Floor(dev.X) - margin, y0 = Math.Floor(dev.Y) - margin;
        double w = Math.Ceiling(dev.Right) + margin - x0, h = Math.Ceiling(dev.Bottom) + margin - y0;
        return w * h <= ShadowMasks.MaxEntry && Math.Abs(x0) < 1e8 && Math.Abs(y0) < 1e8 ? new RectI((int)x0, (int)y0, (int)w, (int)h) : cut;
    }

    // To a 64th of a pixel: the same shadow at the same place within its mask, whatever the arithmetic that put it there.
    private static float Steady(float v) => MathF.Round(v * 64) / 64;

    private static Matrix3x2 Steady(in Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, Steady(m.M31), Steady(m.M32));

    private void CutOut(byte[] mask, in RectI region, Path boxDevice)
    {
        using Canvas layer = new(region.Width, region.Height, PixelFormat.Rgba8);
        layer.Fill(new Rgba32(0, 0, 0, 255), 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.Src);
        layer.Fill(new Rgba32(255, 255, 255, 255), boxDevice, true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.Src, false, Matrix3x2.CreateTranslation(-region.X, -region.Y));
        Rgba32[] px = EffectArrays<Rgba32>.Take(region.Width * region.Height);
        layer.AsImage().CopyPixelsTo<Rgba32>(px, new OneImage.ImageRect(0, 0, region.Width, region.Height), 0, _ct);
        for (int i = 0; i < region.Width * region.Height; i++)
        {
            mask[i] = (byte)(((mask[i] * (255 - px[i].R)) + 127) / 255);
        }

        EffectArrays<Rgba32>.Give(px);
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

    private byte[] BlurredMask(in RectI region, float sigma, bool white, Path? shape, in Matrix3x2 ctm)
    {
        _ct.ThrowIfCancellationRequested();
        using Canvas layer = new(region.Width, region.Height, PixelFormat.Rgba8);
        Rgba32 hi = new(255, 255, 255, 255), lo = new(0, 0, 0, 255);
        layer.Fill(white ? hi : lo, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.Src);
        if (shape is not null)
        {
            Matrix3x2 m = ctm * Matrix3x2.CreateTranslation(-region.X, -region.Y);
            layer.Fill(white ? lo : hi, shape, true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.Src, false, m);
        }

        // Blurred from a view, not a snapshot: a snapshot keeps the layer's tiles until a finalizer runs, so every drawing until then
        // allocates its tiles afresh.
        OneImage.Image blurred = layer.AsImage().GaussianBlur(sigma, sigma, false);
        Rgba32[] px = EffectArrays<Rgba32>.Take(region.Width * region.Height);
        blurred.CopyPixelsTo<Rgba32>(px, new OneImage.ImageRect(0, 0, region.Width, region.Height), 0, _ct);
        blurred.ReleaseDecodedPixels();
        byte[] mask = EffectArrays<byte>.Take(px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            mask[i] = px[i].R;
        }

        EffectArrays<Rgba32>.Give(px);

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
    private void FillMask(in PaintColor color, byte[] mask, in RectI region, Path clip, in RectI empty = default)
    {
        Brush brush = new MaskBrush(color, mask, region.X, region.Y, region.Width, region.Height);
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

    private void FillPart(Brush brush, int x0, int y0, int x1, int y1, Path clip)
    {
        if (x1 > x0 && y1 > y0)
        {
            _target.Fill(brush, RectPaths.Get(x0, y0, x1 - x0, y1 - y0), true, IntersectionRule.NonZero, 1f, OneImage.BlendMode.Normal, OneImage.AlphaComposition.SrcOver, false, null, clip, IntersectionRule.NonZero);
        }
    }
}
