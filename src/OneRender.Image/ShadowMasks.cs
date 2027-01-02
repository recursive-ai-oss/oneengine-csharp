using System.Numerics;
using OneRender.Painting;

namespace OneRender.Image;

// Everything a blurred shadow's coverage depends on. Its color is not part of it.
internal readonly record struct ShadowKey(
    bool Inset, bool Cut, float Width, float Height, CornerRadii Radii, Matrix3x2 Place, float Sigma, int Columns, int Rows,
    RectF Box, CornerRadii BoxRadii, OneImage.Drawing.Path? Glyphs = null);

// Lines of a mask left out: the line at At stands for itself and the Count lines after it.
internal readonly record struct Stretch(int At, int Count);

// Coverage of a shadow. A kept one is shared and never written again; one too large to keep borrows its array until Done.
internal readonly record struct ShadowMask(byte[] Bytes, bool Borrowed)
{
    public void Done()
    {
        if (Borrowed)
        {
            EffectArrays<byte>.Give(Bytes);
        }
    }
}

// Blurring a shadow costs far more than laying it down, and a box that casts one is drawn again with every change near it. The
// masks are shared by all drawing threads and dropped together when they pass the limit, or when none has been used for a while
// (IdleMemory).
internal static class ShadowMasks
{
    public const int MaxEntry = 1 << 20;
    private const long MaxBytes = 8L << 20;

    private static readonly Dictionary<ShadowKey, byte[]> s_masks = [];
    private static readonly Lock s_gate = new();
    private static long s_bytes;
    private static long s_used;

    public static void Clear()
    {
        lock (s_gate)
        {
            s_masks.Clear();
            s_bytes = 0;
        }
    }

    // Drops the masks when none has been found or kept since IdleMemory.Milliseconds before <now>.
    public static void Age(long now)
    {
        lock (s_gate)
        {
            if (now - s_used >= IdleMemory.Milliseconds)
            {
                Clear();
            }
        }
    }

    public static ShadowMask? Find(in ShadowKey key)
    {
        lock (s_gate)
        {
            s_used = Environment.TickCount64;
            return s_masks.TryGetValue(key, out byte[]? mask) ? new ShadowMask(mask, false) : null;
        }
    }

    // Takes over an array from EffectArrays.
    public static ShadowMask Keep(in ShadowKey key, byte[] mask, int length)
    {
        if (length > MaxEntry)
        {
            return new ShadowMask(mask, true);
        }

        byte[] kept = mask.AsSpan(0, length).ToArray();
        EffectArrays<byte>.Give(mask);
        lock (s_gate)
        {
            IdleMemory.Watch();
            s_used = Environment.TickCount64;
            if (s_bytes + length > MaxBytes)
            {
                Clear();
            }

            if (s_masks.TryAdd(key, kept))
            {
                s_bytes += length;
            }
        }

        return new ShadowMask(kept, false);
    }
}
