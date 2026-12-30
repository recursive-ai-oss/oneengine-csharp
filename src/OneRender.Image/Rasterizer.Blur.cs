using System.Numerics;
using System.Runtime.Intrinsics;
using OneRender.Painting;
using ImageRect = OneImage.ImageRect;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// Gaussian blur and drop shadow, a row at a time. Only the rows the blur's window covers are held, so the working memory grows with
// the deviation and not with the height of the layer. A filter chain that is a single blur() or drop-shadow() goes from the layer's
// pixels to the result's pixels this way, with no float copy of the layer.
internal sealed partial class Rasterizer
{
    // Rows of premultiplied RGBA floats. A blur reads each row once, top to bottom.
    private interface IRowSource
    {
        void Read(int y, Span<float> into);
    }

    private interface IRowSink
    {
        // May change the row it is handed.
        void Write(int y, Span<float> row);
    }

    private readonly struct FloatRows(float[] pixels, int stride) : IRowSource, IRowSink
    {
        public void Read(int y, Span<float> into) => pixels.AsSpan(y * stride, stride).CopyTo(into);

        public void Write(int y, Span<float> row) => row.CopyTo(pixels.AsSpan(y * stride, stride));
    }

    // Premultiplied floats of a pixel.
    private static void ToFloat(ReadOnlySpan<Rgba32> pixels, Span<float> into)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            float a = pixels[i].A / 255f;
            into[i * 4] = pixels[i].R / 255f * a;
            into[(i * 4) + 1] = pixels[i].G / 255f * a;
            into[(i * 4) + 2] = pixels[i].B / 255f * a;
            into[(i * 4) + 3] = a;
        }
    }

    // Straight-alpha pixels of premultiplied floats. A pixel with no alpha is left as it is, so the destination starts out clear.
    private static void ToPixels(ReadOnlySpan<float> f, Span<Rgba32> pixels)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            float a = Math.Clamp(f[(i * 4) + 3], 0f, 1f);
            if (a <= 0f)
            {
                continue;
            }

            pixels[i] = new Rgba32(
                (byte)Math.Clamp(MathF.Round(f[i * 4] / a * 255f), 0f, 255f),
                (byte)Math.Clamp(MathF.Round(f[(i * 4) + 1] / a * 255f), 0f, 255f),
                (byte)Math.Clamp(MathF.Round(f[(i * 4) + 2] / a * 255f), 0f, 255f),
                (byte)Math.Clamp(MathF.Round(a * 255f), 0f, 255f));
        }
    }

    // A box of pixels in an array whose rows are stride pixels apart.
    private readonly record struct PixelBox(Rgba32[] Pixels, int Stride, int X, int Y, int Width, int Height)
    {
        public Span<Rgba32> Row(int y) => Pixels.AsSpan(((Y + y) * Stride) + X, Width);
    }

    private readonly struct PixelSource(PixelBox box) : IRowSource
    {
        public void Read(int y, Span<float> into) => ToFloat(box.Row(y), into);
    }

    // The shadow before its blur: the color where the input, offset by (dx, dy), has alpha (Filter Effects 1, drop-shadow()).
    private readonly struct PixelShadow(PixelBox box, int dx, int dy, PaintColor color) : IRowSource
    {
        public void Read(int y, Span<float> into)
        {
            into.Clear();
            int sy = y - dy;
            if (sy < 0 || sy >= box.Height)
            {
                return;
            }

            ReadOnlySpan<Rgba32> row = box.Row(sy);
            for (int x = Math.Max(dx, 0), end = (int)Math.Min(box.Width, (long)box.Width + dx); x < end; x++)
            {
                Shade(into.Slice(x * 4, 4), row[x - dx].A / 255f, color);
            }
        }
    }

    private readonly struct FloatShadow(float[] pixels, int w, int h, int dx, int dy, PaintColor color) : IRowSource
    {
        public void Read(int y, Span<float> into)
        {
            into.Clear();
            int sy = y - dy;
            if (sy < 0 || sy >= h)
            {
                return;
            }

            for (int x = Math.Max(dx, 0), end = (int)Math.Min(w, (long)w + dx); x < end; x++)
            {
                Shade(into.Slice(x * 4, 4), pixels[(((sy * w) + x - dx) * 4) + 3], color);
            }
        }
    }

    private static void Shade(Span<float> into, float alpha, PaintColor color)
    {
        float a = alpha * color.A;
        into[0] = color.R * a;
        into[1] = color.G * a;
        into[2] = color.B * a;
        into[3] = a;
    }

    private readonly struct PixelSink(PixelBox box) : IRowSink
    {
        public void Write(int y, Span<float> row) => ToPixels(row, box.Row(y));
    }

    // Puts the input over its blurred shadow.
    private readonly struct UnderSink(PixelBox input, PixelBox output) : IRowSink
    {
        public void Write(int y, Span<float> row)
        {
            ReadOnlySpan<Rgba32> over = input.Row(y);
            for (int x = 0; x < over.Length; x++)
            {
                Rgba32 pixel = over[x];
                float alpha = pixel.A / 255f, inv = 1f - alpha;
                Span<float> at = row.Slice(x * 4, 4);
                at[0] = (pixel.R / 255f * alpha) + (at[0] * inv);
                at[1] = (pixel.G / 255f * alpha) + (at[1] * inv);
                at[2] = (pixel.B / 255f * alpha) + (at[2] * inv);
                at[3] = alpha + (at[3] * inv);
            }

            ToPixels(row, output.Row(y));
        }
    }

    // The chain that goes from pixels to pixels without a float layer: a single blur or drop shadow.
    private static bool FiltersByRows(in DisplayItem push) =>
        push.FilterOpCount == 1 && push.GetFilterOp(0).Kind is FilterOpKind.Blur or FilterOpKind.DropShadow;

    // Runs such a chain. The result array is clear and as large as the input, which is not written. Like ApplyCropped, it works on
    // the box of the ink grown by the filter's reach when that is under half the layer.
    private void FilterPixels(Rgba32[] input, Rgba32[] result, int w, int h, in FilterOp op, float scale)
    {
        double reach = op.Kind == FilterOpKind.Blur ? BlurReach(op.A * scale) : DropShadowReach(op, scale);
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            ReadOnlySpan<Rgba32> row = input.AsSpan(y * w, w);
            for (int x = 0; x < w; x++)
            {
                if (row[x].A != 0)
                {
                    x0 = Math.Min(x0, x);
                    x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y);
                    y1 = Math.Max(y1, y);
                }
            }
        }

        if (x1 < 0)
        {
            return;
        }

        int pad = (int)Math.Min(Math.Ceiling(reach) + 1, int.MaxValue / 4);
        x0 = Math.Max(x0 - pad, 0);
        y0 = Math.Max(y0 - pad, 0);
        x1 = Math.Min(x1 + pad, w - 1);
        y1 = Math.Min(y1 + pad, h - 1);
        int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
        if ((long)cw * ch * 2 > (long)w * h)
        {
            (x0, y0, cw, ch) = (0, 0, w, h);
        }

        var from = new PixelBox(input, w, x0, y0, cw, ch);
        var to = new PixelBox(result, w, x0, y0, cw, ch);
        if (op.Kind == FilterOpKind.Blur)
        {
            var source = new PixelSource(from);
            var sink = new PixelSink(to);
            BlurRows(ref source, ref sink, cw, ch, op.A * scale);
        }
        else
        {
            var source = new PixelShadow(from, (int)MathF.Round(op.A * scale), (int)MathF.Round(op.B * scale), op.Color);
            var sink = new UnderSink(from, to);
            BlurRows(ref source, ref sink, cw, ch, op.C * scale);
        }
    }

    private static double DropShadowReach(in FilterOp op, float scale) =>
        Math.Max(Math.Abs((double)op.A * scale), Math.Abs((double)op.B * scale)) + 1 + BlurReach(op.C * scale);

    private float[] DropShadow(float[] px, int w, int h, in FilterOp op, float scale)
    {
        int dx = (int)MathF.Round(op.A * scale), dy = (int)MathF.Round(op.B * scale);
        float[] sh = EffectArrays<float>.Take(px.Length);
        var source = new FloatShadow(px, w, h, dx, dy, op.Color);
        var sink = new FloatRows(sh, w * 4);
        BlurRows(ref source, ref sink, w, h, op.C * scale);
        for (int i = 0; i < px.Length; i += 4)
        {
            float inv = 1f - px[i + 3];
            sh[i] = px[i] + (sh[i] * inv);
            sh[i + 1] = px[i + 1] + (sh[i + 1] * inv);
            sh[i + 2] = px[i + 2] + (sh[i + 2] * inv);
            sh[i + 3] = px[i + 3] + (sh[i + 3] * inv);
        }

        EffectArrays<float>.Give(px);
        return sh;
    }

    // Gaussian blur of premultiplied data, in place.
    private float[] Blur(float[] px, int w, int h, float sigma)
    {
        if (sigma > 0.05f)
        {
            var rows = new FloatRows(px, w * 4);
            BlurRows(ref rows, ref rows, w, h, sigma);
        }

        return px;
    }

    // Filter Effects 1 §5.1: standard deviation sigma; Gaussian for small sigma, three box blurs of the size the SVG filter spec gives
    // for large ones. Pixels outside the layer count as transparent. Row p reaches the sink only after the source has given every row
    // up to p, so the sink may write over what the source reads.
    //
    // The passes treat the four channels of a pixel as one vector, and the vertical passes walk whole rows. Each lane does the same
    // additions in the same order as one channel of one column would on its own, so the result does not depend on the vector width.
    private void BlurRows<TSource, TSink>(ref TSource source, ref TSink sink, int w, int h, float sigma)
        where TSource : struct, IRowSource
        where TSink : struct, IRowSink
    {
        sigma = Math.Min(sigma, MaxSigma);
        int stride = w * 4;
        if (!(sigma > 0.05f))
        {
            float[] line = EffectArrays<float>.TakeAtLeast(stride);
            for (int y = 0; y < h; y++)
            {
                _ct.ThrowIfCancellationRequested();
                source.Read(y, line.AsSpan(0, stride));
                sink.Write(y, line.AsSpan(0, stride));
            }

            EffectArrays<float>.Give(line);
        }
        else if (sigma <= 8f)
        {
            GaussianRows(ref source, ref sink, w, h, sigma);
        }
        else
        {
            BoxBlurRows(ref source, ref sink, w, h, (int)MathF.Floor((sigma * 3f * MathF.Sqrt(2f * MathF.PI) / 4f) + 0.5f));
        }
    }

    private void GaussianRows<TSource, TSink>(ref TSource source, ref TSink sink, int w, int h, float sigma)
        where TSource : struct, IRowSource
        where TSink : struct, IRowSink
    {
        int r = (int)MathF.Ceiling(sigma * 3f), stride = w * 4;
        Span<float> k = stackalloc float[(2 * r) + 1];
        float sum = 0f;
        for (int i = -r; i <= r; i++)
        {
            k[i + r] = MathF.Exp(-(i * i) / (2f * sigma * sigma));
            sum += k[i + r];
        }

        for (int i = 0; i < k.Length; i++)
        {
            k[i] /= sum;
        }

        // One row in, one row out, and a ring of the rows blurred across that the window down the column covers.
        int kept = Math.Min(h, (2 * r) + 1);
        float[] work = EffectArrays<float>.TakeAtLeast((kept + 2) * stride);
        Span<float> line = work.AsSpan(0, stride), into = work.AsSpan(stride, stride), ring = work.AsSpan(2 * stride, kept * stride);
        int next = 0;
        for (int p = 0; p < h; p++)
        {
            _ct.ThrowIfCancellationRequested();
            int from = Math.Max(0, p - r), to = Math.Min(h - 1, p + r);
            for (; next <= to; next++)
            {
                source.Read(next, line);
                ConvolveRow(work, (2 + (next % kept)) * stride, w, k, r);
            }

            into.Clear();
            for (int q = from; q <= to; q++)
            {
                AddScaled(into, ring.Slice(q % kept * stride, stride), k[q - p + r]);
            }

            sink.Write(p, into);
        }

        EffectArrays<float>.Give(work);
    }

    // From the row at the start of the array to the one at the given place. The array is indexed directly: a span made for every
    // pixel of the window costs more than the sum.
    private static void ConvolveRow(float[] work, int to, int w, ReadOnlySpan<float> k, int r)
    {
        for (int p = 0; p < w; p++)
        {
            Vector128<float> acc = Vector128<float>.Zero;
            int from = Math.Max(0, p - r), last = Math.Min(w - 1, p + r);
            for (int q = from; q <= last; q++)
            {
                acc += Vector128.Create(work, q * 4) * k[q - p + r];
            }

            acc.CopyTo(work, to + (p * 4));
        }
    }

    private static void AddScaled(Span<float> into, ReadOnlySpan<float> row, float weight)
    {
        int i = 0;
        for (; i <= into.Length - Vector<float>.Count; i += Vector<float>.Count)
        {
            (new Vector<float>(into[i..]) + (new Vector<float>(row[i..]) * weight)).CopyTo(into[i..]);
        }

        for (; i < into.Length; i++)
        {
            into[i] += row[i] * weight;
        }
    }

    // Three passes, each a box across and then a box down, of width d centered on the pixel (for even d, the SVG rule's offset
    // alternation is not applied: the box is centered at a half pixel). d is over 1 for every deviation that comes here.
    private readonly record struct BoxWindow(int Width, int Height, int Left, int Right, int Kept)
    {
        public int Stride => Width * 4;

        // Of one pass: the row coming in, the running sums, and the ring of rows blurred across.
        public int PassLength => (Kept + 2) * Stride;
    }

    // One array a pass: together they would often be too large to be kept for the next drawing.
    private readonly record struct BoxWork(float[] First, float[] Second, float[] Third)
    {
        public float[] this[int pass] => pass == 0 ? First : pass == 1 ? Second : Third;
    }

    private void BoxBlurRows<TSource, TSink>(ref TSource source, ref TSink sink, int w, int h, int d)
        where TSource : struct, IRowSource
        where TSink : struct, IRowSink
    {
        var box = new BoxWindow(w, h, d / 2, d - (d / 2) - 1, Math.Min(h, d + 1));
        var work = new BoxWork(
            EffectArrays<float>.TakeAtLeast(box.PassLength),
            EffectArrays<float>.TakeAtLeast(box.PassLength),
            EffectArrays<float>.TakeAtLeast(box.PassLength));
        float[] last = EffectArrays<float>.TakeAtLeast(box.Stride);
        Span<float> into = last.AsSpan(0, box.Stride);
        for (int p = 0; p < h; p++)
        {
            BoxRow(ref source, in work, in box, 2, p, into);
            sink.Write(p, into);
        }

        EffectArrays<float>.Give(last);
        EffectArrays<float>.Give(work.First);
        EffectArrays<float>.Give(work.Second);
        EffectArrays<float>.Give(work.Third);
    }

    // Row p of a pass. The rows of each pass are asked for in order, once each.
    private void BoxRow<TSource>(ref TSource source, in BoxWork work, in BoxWindow box, int pass, int p, Span<float> into)
        where TSource : struct, IRowSource
    {
        _ct.ThrowIfCancellationRequested();
        int stride = box.Stride;
        float[] own = work[pass];
        Span<float> sums = own.AsSpan(stride, stride);
        float inv = 1f / (box.Left + box.Right + 1);
        if (p == 0)
        {
            sums.Clear();
            for (int q = 0; q <= Math.Min(box.Right, box.Height - 1); q++)
            {
                Accumulate(sums, BlurredAcross(ref source, in work, in box, pass, q), 1f);
            }
        }

        int i = 0;
        for (; i <= stride - Vector<float>.Count; i += Vector<float>.Count)
        {
            (new Vector<float>(sums[i..]) * inv).CopyTo(into[i..]);
        }

        for (; i < stride; i++)
        {
            into[i] = sums[i] * inv;
        }

        int add = p + box.Right + 1, sub = p - box.Left;
        if (add < box.Height)
        {
            Accumulate(sums, BlurredAcross(ref source, in work, in box, pass, add), 1f);
        }

        if (sub >= 0)
        {
            Accumulate(sums, own.AsSpan((2 + (sub % box.Kept)) * stride, stride), -1f);
        }
    }

    // Takes row q of what a pass reads, blurs it across into the pass's ring and returns it there.
    private ReadOnlySpan<float> BlurredAcross<TSource>(ref TSource source, in BoxWork work, in BoxWindow box, int pass, int q)
        where TSource : struct, IRowSource
    {
        int stride = box.Stride;
        float[] own = work[pass];
        Span<float> line = own.AsSpan(0, stride);
        int row = (2 + (q % box.Kept)) * stride;
        if (pass == 0)
        {
            source.Read(q, line);
        }
        else
        {
            BoxRow(ref source, in work, in box, pass - 1, q, line);
        }

        int w = box.Width, left = box.Left, right = box.Right;
        float inv = 1f / (left + right + 1);
        Vector128<float> sum = Vector128<float>.Zero;
        for (int x = 0; x <= Math.Min(right, w - 1); x++)
        {
            sum += Vector128.Create(own, x * 4);
        }

        for (int x = 0; x < w; x++)
        {
            (sum * inv).CopyTo(own, row + (x * 4));
            int add = x + right + 1, sub = x - left;
            if (add < w)
            {
                sum += Vector128.Create(own, add * 4);
            }

            if (sub >= 0)
            {
                sum -= Vector128.Create(own, sub * 4);
            }
        }

        return own.AsSpan(row, stride);
    }

    // sums += row, or sums -= row.
    private static void Accumulate(Span<float> sums, ReadOnlySpan<float> row, float sign)
    {
        int i = 0;
        for (; i <= sums.Length - Vector<float>.Count; i += Vector<float>.Count)
        {
            Vector<float> s = new(sums[i..]), v = new(row[i..]);
            (sign > 0f ? s + v : s - v).CopyTo(sums[i..]);
        }

        for (; i < sums.Length; i++)
        {
            sums[i] = sign > 0f ? sums[i] + row[i] : sums[i] - row[i];
        }
    }
}
