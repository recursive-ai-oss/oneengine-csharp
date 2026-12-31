using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// Basic shapes and paths (CSS Shapes 1 and 2, "serialization of basic shapes"), and positions.
internal static partial class CanonicalValueText
{
    private static Item Zero(Item item) => item.Kind == CssTokenKind.Number && item.Text == "0" ? new Item("0px", CssTokenKind.Dimension, "") : item;

    private static List<Item> ShapeItems(TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, property, depth + 1, ref changed);
        for (int i = 0; i < items.Count; i++)
        {
            items[i] = Zero(items[i]);
        }

        return items;
    }

    private static string? Polygon(TokenRange inner, string property, int depth)
    {
        List<List<Item>> layers = Layers(ShapeItems(inner, property, depth));
        int first = 0;
        var head = new List<Item>();
        if (layers[0].Count > 0 && layers[0][0].Word is "nonzero" or "evenodd" or "round")
        {
            first = 1;
            for (int i = 0; i < layers[0].Count; i++)
            {
                Item item = layers[0][i];
                if (item.Word == "nonzero")
                {
                    continue;
                }

                if (item.Word == "round" && i + 1 < layers[0].Count && layers[0][i + 1].Text is "0px")
                {
                    i++;
                    continue;
                }

                head.Add(item);
            }
        }

        var sb = new StringBuilder("polygon(");
        sb.Append(Join(head));
        for (int i = first; i < layers.Count; i++)
        {
            sb.Append(sb.Length > "polygon(".Length ? ", " : "").Append(Join(layers[i]));
        }

        return sb.Append(')').ToString();
    }

    private static string? Ellipse(string name, TokenRange inner, string property, int depth)
    {
        List<Item> items = ShapeItems(inner, property, depth);
        int at = items.FindIndex(x => x.Word == "at");
        List<Item> radii = items.GetRange(0, at < 0 ? items.Count : at);
        if (radii.TrueForAll(x => x.Word == "closest-side"))
        {
            radii.Clear();
        }

        string text = Join(radii);
        if (at >= 0)
        {
            List<Item> position = items.GetRange(at + 1, items.Count - at - 1);
            if (Position(position) is not { } p)
            {
                return null;
            }

            text += (text.Length > 0 ? " at " : "at ") + p;
        }

        return name + "(" + text + ")";
    }

    /// <summary>A position with the horizontal part first and both parts written (CSS Values 4 section 9).</summary>
    private static string? Position(List<Item> p)
    {
        static bool Horizontal(Item x) => x.Word is "left" or "right" or "x-start" or "x-end";
        static bool Vertical(Item x) => x.Word is "top" or "bottom" or "y-start" or "y-end";
        static bool Keyword(Item x) => Horizontal(x) || Vertical(x) || x.Word == "center";
        static string Word(Item x) => x.Kind == CssTokenKind.Ident ? x.Word : x.Kind == CssTokenKind.Number && x.Text == "0" ? "0px" : x.Text;
        foreach (Item x in p)
        {
            if (x.Kind == CssTokenKind.Ident && !Keyword(x))
            {
                return null;
            }
        }

        switch (p.Count)
        {
            case 1:
                return Vertical(p[0]) ? "center " + Word(p[0]) : Word(p[0]) + " center";
            case 2:
                return Vertical(p[0]) || Horizontal(p[1]) ? Word(p[1]) + " " + Word(p[0]) : Word(p[0]) + " " + Word(p[1]);
            case 3 or 4:
            {
                var parts = new List<string>();
                for (int i = 0; i < p.Count; i++)
                {
                    string part = Word(p[i]);
                    if (i + 1 < p.Count && !Keyword(p[i + 1]))
                    {
                        part += " " + Word(p[++i]);
                    }

                    parts.Add(part);
                }

                if (parts.Count != 2)
                {
                    return null;
                }

                bool swap = parts[0].StartsWith("top", StringComparison.Ordinal) || parts[0].StartsWith("bottom", StringComparison.Ordinal)
                    || parts[1].StartsWith("left", StringComparison.Ordinal) || parts[1].StartsWith("right", StringComparison.Ordinal);
                return swap ? parts[1] + " " + parts[0] : parts[0] + " " + parts[1];
            }

            default:
                return null;
        }
    }

    // CSS Shapes 1 section 8: offsets and radii are written as short as margin and border-radius are. Only inset() takes its offsets so.
    private static string? Rectangle(string name, TokenRange inner, string property, int depth)
    {
        List<Item> items = ShapeItems(inner, property, depth);
        int round = items.FindIndex(x => x.Word == "round");
        int end = round < 0 ? items.Count : round;
        string offsets = (name == "inset" ? Sides(items, 0, end) : null) ?? Join(items.GetRange(0, end));
        if (round < 0)
        {
            return name + "(" + offsets + ")";
        }

        List<Item> radii = items.GetRange(round + 1, items.Count - round - 1);
        string text = BorderRadius(radii) ?? Join(radii);
        return name + "(" + offsets + (text == "0px" ? "" : " round " + text) + ")";
    }

    private static string? Shape(TokenRange inner, string property, int depth)
    {
        List<List<Item>> layers = Layers(ShapeItems(inner, property, depth));
        var sb = new StringBuilder("shape(");
        for (int i = 0; i < layers.Count; i++)
        {
            List<Item> c = layers[i];
            // Keywords are written in lower case (CSSOM §6.7.2).
            for (int k = 0; k < c.Count; k++)
            {
                if (c[k].Kind == CssTokenKind.Ident)
                {
                    c[k] = c[k] with { Text = c[k].Text.AsciiLower() };
                }
            }

            if (i == 0 && c.Count > 1 && c[0].Word == "nonzero")
            {
                c = c.GetRange(1, c.Count - 1);
            }

            if (c.Count > 0 && c[0].Word == "arc")
            {
                c = Arc(c);
            }

            if (c.Count > 0 && c[0].Word is not ("hline" or "vline"))
            {
                c = ShapePositions(c);
            }

            sb.Append(i == 0 ? "" : ", ").Append(Join(c));
        }

        return sb.Append(')').ToString();
    }

    // The positions of a command (after `from`, `to`, `with` and `/`) written with keywords are put in their canonical order.
    private static List<Item> ShapePositions(List<Item> command)
    {
        static bool Delimiter(Item x) => x.IsSlash || x.Word is "from" or "to" or "by" or "with" or "of" or "cw" or "ccw" or "large" or "small" or "rotate";
        var result = new List<Item>(command.Count);
        int i = 0;
        while (i < command.Count)
        {
            Item x = command[i++];
            result.Add(x);
            if (!x.IsSlash && x.Word is not ("from" or "to" or "with"))
            {
                continue;
            }

            int end = i;
            bool keyword = false;
            while (end < command.Count && !Delimiter(command[end]))
            {
                keyword |= command[end].Word is "left" or "right" or "top" or "bottom" or "center";
                end++;
            }

            if (keyword && Position(command.GetRange(i, end - i)) is { } position)
            {
                result.Add(new Item(position, CssTokenKind.Ident, ""));
                i = end;
            }
        }

        return result;
    }

    // An arc's options follow the radius as sweep, size and rotation; the defaults (ccw, small, no rotation) are left out.
    private static List<Item> Arc(List<Item> command)
    {
        var head = new List<Item>();
        Item? sweep = null, size = null, angle = null;
        for (int i = 0; i < command.Count; i++)
        {
            Item x = command[i];
            if (x.Word is "cw" or "ccw")
            {
                sweep = x.Word == "cw" ? x : null;
            }
            else if (x.Word is "large" or "small")
            {
                size = x.Word == "large" ? x : null;
            }
            else if (x.Word == "rotate" && i + 1 < command.Count)
            {
                angle = command[++i].Text is "0deg" ? null : command[i];
            }
            else
            {
                head.Add(x);
            }
        }

        if (sweep is { } s)
        {
            head.Add(s);
        }

        if (size is { } z)
        {
            head.Add(z);
        }

        if (angle is { } a)
        {
            head.Add(new Item("rotate " + a.Text, CssTokenKind.Ident, "rotate"));
        }

        return head;
    }

    // path(): the fill rule nonzero is the default, and the data is written one command at a time, the parts separated by single spaces.
    private static string? Path(TokenRange inner, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, "", depth + 1, ref changed);
        if (items.Count == 0 || items[^1].Kind != CssTokenKind.QuotedString)
        {
            return null;
        }

        if (PathData(items[^1].Word) is not { } path)
        {
            return null;
        }

        bool evenOdd = items.Count == 3 && items[0].Word == "evenodd";
        return "path(" + (evenOdd ? "evenodd, " : "") + "\"" + path + "\")";
    }

    private static string? PathData(string data)
    {
        var sb = new StringBuilder();
        int i = 0;
        char command = '\0';
        void Skip()
        {
            while (i < data.Length && (data[i] is ' ' or '\t' or '\r' or '\n' or '\f' or ','))
            {
                i++;
            }
        }

        bool Number(bool flag, out double value)
        {
            Skip();
            int start = i;
            value = 0;
            if (flag)
            {
                if (i < data.Length && data[i] is '0' or '1')
                {
                    value = data[i++] - '0';
                    return true;
                }

                return false;
            }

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

            if (i + 1 < data.Length && data[i] is 'e' or 'E' && (char.IsAsciiDigit(data[i + 1]) || data[i + 1] is '+' or '-'))
            {
                i += 2;
                while (i < data.Length && char.IsAsciiDigit(data[i]))
                {
                    i++;
                }
            }

            return double.TryParse(data.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
        }

        Span<double> values = stackalloc double[7];
        while (true)
        {
            Skip();
            if (i >= data.Length)
            {
                break;
            }

            if (char.IsAsciiLetter(data[i]))
            {
                command = data[i++];
            }
            else if (command is '\0' or 'z' or 'Z')
            {
                return null;
            }

            int count = char.ToUpperInvariant(command) switch { 'M' or 'L' or 'T' => 2, 'H' or 'V' => 1, 'C' => 6, 'S' or 'Q' => 4, 'A' => 7, 'Z' => 0, _ => -1 };
            if (count < 0 || (sb.Length == 0 && command is not ('M' or 'm')))
            {
                return null;
            }

            for (int k = 0; k < count; k++)
            {
                if (!Number(char.ToUpperInvariant(command) == 'A' && k is 3 or 4, out values[k]))
                {
                    return sb.Length == 0 ? null : sb.ToString();
                }
            }

            sb.Append(sb.Length == 0 ? "" : " ").Append(command is 'z' ? 'Z' : command);
            for (int k = 0; k < count; k++)
            {
                sb.Append(' ').Append(CssUnits.FormatNumber(values[k]));
            }

            // Further coordinate pairs after a move are lines.
            command = command == 'M' ? 'L' : command == 'm' ? 'l' : command;
        }

        return sb.Length == 0 ? null : sb.ToString();
    }
}
