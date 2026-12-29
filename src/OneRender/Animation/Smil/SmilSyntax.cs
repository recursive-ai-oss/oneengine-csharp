using System.Globalization;

namespace OneRender.Animation.Smil;

// The attribute grammars of SVG animation elements (SVG Animations 2, after SMIL Animation 3): clock values, begin and end
// lists, lists of values, key times and key splines. Every parser takes untrusted text, bounds its length and never recurses.
internal static class SmilSyntax
{
    private static readonly System.Buffers.SearchValues<char> AsciiDigits = System.Buffers.SearchValues.Create("0123456789");

    /// <summary>Longest attribute an animation element reads.</summary>
    public const int MaxText = 65536;

    /// <summary>Most entries of a values, keyTimes, keySplines or keyPoints list.</summary>
    public const int MaxList = 1000;

    /// <summary>Most conditions of one begin or end list.</summary>
    public const int MaxConditions = 256;

    // Times beyond this are taken as this: about three million years, so arithmetic on them stays finite and exact enough.
    private const double MaxSeconds = 1e14;

    public enum ConditionKind : byte
    {
        Offset,
        SyncBegin,
        SyncEnd,
        Repeat,
        Event,
        AccessKey,
        Indefinite,
    }

    /// <summary>One entry of a begin or end list: what it waits for and the seconds added to that.</summary>
    public readonly record struct Condition(ConditionKind Kind, double Offset, string? Id, string? Name, int Iteration);

    /// <summary>SMIL Animation 3.6.7 clock values: <c>h:mm:ss.f</c>, <c>mm:ss.f</c> or a number with <c>h</c>, <c>min</c>, <c>s</c>, <c>ms</c> or no metric.</summary>
    public static bool TryClock(ReadOnlySpan<char> s, out double seconds)
    {
        seconds = 0;
        s = s.Trim();
        if (s.Length == 0 || s.Length > 64)
        {
            return false;
        }

        int colon = s.IndexOf(':');
        if (colon >= 0)
        {
            int second = s[(colon + 1)..].IndexOf(':');
            ReadOnlySpan<char> hours = default, minutes, rest;
            if (second >= 0)
            {
                hours = s[..colon];
                minutes = s.Slice(colon + 1, second);
                rest = s[(colon + second + 2)..];
                if (!Digits(hours))
                {
                    return false;
                }
            }
            else
            {
                minutes = s[..colon];
                rest = s[(colon + 1)..];
            }

            int dot = rest.IndexOf('.');
            ReadOnlySpan<char> whole = dot < 0 ? rest : rest[..dot];
            if (minutes.Length != 2 || !Digits(minutes) || whole.Length != 2 || !Digits(whole) || (dot >= 0 && !Digits(rest[(dot + 1)..])))
            {
                return false;
            }

            double m = Number(minutes), sec = Number(rest);
            if (m >= 60 || sec >= 60)
            {
                return false;
            }

            seconds = Math.Min(MaxSeconds, ((hours.IsEmpty ? 0 : Number(hours)) * 3600) + (m * 60) + sec);
            return true;
        }

        double scale = 1;
        if (s.EndsWith("ms", StringComparison.Ordinal))
        {
            scale = 0.001;
            s = s[..^2];
        }
        else if (s.EndsWith("min", StringComparison.Ordinal))
        {
            scale = 60;
            s = s[..^3];
        }
        else if (s.EndsWith("h", StringComparison.Ordinal))
        {
            scale = 3600;
            s = s[..^1];
        }
        else if (s.EndsWith("s", StringComparison.Ordinal))
        {
            s = s[..^1];
        }

        int point = s.IndexOf('.');
        if (point < 0 ? !Digits(s) : !Digits(s[..point]) || !Digits(s[(point + 1)..]))
        {
            return false;
        }

        seconds = Math.Min(MaxSeconds, Number(s) * scale);
        return true;
    }

    /// <summary>A clock value with an optional sign, as offsets are written; white space may follow the sign.</summary>
    public static bool TryOffset(ReadOnlySpan<char> s, out double seconds)
    {
        seconds = 0;
        s = s.Trim();
        double sign = 1;
        if (s.Length > 0 && s[0] is '+' or '-')
        {
            sign = s[0] == '-' ? -1 : 1;
            s = s[1..];
        }

        if (!TryClock(s, out double value))
        {
            return false;
        }

        seconds = sign * value;
        return true;
    }

    /// <summary>
    /// A begin or end list (SMIL Animation 3.2.4). An entry that does not parse makes the whole list invalid, which gives null.
    /// </summary>
    public static List<Condition>? Conditions(string text)
    {
        if (text.Length > MaxText)
        {
            return null;
        }

        var list = new List<Condition>();
        foreach (Range range in text.AsSpan().Split(';'))
        {
            ReadOnlySpan<char> part = text.AsSpan()[range].Trim();
            if (part.IsEmpty)
            {
                continue;
            }

            if (list.Count >= MaxConditions || !TryCondition(part, out Condition c))
            {
                return null;
            }

            list.Add(c);
        }

        return list;
    }

