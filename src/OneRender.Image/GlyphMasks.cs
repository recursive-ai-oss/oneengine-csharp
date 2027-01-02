using System.Numerics;
using OneImage.Drawing;
using Path = OneImage.Drawing.Path;

namespace OneRender.Image;

// What decides the coverage of a batch of glyph outlines: the outlines, the scale they are drawn at and where between pixels they
// start, to a 256th. Whole pixels of the position only move the mask.
internal readonly record struct GlyphMaskKey(Path Outlines, float ScaleX, float ScaleY, int PhaseX, int PhaseY);

// Coverage of a batch, its top left X, Y pixels from the whole pixel the batch starts at.
internal sealed record GlyphMask(byte[] Coverage, int X, int Y, int Width, int Height);

// Text is drawn again with every change near it, and rasterizing its outlines costs many times laying down the coverage they give. The
// masks of drawn batches are kept, shared by all drawing threads, in two halves: new ones fill the young half, and when it is full the
// old half is dropped; an old mask that is used again moves back. The halves also change places every so often (IdleMemory), so that
// the text of a page that has gone does not stay.
internal static class GlyphMasks
{
    public const int MaxBytes = 8 << 20;

    // A larger batch (large display type) is filled from its outlines each time.
    public const int MaxMask = 1 << 18;

    private const int Steps = 256;

    // An entry's own objects, beyond its coverage.
    private const int Overhead = 128;

    private static readonly Lock s_gate = new();
    private static Dictionary<GlyphMaskKey, GlyphMask> s_young = [];
    private static Dictionary<GlyphMaskKey, GlyphMask> s_old = [];
    private static long s_youngBytes;
    private static long s_aged;

    // The rasterizations this thread has done, for tests.
    [ThreadStatic]
    internal static int t_rasterized;

    public static void Clear()
    {
        lock (s_gate)
        {
            s_young = [];
            s_old = [];
            s_youngBytes = 0;
        }
    }

    // Drops the old half and makes the young one old, if IdleMemory.Milliseconds have passed since the last time: what is drawn
    // moves back, and what is not goes the next time.
    public static void Age(long now)
    {
        lock (s_gate)
        {
            if (now - s_aged >= IdleMemory.Milliseconds)
            {
                s_aged = now;
                Swap();
            }
        }
    }

    // The mask of the outlines under an upright scale and a move, and the whole pixel it is placed from. Null when it is too large.
    public static GlyphMask? Get(Path outlines, in Matrix3x2 m, out int originX, out int originY)
    {
        originX = originY = 0;
        if (!(MathF.Abs(m.M31) < 1e7f && MathF.Abs(m.M32) < 1e7f))
        {
            return null;
        }

        // To the nearest step, carrying into the whole pixel.
        long x = (long)MathF.Round(m.M31 * Steps), y = (long)MathF.Round(m.M32 * Steps);
        originX = (int)(x >> 8);
        originY = (int)(y >> 8);
        var key = new GlyphMaskKey(outlines, m.M11, m.M22, (int)(x & (Steps - 1)), (int)(y & (Steps - 1)));
        lock (s_gate)
        {
            if (s_young.TryGetValue(key, out GlyphMask? kept))
            {
                return kept;
            }

            if (s_old.Remove(key, out kept))
            {
                Put(key, kept);
                return kept;
            }
        }

        if (Rasterize(in key) is not { } made)
        {
            return null;
        }

        lock (s_gate)
        {
            Put(key, made);
        }

        return made;
    }

    private static GlyphMask? Rasterize(in GlyphMaskKey key)
    {
        var b = key.Outlines.Bounds;
        float fx = key.PhaseX / (float)Steps, fy = key.PhaseY / (float)Steps;

        // A curve can reach past the flattened bounds by the flattening tolerance, which the scale widens.
        float padX = 1f + (Path.DefaultTolerance * key.ScaleX), padY = 1f + (Path.DefaultTolerance * key.ScaleY);
        double left = Math.Floor((b.X * key.ScaleX) + fx - padX), top = Math.Floor((b.Y * key.ScaleY) + fy - padY);
        double width = Math.Ceiling(((b.X + b.Width) * key.ScaleX) + fx + padX) - left, height = Math.Ceiling(((b.Y + b.Height) * key.ScaleY) + fy + padY) - top;
        if (!(width > 0 && height > 0 && width * height <= MaxMask && Math.Abs(left) < 1e7 && Math.Abs(top) < 1e7))
        {
            return null;
        }

        t_rasterized++;
        var coverage = new byte[(int)width * (int)height];
        var place = new Matrix3x2(key.ScaleX, 0, 0, key.ScaleY, fx - (float)left, fy - (float)top);
        key.Outlines.Rasterize(coverage, (int)width, (int)height, place, IntersectionRule.NonZero);
        return new GlyphMask(coverage, (int)left, (int)top, (int)width, (int)height);
    }

    // Under the lock.
    private static void Swap()
    {
        (s_young, s_old) = (s_old, s_young);
        s_young.Clear();
        s_youngBytes = 0;
    }

    // Under the lock.
    private static void Put(in GlyphMaskKey key, GlyphMask mask)
    {
        long bytes = mask.Coverage.Length + Overhead;
        long limit = Math.Min(MaxBytes, ImageMemory.GlyphOutlineLimit);
        if (bytes > limit / 2)
        {
            return;
        }

        IdleMemory.Watch();
        if (s_youngBytes + bytes > limit / 2)
        {
            Swap();
        }

        if (s_young.TryAdd(key, mask))
        {
            s_youngBytes += bytes;
        }
    }
}
