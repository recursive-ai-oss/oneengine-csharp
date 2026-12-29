using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// CSS Syntax 3 section 5: the end of the input closes every block and function still open. The tree keeps the text as it was
/// written, so a value that is read against a property's grammar is parsed again with the closers added.
/// </summary>
internal static class EndOfInput
{
    /// <summary>Replaces <paramref name="value"/> with its closed form when it has an open block, function or string; false when it has none.</summary>
    public static bool Close(ref ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        List<char>? closers = null;
        for (int i = r.From; i < r.To; i++)
        {
            char closer = r.Kind(i) switch
            {
                CssTokenKind.Function or CssTokenKind.LeftParen => ')',
                CssTokenKind.LeftBracket => ']',
                CssTokenKind.LeftBrace => '}',
                _ => '\0',
            };
            if (closer != '\0' && r.Close(i) >= r.To)
            {
                (closers ??= []).Add(closer);
            }
        }

        bool openString = r.To > r.From && r.Kind(r.To - 1) == CssTokenKind.QuotedString && !IsTerminated(r.Text(r.To - 1));
        if (closers is null && !openString)
        {
            return false;
        }

        // A string or url() cut off by the end of the input is closed first, or the closers would become part of it.
        var text = new StringBuilder(r.RawText());
        CssTokenKind last = r.Kind(r.To - 1);
        ReadOnlySpan<char> written = r.Text(r.To - 1);
        bool escaped = EndsInEscape(written);
        if (escaped)
        {
            // A backslash at the very end is nothing in a string and U+FFFD elsewhere; left there it would escape the first closer.
            text.Length--;
            if (last != CssTokenKind.QuotedString)
            {
                text.Append('\uFFFD');
            }
        }

        if (last == CssTokenKind.QuotedString && !IsTerminated(written))
        {
            text.Append(written[0]);
        }
        else if (last == CssTokenKind.Url && (written[^1] != ')' || EndsInEscape(written[..^1])))
        {
            text.Append(')');
        }

        for (int i = (closers?.Count ?? 0) - 1; i >= 0; i--)
        {
            text.Append(closers![i]);
        }

        value = CssTree.ParseComponentValueList(text.ToString()).Values;
        return true;
    }

    private static bool IsTerminated(ReadOnlySpan<char> s) => s.Length >= 2 && s[^1] == s[0] && !EndsInEscape(s[..^1]);

    private static bool EndsInEscape(ReadOnlySpan<char> s) => (s.Length - s.TrimEnd('\\').Length) % 2 == 1;
}
