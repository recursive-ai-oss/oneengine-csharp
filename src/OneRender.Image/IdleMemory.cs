using System;

namespace OneRender.Image;

// The stores shared by all drawings are bounded, but what one page filled them with would stay under every page after it. So after a
// full collection, what no drawing has used for a while goes. Nothing is looked at while drawing and no timer runs: a process that
// allocates nothing keeps what it has.
internal static class IdleMemory
{
    public const long Milliseconds = 10_000;

    static IdleMemory() => _ = new Collected();

    // Starts the looking; the stores call it when they keep something.
    public static void Watch()
    {
    }

    // Drops what has not been used since Milliseconds before <now>, a value of Environment.TickCount64.
    internal static void Sweep(long now)
    {
        long before = now - Milliseconds;
        EffectArrays<byte>.Drop(before);
        EffectArrays<float>.Drop(before);
        EffectArrays<OneImage.Rgba32>.Drop(before);
        FilterResults.Drop(before);
        ShadowMasks.Age(now);
        GlyphMasks.Age(now);
    }

    // Unreachable from the start, so its finalizer runs after a collection, and once it is old after each full one.
    private sealed class Collected
    {
        ~Collected()
        {
            if (!Environment.HasShutdownStarted)
            {
                Sweep(Environment.TickCount64);
                GC.ReRegisterForFinalize(this);
            }
        }
    }
}
