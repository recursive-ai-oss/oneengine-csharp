using OneRender.Painting;
using Canvas = OneImage.Canvas;
using ImageRect = OneImage.ImageRect;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// The pixels of a filtered layer before the filter, and after it when that is already known.
internal readonly record struct FilterInput(FilterOp[] Ops, float Scale, int Width, int Height, Rgba32[] Pixels, Rgba32[]? Result)
{
    // Remembers what the filters made of this input, which then belongs to the cache.
    public void Keep(Canvas filtered, in ImageRect area)
    {
        var result = new Rgba32[Pixels.Length];
        filtered.CopyTo<Rgba32>(result, area);
        FilterResults.Keep(this with { Result = result });
    }

    // Gives back a looked-up input, which was only compared.
    public void Done() => EffectArrays<Rgba32>.Give(Pixels);
}

// A filter is run again with every drawing that meets its layer, though the layer mostly holds what it held: the last few results are
// kept with their inputs and used when the input is the same pixel for pixel. Comparing costs far less than filtering.
internal static class FilterResults
{
    // Pixels of one layer; input and result take eight bytes each.
    public const int MaxPixels = 1 << 20;
    private const long MaxBytes = 16L << 20;

    private static readonly Lock s_gate = new();
    private static readonly List<FilterInput> s_kept = [];
    private static long s_bytes;

    // The filter runs this thread was saved, for tests.
    [ThreadStatic]
    internal static int t_hits;

    public static void Clear()
    {
        lock (s_gate)
        {
            s_kept.Clear();
            s_bytes = 0;
        }
    }

    // The layer to be filtered, with the result if it is known. Null when the filter is not one to remember: an SVG filter also
    // depends on its markup and the images it names.
    public static FilterInput? Read(Canvas layer, in ImageRect area, in DisplayItem push, float scale)
    {
        if ((long)area.Width * area.Height > MaxPixels)
        {
            return null;
        }

        var ops = new FilterOp[push.FilterOpCount];
        for (int i = 0; i < ops.Length; i++)
        {
            ops[i] = push.GetFilterOp(i);
            if (ops[i].Kind == FilterOpKind.Url)
            {
                return null;
            }
        }

        Rgba32[] pixels = EffectArrays<Rgba32>.Take(area.Width * area.Height);
        layer.CopyTo<Rgba32>(pixels, area);
        lock (s_gate)
        {
            for (int i = s_kept.Count - 1; i >= 0; i--)
            {
                FilterInput kept = s_kept[i];
                if (kept.Width == area.Width && kept.Height == area.Height && kept.Scale == scale && kept.Ops.AsSpan().SequenceEqual(ops)
                    && kept.Pixels.AsSpan().SequenceEqual(pixels))
                {
                    s_kept.RemoveAt(i);
                    s_kept.Add(kept);
                    t_hits++;
                    return kept with { Pixels = pixels };
                }
            }
        }

        return new FilterInput(ops, scale, area.Width, area.Height, pixels, null);
    }

    public static void Keep(in FilterInput entry)
    {
        lock (s_gate)
        {
            s_kept.Add(entry);
            s_bytes += entry.Pixels.Length * 8L;
            while (s_bytes > MaxBytes)
            {
                s_bytes -= s_kept[0].Pixels.Length * 8L;
                s_kept.RemoveAt(0);
            }
        }
    }
}
