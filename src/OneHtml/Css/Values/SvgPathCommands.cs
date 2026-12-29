using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// The commands of an SVG path string (SVG 2 section 9), for the computed value of d and for interpolating two paths.
internal static class SvgPathCommands
{
    internal readonly record struct Command(char Letter, double[] Arguments);

    private static int ArgumentCount(char upper) => upper switch
    {
        'M' or 'L' or 'T' => 2,
        'H' or 'V' => 1,
        'C' => 6,
        'S' or 'Q' => 4,
        'A' => 7,
        _ => 0,
    };

    internal static List<Command> Absolute(string data) => Read(data, absolute: true);

    /// <summary>The path as CSS writes its computed value: every command absolute, its letter kept, one space between the parts.</summary>
    public static string Canonical(string data)
    {
        var sb = new StringBuilder(data.Length + 8);
        foreach (Command command in Absolute(data))
        {
            sb.Append(sb.Length == 0 ? string.Empty : " ").Append(command.Letter);
            foreach (double value in command.Arguments)
            {
                // Six significant digits, as browsers write path data: sums of relative commands would show their rounding error.
                double rounded = double.IsFinite(value) ? double.Parse(value.ToString("G6", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) : 0;
                sb.Append(' ').Append(CssUnits.FormatNumber(rounded + 0.0));
            }
        }

        return sb.ToString();
    }

    // With absolute false a relative command keeps its lower-case letter and its own numbers.
    internal static List<Command> Read(string data, bool absolute)
    {
        var commands = new List<Command>();
        int i = 0;
        char letter = '\0';
        double x = 0, y = 0, startX = 0, startY = 0;
        while (true)
        {
            SkipSeparators(data, ref i);
            if (i >= data.Length)
            {
                return commands;
            }

            if (char.IsAsciiLetter(data[i]))
            {
                letter = data[i++];
            }
            else if (letter is 'M' or 'm')
            {
                letter = letter == 'M' ? 'L' : 'l'; // further pairs after a moveto are linetos
            }

            char upper = char.ToUpperInvariant(letter);
            int n = ArgumentCount(upper);
            if (n == 0)
            {
                if (upper != 'Z')
                {
                    return commands;
                }

                commands.Add(new Command('Z', []));
                (x, y) = (startX, startY);
                letter = '\0';
                continue;
            }

            var args = new double[n];
            for (int k = 0; k < n; k++)
            {
                SkipSeparators(data, ref i);
                if (!(upper == 'A' && k is 3 or 4 ? TryFlag(data, ref i, out args[k]) : TryNumber(data, ref i, out args[k])))
                {
                    return commands;
                }
            }

            double[]? written = !absolute && commands.Count > 0 && char.IsAsciiLetterLower(letter) ? [.. args] : null;
            if (char.IsAsciiLetterLower(letter))
            {
                switch (upper)
                {
                    case 'H':
                        args[0] += x;
                        break;
                    case 'V':
                        args[0] += y;
                        break;
                    case 'A':
                        args[5] += x;
                        args[6] += y;
                        break;
                    default:
                        for (int k = 0; k + 1 < n; k += 2)
                        {
                            args[k] += x;
                            args[k + 1] += y;
                        }

                        break;
                }
            }

            switch (upper)
            {
                case 'H':
                    x = args[0];
                    break;
                case 'V':
                    y = args[0];
                    break;
                default:
                    (x, y) = (args[n - 2], args[n - 1]);
                    break;
            }

            if (upper == 'M')
            {
                (startX, startY) = (x, y);
            }

            commands.Add(written is null ? new Command(upper, args) : new Command(char.ToLowerInvariant(upper), written));
        }
    }

    private static void SkipSeparators(string data, ref int i)
    {
        while (i < data.Length && (data[i] == ',' || char.IsWhiteSpace(data[i])))
        {
            i++;
        }
    }

    private static bool TryFlag(string data, ref int i, out double value)
    {
        value = 0;
        if (i >= data.Length || data[i] is not ('0' or '1'))
        {
            return false;
        }

        value = data[i++] - '0';
        return true;
    }

    private static bool TryNumber(string data, ref int i, out double value)
    {
        int start = i;
        if (i < data.Length && data[i] is '+' or '-')
        {
            i++;
        }

        while (i < data.Length && char.IsAsciiDigit(data[i]))
        {
            i++;
        }

        if (i < data.Length && data[i] == '.')
        {
            i++;
            while (i < data.Length && char.IsAsciiDigit(data[i]))
            {
                i++;
            }
        }

        if (i + 1 < data.Length && data[i] is 'e' or 'E' && (char.IsAsciiDigit(data[i + 1]) || (data[i + 1] is '+' or '-' && i + 2 < data.Length && char.IsAsciiDigit(data[i + 2]))))
        {
            i += 2;
            while (i < data.Length && char.IsAsciiDigit(data[i]))
            {
                i++;
            }
        }

        return double.TryParse(data.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