    private static bool TryCondition(ReadOnlySpan<char> s, out Condition condition)
    {
        condition = default;
        if (s.SequenceEqual("indefinite"))
        {
            condition = new Condition(ConditionKind.Indefinite, 0, null, null, 0);
            return true;
        }

        if (s[0] is '+' or '-' || char.IsAsciiDigit(s[0]))
        {
            if (!TryOffset(s, out double offset))
            {
                return false;
            }

            condition = new Condition(ConditionKind.Offset, offset, null, null, 0);
            return true;
        }

        if (s.StartsWith("wallclock(", StringComparison.Ordinal))
        {
            // There is no wall clock here: the entry never resolves.
            condition = new Condition(ConditionKind.Indefinite, 0, null, null, 0);
            return s[^1] == ')';
        }

        if (s.StartsWith("accessKey(", StringComparison.Ordinal))
        {
            int close = s.IndexOf(')');
            if (close == 10 && s.Length > 11 && s[11] == ')')
            {
                close = 11; // the key is a closing bracket
            }

            double keyOffset = 0;
            if (close < 11 || (close + 1 < s.Length && !TrySigned(s[(close + 1)..], out keyOffset)))
            {
                return false;
            }

            condition = new Condition(ConditionKind.AccessKey, keyOffset, null, s[10..close].ToString(), 0);
            return true;
        }

        // [id "."] name [offset]; a backslash keeps the dot, plus or minus after it as part of a name.
        var token = new System.Text.StringBuilder();
        string? id = null;
        int i = 0, depth = 0;
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                token.Append(s[++i]);
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }
            else if (depth == 0 && (c is '+' or '-' || char.IsWhiteSpace(c)))
            {
                break;
            }
            else if (depth == 0 && c == '.' && id is null)
            {
                id = token.ToString();
                token.Clear();
                continue;
            }

            token.Append(c);
        }

        double extra = 0;
        if (i < s.Length && !TrySigned(s[i..], out extra))
        {
            return false;
        }

        string name = token.ToString();
        if (name.Length == 0 || id is { Length: 0 })
        {
            return false;
        }

        if (id is not null && name is "begin" or "end")
        {
            condition = new Condition(name == "begin" ? ConditionKind.SyncBegin : ConditionKind.SyncEnd, extra, id, null, 0);
            return true;
        }

        if (name.StartsWith("repeat(", StringComparison.Ordinal))
        {
            if (name[^1] != ')' || !int.TryParse(name.AsSpan(7, name.Length - 8), NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n <= 0)
            {
                return false;
            }

            condition = new Condition(ConditionKind.Repeat, extra, id, null, n);
            return true;
        }

        condition = new Condition(ConditionKind.Event, extra, id, name, 0);
        return true;
    }

    private static bool TrySigned(ReadOnlySpan<char> s, out double seconds)
    {
        s = s.Trim();
        seconds = 0;
        return s.Length > 0 && s[0] is '+' or '-' && TryOffset(s, out seconds);
    }

    /// <summary>The semicolon list of <c>values</c>: entries trimmed, one trailing semicolon allowed; null when it is too long.</summary>
    public static List<string>? Values(string text)
    {
        if (text.Length > MaxText)
        {
            return null;
        }

        var list = new List<string>();
        foreach (Range range in text.AsSpan().Split(';'))
        {
            if (list.Count > MaxList)
            {
                return null;
            }

            list.Add(text.AsSpan()[range].Trim().ToString());
        }

        if (list.Count > 1 && list[^1].Length == 0)
        {
            list.RemoveAt(list.Count - 1);
        }

        return list.Count > MaxList ? null : list;
    }

    /// <summary>A semicolon list of numbers from 0 to 1 (<c>keyTimes</c>, <c>keyPoints</c>); null when an entry is not one.</summary>
    public static double[]? Fractions(string text)
    {
        if (Values(text) is not { Count: > 0 } parts)
        {
            return null;
        }

        var result = new double[parts.Count];
        for (int i = 0; i < result.Length; i++)
        {
            if (!TryNumber(parts[i], out result[i]) || result[i] is < 0 or > 1)
            {
                return null;
            }
        }

        return result;
    }

    /// <summary><c>keySplines</c>: semicolon-separated sets of four numbers from 0 to 1, separated by white space or commas.</summary>
    public static double[][]? Splines(string text)
    {
        if (Values(text) is not { Count: > 0 } parts)
        {
            return null;
        }

        var result = new double[parts.Count][];
        for (int i = 0; i < result.Length; i++)
        {
            string[] numbers = parts[i].Split([' ', ',', '\t', '\r', '\n', '\f'], 6, StringSplitOptions.RemoveEmptyEntries);
            if (numbers.Length != 4)
            {
                return null;
            }

            var set = new double[4];
            for (int k = 0; k < 4; k++)
            {
                if (!TryNumber(numbers[k], out set[k]) || set[k] is < 0 or > 1)
                {
                    return null;
                }
            }

            result[i] = set;
        }

        return result;
    }

    public static bool TryNumber(ReadOnlySpan<char> s, out double value) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static bool Digits(ReadOnlySpan<char> s) => !s.IsEmpty && !s.ContainsAnyExcept(AsciiDigits);

    private static double Number(ReadOnlySpan<char> s) => double.Parse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
}
