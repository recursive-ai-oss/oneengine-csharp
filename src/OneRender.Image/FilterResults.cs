using OneRender.Painting;
using Canvas = OneImage.Canvas;
using ImageRect = OneImage.ImageRect;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// A filter is run again with every drawing that meets its layer, though the layer mostly holds what it held: the last few results are
// kept with their inputs and used when the input is the same pixel for pixel. Comparing costs far less than filtering. One no drawing
// has used for a while is let go (IdleMemory). The arrays
// come from EffectArrays and go back when their entry is dropped for a newer one, so they are only read under the lock.
internal static class FilterResults
{
    // Pixels of one layer; input and result take eight bytes each.
    public const int MaxPixels = 1 << 20;
    private const long MaxBytes = 16L << 20;

    // The first Width * Height pixels of the two arrays are the layer's.
    private readonly record struct Entry(FilterOp[] Ops, float Scale, int Width, int Height, Rgba32[] Pixels, Rgba32[] Result, long Used)
    {
        // Counted by the layer's size, not the arrays' rounded one, which is at most a quarter more for the 1024 pixels and up that
        // an array has at least: so the limit holds as many results as layers of exact size would.
        public long Bytes => Math.Max(Width * (long)Height, 1024) * 8;
    }

    private static readonly Lock s_gate = new();
    private static readonly List<Entry> s_kept = [];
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

    // Drops the results not used since <before>. Their arrays are left to the collector: kept arrays would only be dropped later.
    public static void Drop(long before)
    {
        lock (s_gate)
        {
            // The longest unused is first.
            int count = 0;
            while (count < s_kept.Count && s_kept[count].Used <= before)
            {
                s_bytes -= s_kept[count++].Bytes;
            }

            s_kept.RemoveRange(0, count);
        }
    }

    // False when the filter is not one to remember: an SVG filter also depends on its markup and the images it names.
    public static bool Remembers(in DisplayItem push, in ImageRect area)
    {
        if ((long)area.Width * area.Height > MaxPixels)
        {
            return false;
        }

        for (int i = 0; i < push.FilterOpCount; i++)
        {
            if (push.GetFilterOp(i).Kind == FilterOpKind.Url)
            {
                return false;
            }
        }

        return true;
    }

    // Puts the known result of the filters on this input into the layer, if there is one.
    public static bool TryDraw(Canvas layer, Rgba32[] input, in DisplayItem push, float scale, in ImageRect area)
    {
        int count = area.Width * area.Height;
        lock (s_gate)
        {
            for (int i = s_kept.Count - 1; i >= 0; i--)
            {
                Entry kept = s_kept[i];
                if (kept.Width == area.Width && kept.Height == area.Height && kept.Scale == scale && Same(kept.Ops, in push)
                    && kept.Pixels.AsSpan(0, count).SequenceEqual(input.AsSpan(0, count)))
                {
                    s_kept.RemoveAt(i);
                    s_kept.Add(kept with { Used = Environment.TickCount64 });
                    layer.CopyFrom<Rgba32>(kept.Result.AsSpan(0, count), area);
                    t_hits++;
                    return true;
                }
            }
        }

        return false;
    }

    // Takes over both arrays, which came from EffectArrays.
    public static void Keep(in DisplayItem push, float scale, in ImageRect area, Rgba32[] input, Rgba32[] result)
    {
        var ops = new FilterOp[push.FilterOpCount];
        for (int i = 0; i < ops.Length; i++)
        {
            ops[i] = push.GetFilterOp(i);
        }

        var entry = new Entry(ops, scale, area.Width, area.Height, input, result, Environment.TickCount64);
        lock (s_gate)
        {
            IdleMemory.Watch();
            s_kept.Add(entry);
            s_bytes += entry.Bytes;
            while (s_bytes > MaxBytes)
            {
                Entry old = s_kept[0];
                s_bytes -= old.Bytes;
                s_kept.RemoveAt(0);
                EffectArrays<Rgba32>.Give(old.Pixels);
                EffectArrays<Rgba32>.Give(old.Result);
            }
        }
    }

    private static bool Same(FilterOp[] ops, in DisplayItem push)
    {
        if (ops.Length != push.FilterOpCount)
        {
            return false;
        }

        for (int i = 0; i < ops.Length; i++)
        {
            if (!ops[i].Equals(push.GetFilterOp(i)))
            {
                return false;
            }
        }

        return true;
    }
}
