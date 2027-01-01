using System.Runtime.CompilerServices;
using OneRender.Painting;

namespace OneRender.Image;

// The SVG documents that could not be decoded, and what they were to be drawn at, so that a page does not decode them again for every
// frame. An entry goes with the markup string it was read from (the list, store or document holding it).
internal static class SvgFailures
{
    private const int PerMarkup = 16;

    // FittedLength tells apart the documents cut down to fit the work a rendering has left.
    public readonly record struct Key(float Width, float Height, int PixelWidth, int PixelHeight, PaintColor Color, int FittedLength, RectF? Window = null);

    private static readonly ConditionalWeakTable<string, List<(Key Key, bool OverLimit)>> s_failed = [];
    private static readonly Lock s_gate = new();

    // The decodes made on this thread, for tests.
    [ThreadStatic]
    public static int Decodes;

    public static bool Contains(string markup, in Key key, out bool overLimit)
    {
        lock (s_gate)
        {
            if (s_failed.TryGetValue(markup, out var list))
            {
                foreach ((Key k, bool over) in list)
                {
                    if (k == key)
                    {
                        overLimit = over;
                        return true;
                    }
                }
            }
        }

        overLimit = false;
        return false;
    }

    public static void Add(string markup, in Key key, bool overLimit)
    {
        lock (s_gate)
        {
            var list = s_failed.GetValue(markup, static _ => []);
            if (list.Count >= PerMarkup)
            {
                list.RemoveAt(0);
            }

            list.Add((key, overLimit));
        }
    }
}
