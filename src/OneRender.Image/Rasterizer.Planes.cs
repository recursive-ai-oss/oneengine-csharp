using System.Numerics;
using OneRender.Painting;
using AlphaComposition = OneImage.AlphaComposition;
using Canvas = OneImage.Canvas;
using ImageRect = OneImage.ImageRect;
using IntersectionRule = OneImage.Drawing.IntersectionRule;
using OBlend = OneImage.BlendMode;
using PixelFormat = OneImage.PixelFormat;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// Crossing planes of a 3D rendering context (CSS Transforms 2 §4.1.2). Each plane is drawn into a layer of its own, which is kept until the
// set is complete; the layers are then composited pixel by pixel, the farthest first.
internal sealed partial class Rasterizer
{
    private const int MaxKeptPlanes = 64;

    private readonly List<KeptPlane> _kept = [];

    // A finished plane: its layer at `Region` of `Parent`, and the map from the parent's pixels to the coordinates its depth is given in.
    private readonly record struct KeptPlane(Canvas Parent, Canvas Layer, RectI Region, Matrix3x2 ToLocal, PlaneDepth Depth);

    // Takes the finished layer of a plane: the enclosing clip is applied now, since it may be gone by the time the set is composited.
    private void KeepPlane(Canvas layer, in Frame f)
    {
        bool keep = false;
        try
        {
            if (_clip.IsEmpty || !Matrix3x2.Invert(f.Ctm, out Matrix3x2 toLocal))
            {
                return;
            }

            var region = new RectF(f.Region.X, f.Region.Y, f.Region.Width, f.Region.Height);
            if (_clip.Path is { } clip && !(_clip.IsRect && RectF.Intersect(_clip.Rect, region) == region))
            {
                var clipped = new Canvas(f.Region.Width, f.Region.Height, PixelFormat.Rgba8) { SrcOverArithmetic = OneImage.SrcOverArithmetic.Shift };
                Rgba32[] pixels = LayerBrush.Take(layer);
                clipped.Fill(
                    new LayerBrush(pixels, layer.Width, layer.Height, 0, 0), RectPaths.Get(0, 0, layer.Width, layer.Height), false, IntersectionRule.NonZero,
                    1f, OBlend.Normal, AlphaComposition.SrcOver, false, null, clip.Transform(Matrix3x2.CreateTranslation(-f.Region.X, -f.Region.Y)), IntersectionRule.NonZero);
                EffectArrays<Rgba32>.Give(pixels);
                layer.Dispose();
                layer = clipped;
            }

            _kept.Add(new KeptPlane(_target, layer, f.Region, toLocal, f.Depth));
            _layerPixels += (long)f.Region.Width * f.Region.Height;
            keep = true;
        }
        finally
        {
            if (!keep)
            {
                layer.Dispose();
            }
        }
    }

    // Composites the planes kept for `parent`; `set` leaves them when they belong to that set, which another plane is about to join.
    private void FlushPlanes(Canvas parent, int set = -1)
    {
        // Planes of an inner drawing are composited before it ends, so those of one parent are together at the end.
        int first = _kept.Count;
        while (first > 0 && ReferenceEquals(_kept[first - 1].Parent, parent))
        {
            first--;
        }

        int count = _kept.Count - first;
        if (count == 0 || (_kept[first].Depth.Set == set && count < MaxKeptPlanes))
        {
            return;
        }

        CompositePlanes(first, count);
        for (int i = first; i < _kept.Count; i++)
        {
            _layerPixels -= (long)_kept[i].Region.Width * _kept[i].Region.Height;
            _kept[i].Layer.Dispose();
        }

        _kept.RemoveRange(first, count);
    }

    private void CompositePlanes(int first, int count)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        for (int i = first; i < first + count; i++)
        {
            RectI r = _kept[i].Region;
            x0 = Math.Min(x0, r.X);
            y0 = Math.Min(y0, r.Y);
            x1 = Math.Max(x1, r.Right);
            y1 = Math.Max(y1, r.Bottom);
        }

        int w = x1 - x0, h = y1 - y0;
        if ((long)w * h > MaxLayerPixels)
        {
            // Planes far apart: there is no room to order them, so they are drawn as they come.
            for (int i = first; i < first + count; i++)
            {
                CompositeKept(_kept[i].Parent, _kept[i].Layer, _kept[i].Region);
            }

            return;
        }

