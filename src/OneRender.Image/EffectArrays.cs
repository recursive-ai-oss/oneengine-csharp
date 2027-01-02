using System.Numerics;

namespace OneRender.Image;

// Working arrays of the effects (filters, masks, shadows, projections), kept between drawings. New ones for every drawn region land on the
// large object heap, and the full collections that empty it stop a viewer. They are kept by exact length, because the code over them reads
// Length and a scrolled strip asks for the same sizes again. What is kept is bounded, the longest unused going first, so that the buffers of
// one large page do not stay for ever; nor do those nobody has taken for a while (IdleMemory). Shared by all drawing threads; ImageMemory
// empties it and lowers the bound.
internal static class EffectArrays<T>
    where T : unmanaged
{
    // Bytes of an element: a byte, or a float or a pixel of four bytes.
    private static readonly int s_size = typeof(T) == typeof(byte) ? 1 : 4;
    private const int MaxArrays = 48;

    private static readonly Lock s_gate = new();
    // In the order they were given back, with when that was.
    private static readonly List<(T[] Array, long Given)> s_free = new(MaxArrays + 1);
    private static long s_bytes;

    // A zeroed array of exactly this length.
    public static T[] Take(int length) => Find(length, length) ?? new T[length];

    // A zeroed array of at least this length and at most a quarter more (1024 elements for anything shorter), for callers that read
    // only as much as they asked for: layers whose size changes from one drawing to the next, as tiles and scrolled strips do, still
    // find an array. A new one is rounded up to one of four steps between powers of two, so that sizes close together share it.
    public static T[] TakeAtLeast(int length)
    {
        length = Math.Max(length, 1024);
        int most = (int)Math.Min(length + (length / 4L), Array.MaxLength);
        int step = 1 << (BitOperations.Log2((uint)(length - 1)) - 2);
        return Find(length, most) ?? new T[(int)Math.Min(((long)length + step - 1) / step * step, Array.MaxLength)];
    }

    // Takes the shortest kept array with a length in the range, cleared; of equal ones the last given.
    private static T[]? Find(int least, int most)
    {
        T[]? found = null;
        lock (s_gate)
        {
            int at = -1;
            for (int i = s_free.Count - 1; i >= 0; i--)
            {
                int length = s_free[i].Array.Length;
                if (length >= least && length <= most && (at < 0 || length < s_free[at].Array.Length))
                {
                    at = i;
                }
            }

            if (at >= 0)
            {
                found = s_free[at].Array;
                s_free.RemoveAt(at);
                s_bytes -= Bytes(found);
            }
        }

        if (found is not null)
        {
            Array.Clear(found);
        }

        return found;
    }

    // The caller holds no other reference to the array afterwards.
    public static void Give(T[] array)
    {
        long bytes = Bytes(array);
        lock (s_gate)
        {
            // Read under the lock: whoever lowers the limit empties the list afterwards.
            long limit = ImageMemory.EffectArrayLimit;
            if (bytes > limit / 2)
            {
                return;
            }

            IdleMemory.Watch();
            s_free.Add((array, Environment.TickCount64));
            s_bytes += bytes;
            while (s_bytes > limit || s_free.Count > MaxArrays)
            {
                s_bytes -= Bytes(s_free[0].Array);
                s_free.RemoveAt(0);
            }
        }
    }

    // Drops the arrays given back no later than <before> and not taken since.
    public static void Drop(long before)
    {
        lock (s_gate)
        {
            int count = 0;
            while (count < s_free.Count && s_free[count].Given <= before)
            {
                s_bytes -= Bytes(s_free[count++].Array);
            }

            s_free.RemoveRange(0, count);
        }
    }

    // The bytes now kept.
    internal static long HeldBytes
    {
        get
        {
            lock (s_gate)
            {
                return s_bytes;
            }
        }
    }

    // Drops every kept array. An array that is taken stays with its taker.
    public static void Clear()
    {
        lock (s_gate)
        {
            s_free.Clear();
            s_bytes = 0;
        }
    }

    private static long Bytes(T[] array) => (long)array.Length * s_size;
}
