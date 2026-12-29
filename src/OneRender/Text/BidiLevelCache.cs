using OneFont;

namespace OneRender.Text;

/// <summary>
/// The bidi levels of paragraphs laid out before. A page lays its paragraphs out again and again with the same text, and resolving
/// one takes arrays several times its size; the levels depend on the text and the base direction alone. Each thread keeps its own,
/// up to a bound of characters.
/// </summary>
internal static class BidiLevelCache
{
    private const int LongestKept = 16 * 1024;
    private const int TotalKept = 128 * 1024;

    private readonly record struct Resolved(byte[] Levels, int Paragraph);

    private sealed class Store
    {
        // One table for each base direction.
        public readonly Dictionary<string, Resolved>[] Tables = [new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal)];
        public int Characters;
    }

    [ThreadStatic]
    private static Store? t_store;

    public static void Get(ReadOnlySpan<char> text, TextDirection direction, Span<byte> levels, out int paragraphLevel)
    {
        Store store = t_store ??= new Store();
        Dictionary<string, Resolved> table = store.Tables[direction == TextDirection.LeftToRight ? 0 : direction == TextDirection.RightToLeft ? 1 : 2];
        if (table.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out Resolved held))
        {
            held.Levels.CopyTo(levels);
            paragraphLevel = held.Paragraph;
            return;
        }

        TextShaping.GetBidiLevels(text, direction, levels, out paragraphLevel);
        if (text.Length > LongestKept)
        {
            return;
        }

        if (store.Characters + text.Length > TotalKept)
        {
            foreach (Dictionary<string, Resolved> each in store.Tables)
            {
                each.Clear();
            }

            store.Characters = 0;
        }

        table[text.ToString()] = new Resolved(levels[..text.Length].ToArray(), paragraphLevel);
        store.Characters += text.Length;
    }
}