        var layers = new Rgba32[count][];
        for (int i = 0; i < count; i++)
        {
            layers[i] = LayerBrush.Take(_kept[first + i].Layer);
        }

        Rgba32[] result = EffectArrays<Rgba32>.Take(w * h);
        Span<(float Depth, int Rank, int Layer, int At)> here = stackalloc (float, int, int, int)[MaxKeptPlanes];
        for (int y = y0; y < y1; y++)
        {
            _ct.ThrowIfCancellationRequested();
            for (int x = x0; x < x1; x++)
            {
                int n = 0;
                for (int i = 0; i < count; i++)
                {
                    KeptPlane k = _kept[first + i];
                    int lx = x - k.Region.X, ly = y - k.Region.Y;
                    if ((uint)lx >= (uint)k.Region.Width || (uint)ly >= (uint)k.Region.Height)
                    {
                        continue;
                    }

                    int at = (ly * k.Region.Width) + lx;
                    if (layers[i][at].A == 0)
                    {
                        continue;
                    }

                    Vector2 p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), k.ToLocal);
                    float depth = MathF.Round(((k.Depth.A * p.X) + (k.Depth.B * p.Y) + k.Depth.C) * 16f);
                    int to = n++;
                    while (to > 0 && (here[to - 1].Depth > depth || (here[to - 1].Depth == depth && here[to - 1].Rank > k.Depth.Rank)))
                    {
                        here[to] = here[to - 1];
                        to--;
                    }

                    here[to] = (depth, k.Depth.Rank, i, at);
                }

                if (n > 0)
                {
                    Rgba32 top = layers[here[n - 1].Layer][here[n - 1].At];
                    result[((y - y0) * w) + (x - x0)] = n == 1 || top.A == 255 ? top : Over(layers, here[..n]);
                }
            }
        }

        using (var ordered = new Canvas(w, h, PixelFormat.Rgba8) { SrcOverArithmetic = OneImage.SrcOverArithmetic.Shift })
        {
            ordered.CopyFrom<Rgba32>(result.AsSpan(0, w * h), new ImageRect(0, 0, w, h));
            CompositeKept(_kept[first].Parent, ordered, new RectI(x0, y0, w, h));
        }

        EffectArrays<Rgba32>.Give(result);
        foreach (Rgba32[] layer in layers)
        {
            EffectArrays<Rgba32>.Give(layer);
        }
    }

    // Source over of the layers' pixels at one place, the farthest first.
    private static Rgba32 Over(Rgba32[][] layers, ReadOnlySpan<(float Depth, int Rank, int Layer, int At)> here)
    {
        const float Scale = 1f / 255f;
        float r = 0, g = 0, b = 0, a = 0;
        foreach ((_, _, int layer, int at) in here)
        {
            Rgba32 p = layers[layer][at];
            float alpha = p.A * Scale, under = 1f - alpha;
            r = (p.R * Scale * alpha) + (r * under);
            g = (p.G * Scale * alpha) + (g * under);
            b = (p.B * Scale * alpha) + (b * under);
            a = alpha + (a * under);
        }

        return new Rgba32(Straight(r, a), Straight(g, a), Straight(b, a), (byte)Math.Clamp(MathF.Round(a * 255f), 0f, 255f));
    }

    private static byte Straight(float premultiplied, float alpha) => (byte)Math.Clamp(MathF.Round(premultiplied / alpha * 255f), 0f, 255f);

    // Source over, unclipped: the clips were applied as the planes were kept.
    private static void CompositeKept(Canvas parent, Canvas layer, in RectI region)
    {
        Rgba32[] pixels = LayerBrush.Take(layer);
        parent.Fill(
            new LayerBrush(pixels, layer.Width, layer.Height, region.X, region.Y), RectPaths.Get(region.X, region.Y, region.Width, region.Height), false, IntersectionRule.NonZero,
            1f, OBlend.Normal, AlphaComposition.SrcOver, false, null, null, IntersectionRule.NonZero);
        EffectArrays<Rgba32>.Give(pixels);
    }
}
