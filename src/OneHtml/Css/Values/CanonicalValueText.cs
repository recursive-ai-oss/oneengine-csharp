using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The canonical text of a specified value (CSSOM section 6.7.2): components in the order of the property's grammar, omitted defaults left
/// out ("the shortest form"), and functions (colours, basic shapes, paths, image sets) in the form their specification writes them.
/// </summary>
internal static partial class CanonicalValueText
{
    private const int MaxDepth = 32;

    /// <summary>One top-level component: its text (functions already canonical), its kind and, for an identifier or function, its ASCII lower-case name.</summary>
    private readonly record struct Item(string Text, CssTokenKind Kind, string Word)
    {
        public bool IsComma => Kind == CssTokenKind.Comma;

        public bool IsSlash => Kind == CssTokenKind.Delim && Text == "/";

        public bool IsFunction(string name) => Kind == CssTokenKind.Function && Word == name;

        public bool IsNumber => Kind == CssTokenKind.Number;

        /// <summary>A length, percentage, angle or time, or a math function standing for one.</summary>
        public bool IsDimension => Kind is CssTokenKind.Dimension or CssTokenKind.Percentage
            || (Kind == CssTokenKind.Function && CalcParser.IsMathFunctionName(Word));
    }

    /// <summary>The value rewritten for <paramref name="property"/>; the text itself when no rule applies.</summary>
    public static string Apply(string property, string text)
    {
        CssTree tree = CssTree.ParseComponentValueList(text);
        TokenRange r = TokenRange.Of(tree.Values).Trim();
        if (r.IsEmpty)
        {
            return text;
        }

        // A value with a substitution function is kept as written: what it stands for is not known yet.
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) == CssTokenKind.Function)
            {
                string name = r.IdentOfFunction(i);
                if (name is "var" or "env" or "attr" or "if" or "inherit" || name.StartsWith("--", StringComparison.Ordinal))
                {
                    return text;
                }
            }
        }

        // A CSS-wide keyword is the whole value of any property.
        if (r.Next(r.From) == r.To && r.Kind(r.From) == CssTokenKind.Ident
            && r.IdentString(r.From).AsciiLower() is "initial" or "inherit" or "unset" or "revert" or "revert-layer" or "revert-rule")
        {
            return text;
        }

        bool changed = false;
        List<Item> items = Items(r, property, 0, ref changed);
        string? result = Property(property, items);
        return result ?? (changed ? Join(items) : text);
    }

    private static string IdentOfFunction(this TokenRange r, int i)
    {
        ReadOnlySpan<char> n = r.Name(i, out string? decoded);
        return (decoded ?? n.ToString()).AsciiLower();
    }

    private static List<Item> Items(TokenRange r, string property, int depth, ref bool changed)
    {
        var list = new List<Item>();
        int i = r.From;
        while (i < r.To)
        {
            CssTokenKind kind = r.Kind(i);
            int next = r.Next(i);
            if (kind == CssTokenKind.Whitespace)
            {
                i = next;
                continue;
            }

            string raw = r.Sub(i, next).RawText();
            string word = string.Empty;
            if (kind == CssTokenKind.QuotedString)
            {
                // The word of a string is its value.
                word = r.StringValue(i);
                raw = CssSerializer.SerializeString(word);
            }
            else if (kind == CssTokenKind.Ident)
            {
                word = r.IdentString(i).AsciiLower();
            }
            else if (kind == CssTokenKind.Number && raw.AsSpan().ContainsAny('e', 'E'))
            {
                // CSSOM section 6.7.2: a number is written in decimal, however it was written.
                raw = CssUnits.FormatNumber(r.Number(i));
                changed = true;
            }
            else if (kind == CssTokenKind.Function)
            {
                word = r.IdentOfFunction(i);
                if (depth < MaxDepth && Function(word, r, i, property, depth) is { } rewritten)
                {
                    changed |= !string.Equals(rewritten, raw, StringComparison.Ordinal);
                    raw = rewritten;
                    int paren = raw.IndexOf('(', StringComparison.Ordinal);
                    word = paren > 0 ? raw[..paren].AsciiLower() : word;
                }
            }

            list.Add(new Item(raw, kind, word));
            i = next;
        }

        return list;
    }

    private static string Join(List<Item> items) => Join(items, 0, items.Count);

    private static string Join(List<Item> items, int from, int to)
    {
        var sb = new StringBuilder();
        for (int i = from; i < to; i++)
        {
            if (sb.Length > 0 && !items[i].IsComma)
            {
                sb.Append(' ');
            }

            sb.Append(items[i].Text);
        }

        return sb.ToString();
    }

    private static List<List<Item>> Layers(List<Item> items)
    {
        var layers = new List<List<Item>>();
        var current = new List<Item>();
        foreach (Item item in items)
        {
            if (item.IsComma)
            {
                layers.Add(current);
                current = new List<Item>();
            }
            else
            {
                current.Add(item);
            }
        }

        layers.Add(current);
        return layers;
    }

    private static string? PerLayer(List<Item> items, Func<List<Item>, string?> rule)
    {
        List<List<Item>> layers = Layers(items);
        var sb = new StringBuilder();
        foreach (List<Item> layer in layers)
        {
            if (rule(layer) is not { } text)
            {
                return null;
            }

            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            sb.Append(text);
        }

        return sb.ToString();
    }

    // ---- functions ----

    private static string? Function(string name, TokenRange r, int i, string property, int depth)
    {
        if (r.Close(i) >= r.To)
        {
            return null;
        }

        TokenRange inner = r.Inner(i);
        switch (name)
        {
            case "rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color" or "alpha":
                // Only the value's own colour: inside a mix the written space says which components are powerless.
                return depth == 0 ? Color(r, i) : null;
            case "scale" or "scale3d" or "scalex" or "scaley" or "scalez":
                return ScaleFunction(name, inner, property, depth);
            case "blur" or "hue-rotate" or "drop-shadow" or "grayscale" or "invert" or "opacity" or "sepia" when property is "filter" or "backdrop-filter":
                return FilterFunctionText(name, inner, property, depth);
            case "ray":
                return Ray(inner, property, depth);
            case "superellipse":
                // CSS Syntax 3: whitespace beside the parentheses of a function is not part of its argument.
                return "superellipse(" + inner.RawText().Trim() + ")";
            case "symbols":
                return Symbols(inner, property, depth);
            case "counter" or "counters":
                return Counter(name, inner, property, depth);
            case "repeat":
            {
                bool changed = false;
                List<Item> items = Items(inner, property, depth + 1, ref changed);
                int comma = items.FindIndex(x => x.IsComma);
                if (comma < 0 || !property.StartsWith("grid", StringComparison.Ordinal))
                {
                    return null;
                }

                List<Item> tracks = items.GetRange(comma + 1, items.Count - comma - 1);
                LineNames(tracks);
                return "repeat(" + Join(items, 0, comma) + ", " + Join(tracks) + ")";
            }

            case "path":
                return Path(inner, depth);
            case "polygon":
                return Polygon(inner, property, depth);
            case "circle" or "ellipse":
                return Ellipse(name, inner, property, depth);
            case "inset" or "xywh" or "rect":
                return Rectangle(name, inner, property, depth);
            case "shape":
                return Shape(inner, property, depth);
            case "image-set" or "-webkit-image-set":
                return ImageSet(inner, property, depth);
            case "steps":
                return Steps(inner, depth);
            case "linear":
                return Linear(inner, depth);
            case "palette-mix":
                return Mix(name, inner, property, depth);
            case "color-mix" or "light-dark" or "cross-fade" or "-webkit-cross-fade" or "linear-gradient" or "radial-gradient" or "conic-gradient"
                or "repeating-linear-gradient" or "repeating-radial-gradient" or "repeating-conic-gradient":
            {
                bool changed = false;
                List<Item> items = Items(inner, property, depth + 1, ref changed);
                if (name.EndsWith("radial-gradient", StringComparison.Ordinal) || name.EndsWith("conic-gradient", StringComparison.Ordinal))
                {
                    changed |= GradientPosition(items);
                }

                if (name == "color-mix")
                {
                    // Written again item by item, so that the spacing is the serialized one.
                    ColorMix(items);
                    changed = true;
                }

                if (name.EndsWith("-gradient", StringComparison.Ordinal))
                {
                    changed |= Gradient(name, items);
                }

                return changed ? name + "(" + Join(items) + ")" : null;
            }

            default:
                return null;
        }
    }

    // CSS Images 4 section 3 and CSSOM: the arguments of a gradient in their shortest form. Defaults are left out, the interpolation
    // method follows the shape, and legacy colours are written as rgb(). The prefixed gradients have their own grammar and are left alone.
    private static bool Gradient(string name, List<Item> items)
    {
        if (name.StartsWith('-'))
        {
            return false;
        }

        bool changed = false;
        List<List<Item>> layers = Layers(items);
        bool config = layers[0].Count > 0 && IsGradientConfig(layers[0][0]);
        bool legacy = true;
        for (int l = config ? 1 : 0; l < layers.Count; l++)
        {
            for (int k = 0; k < layers[l].Count; k++)
            {
                Item item = layers[l][k];
                if (item.Kind == CssTokenKind.Function && item.Word is "lab" or "lch" or "oklab" or "oklch" or "color" or "color-mix")
                {
                    legacy = false;
                }
                else if ((item.Kind == CssTokenKind.Hash || item.Word is "rgb" or "rgba" or "hsl" or "hsla" or "hwb")
                    && !item.Text.Contains("var(", StringComparison.OrdinalIgnoreCase) && !item.Text.Contains("calc(", StringComparison.OrdinalIgnoreCase)
                    && !item.Text.Contains("from ", StringComparison.OrdinalIgnoreCase) && CssColor.TryParse(item.Text, out CssColor color)
                    && color.ToCss() is { } text && text != item.Text)
                {
                    layers[l][k] = new Item(text, CssTokenKind.Function, "rgb");
                    changed = true;
                }
            }
        }

        if (config)
        {
            string before = Join(layers[0]);
            List<Item> head = GradientHead(name, layers[0], legacy);
            changed |= Join(head) != before;
            layers[0] = head;
            if (head.Count == 0)
            {
                layers.RemoveAt(0);
            }
        }

        if (changed)
        {
            items.Clear();
            for (int l = 0; l < layers.Count; l++)
            {
                if (l > 0)
                {
                    items.Add(new Item(",", CssTokenKind.Comma, ""));
                }

                items.AddRange(layers[l]);
            }
        }

        return changed;
    }

    private static bool IsGradientConfig(Item first) =>
        first.Kind is CssTokenKind.Dimension or CssTokenKind.Percentage or CssTokenKind.Number
        || first.Word is "to" or "at" or "from" or "in" or "circle" or "ellipse" or "closest-side" or "closest-corner" or "farthest-side" or "farthest-corner" or "calc" or "min" or "max" or "clamp";

    private static List<Item> GradientHead(string name, List<Item> items, bool legacy)
    {
        var head = new List<Item>(items);
        var method = new List<Item>();
        int at = head.FindIndex(x => x.Word == "in");
        if (at >= 0 && at + 1 < head.Count)
        {
            int length = at + 3 < head.Count && head[at + 3].Word == "hue" ? 4 : 2;
            string space = head[at + 1].Word == "xyz" ? "xyz-d65" : head[at + 1].Word;
            string? hue = length == 4 && head[at + 2].Word != "shorter" ? head[at + 2].Word : null;
            head.RemoveRange(at, length);
            if (hue is not null || space != (legacy ? "srgb" : "oklab"))
            {
                method.Add(new Item("in", CssTokenKind.Ident, "in"));
                method.Add(new Item(space, CssTokenKind.Ident, space));
                if (hue is not null)
                {
                    method.Add(new Item(hue, CssTokenKind.Ident, hue));
                    method.Add(new Item("hue", CssTokenKind.Ident, "hue"));
                }
            }
        }

        if (name.EndsWith("linear-gradient", StringComparison.Ordinal))
        {
            if (head.Count == 2 && head[0].Word == "to" && head[1].Word == "bottom")
            {
                head.Clear();
            }
        }
        else
        {
            int position = head.FindIndex(x => x.Word == "at");
            if (position >= 0 && Join(head, position + 1, head.Count) is "center" or "center center" or "50% 50%")
            {
                head.RemoveRange(position, head.Count - position);
            }

            if (name.EndsWith("radial-gradient", StringComparison.Ordinal))
            {
                // ellipse and farthest-corner are the defaults, and a single length already says circle.
                head.RemoveAll(x => x.Word is "ellipse" or "farthest-corner");
                // Only what stands before the position is a size.
                int size = head.FindIndex(x => x.Word == "at");
                if (head.FindIndex(0, size < 0 ? head.Count : size, x => x.Kind is CssTokenKind.Dimension or CssTokenKind.Function) >= 0
                    && head.FindIndex(x => x.Word == "circle") is >= 0 and int circle)
                {
                    head.RemoveAt(circle);
                }
            }
        }

        head.AddRange(method);
        return head;
    }

    // CSS Color 5 section 3, as web-platform-tests has the specified value: each colour before its percentage, legacy colours as rgb(),
    // equal halves left out and, where only one percentage was written, both.
    private static bool ColorMix(List<Item> items)
    {
        List<List<Item>> parts = Layers(items);
        // The interpolation method may be left out.
        int colorsAt = parts[0].Count > 0 && parts[0][0].Word == "in" ? 1 : 0;
        int count = parts.Count - colorsAt;
        for (int c = colorsAt; c < parts.Count; c++)
        {
            if (parts[c].Count is < 1 or > 2)
            {
                return false;
            }
        }

        if (count < 1)
        {
            return false;
        }

        string before = Join(items);
        // "shorter hue" is what a polar space does anyway.
        int shorter = parts[0].FindIndex(x => x.Word == "shorter");
        if (shorter >= 0 && shorter + 1 < parts[0].Count && parts[0][shorter + 1].Word == "hue")
        {
            items.RemoveRange(shorter, 2);
            parts = Layers(items);
        }

        var colors = new Item[count];
        var written = new string?[count];
        var percentages = new double?[count];
        bool plain = true;
        for (int c = 0; c < count; c++)
        {
            List<Item> part = parts[parts.Count - count + c];
            int at = part.FindIndex(x => x.Kind == CssTokenKind.Percentage || (x.Kind == CssTokenKind.Function && x.Word is "calc" or "min" or "max" or "clamp"));
            if (part.Count == 2 && at < 0)
            {
                return false;
            }

            if (at >= 0 && part.Count == 2)
            {
                written[c] = part[at].Text;
                if (part[at].Kind == CssTokenKind.Percentage
                    && double.TryParse(part[at].Text.AsSpan(0, part[at].Text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double p))
                {
                    percentages[c] = p;
                }
                else
                {
                    plain = false;
                }

                colors[c] = part[1 - at];
            }
            else
            {
                colors[c] = part[0];
            }

            if (Legacy(colors[c]) is { } rgb)
            {
                colors[c] = new Item(rgb, CssTokenKind.Function, "rgb");
            }
        }

        if (plain && count == 2 && (written[0] is not null || written[1] is not null))
        {
            double first = percentages[0] ?? (100 - percentages[1]!.Value), second = percentages[1] ?? (100 - percentages[0]!.Value);
            bool halves = first == 50 && second == 50;
            for (int c = 0; c < 2; c++)
            {
                double p = c == 0 ? first : second;
                written[c] = halves || p < 0 ? null : written[c] ?? p.ToString("0.######", CultureInfo.InvariantCulture) + "%";
            }
        }

        if (colorsAt == 1 && parts[0].Count >= 2 && parts[0][1].Word == "xyz")
        {
            int xyz = items.FindIndex(x => x.Word == "xyz");
            items[xyz] = new Item("xyz-d65", CssTokenKind.Ident, "xyz-d65");
        }

        // oklab is what a mix without a method uses.
        if (colorsAt == 1 && parts[0].Count == 2 && parts[0][1].Word == "oklab")
        {
            colorsAt = 0;
        }

        items.RemoveRange(colorsAt * parts[0].Count, items.Count - (colorsAt * parts[0].Count));
        for (int c = 0; c < count; c++)
        {
            if (items.Count > 0)
            {
                items.Add(new Item(",", CssTokenKind.Comma, string.Empty));
            }

            items.Add(colors[c]);
            if (written[c] is { } percentage)
            {
                items.Add(new Item(percentage, CssTokenKind.Percentage, string.Empty));
            }
        }

        return Join(items) != before;
    }

    // The specified form (CSS Color 4 section 15) of a hex colour or a colour function whose arguments are all constants; null for
    // anything else.
    private static string? Legacy(Item item) =>
        (item.Kind == CssTokenKind.Hash || item.Word is "rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color")
        && !item.Text.Contains("var(", StringComparison.OrdinalIgnoreCase) && !item.Text.Contains("calc(", StringComparison.OrdinalIgnoreCase)
        && !item.Text.Contains("from ", StringComparison.OrdinalIgnoreCase) && CssColor.TryParse(item.Text, out CssColor color) ? ReadBack(color, item.Text) : null;

    // The serialized form of a colour that is read again to compute a mix or a relative colour: null where reading it back would lose a
    // "none" (rgb() has no hue to leave out) or round a channel.
    private static string? ReadBack(in CssColor color, string source)
    {
        string text = color.ToCss();
        if (!CssColor.TryParse(text, out CssColor read) || read.MissingMask != color.MissingMask)
        {
            return null;
        }

        (double r, double g, double b, double a) = color.ToSrgb();
        (double r2, double g2, double b2, double a2) = read.ToSrgb();
        // CSS Color 4 section 15.2: a legacy color is written with 8 bits a channel, so half a step of rounding is its specified value.
        // A gray keeps what was written: rgb() would forget the hue hsl() or hwb() gave it.
        if (r == g && g == b && text.StartsWith("rgb", StringComparison.Ordinal) && (source.StartsWith("hsl", StringComparison.OrdinalIgnoreCase) || source.StartsWith("hwb", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        const double Step = 0.51 / 255;
        return Math.Abs(r - r2) < Step && Math.Abs(g - g2) < Step && Math.Abs(b - b2) < Step && Math.Abs(a - a2) < Step ? text : null;
    }

    // CSS Color 5 section 4: a relative colour keeps what was written, under the function's current name, but an origin that is a colour of
    // constants takes its specified form, and "xyz" is written as the space it stands for.
    private static string? Relative(TokenRange r, int i, string name)
    {
        TokenRange inner = r.Inner(i);
        int at = inner.SkipWs(inner.Next(inner.SkipWs(inner.From)));
        if (at >= inner.To || inner.Kind(at) is not (CssTokenKind.Hash or CssTokenKind.Function or CssTokenKind.Ident))
        {
            return null;
        }

        string all = r.Sub(i, r.Next(i)).RawText();
        string origin = inner.Sub(at, inner.Next(at)).RawText();
        string word = inner.Kind(at) == CssTokenKind.Function ? inner.IdentOfFunction(at).AsciiLower() : string.Empty;
        // Keywords are written in lower case.
        string form = (inner.Kind(at) == CssTokenKind.Ident ? origin.AsciiLower() : Legacy(new Item(origin, inner.Kind(at), word))) ?? origin;
        int where = all.IndexOf(origin, StringComparison.Ordinal);
        if (where < 0)
        {
            return null;
        }

        string rest = all[(where + origin.Length)..];
        int space = inner.SkipWs(inner.Next(at));
        if (name == "color" && space < inner.To && inner.IsIdent(space, "xyz"))
        {
            int xyz = rest.IndexOf("xyz", StringComparison.OrdinalIgnoreCase);
            rest = xyz < 0 ? rest : string.Concat(rest.AsSpan(0, xyz), "xyz-d65", rest.AsSpan(xyz + 3));
        }

        string head = name switch { "rgba" => "rgb", "hsla" => "hsl", _ => name };
        string text = string.Concat(head + all[all.IndexOf('(', StringComparison.Ordinal)..where], form, rest);
        return text == all ? null : text;
    }

    // A colour with math in its arguments. rgb(), hsl() and hwb() whose calculations are constants are written as the colour they come to;
    // otherwise (CSS Color 4 section 15) the modern syntax, the calculations kept in their serialized form and the other arguments as numbers
    // within their ranges.
    private static string? Calculated(TokenRange r, int i, string name)
    {
        TokenRange inner = r.Inner(i);
        bool legacy = name is "rgb" or "rgba" or "hsl" or "hsla" or "hwb";
        var arguments = new List<int>(6);
        bool constant = true;
        for (int k = inner.SkipWs(inner.From); k < inner.To; k = inner.SkipWs(inner.Next(k)))
        {
            if (inner.Kind(k) == CssTokenKind.Function)
            {
                if (!CalcParser.IsMathFunctionName(inner.Name(k, out _)) || !CalcParser.TryParse(inner, k, null, out CalcParser.Result result))
                {
                    return null;
                }

                constant &= result.IsConstant;
            }

            if (inner.Kind(k) != CssTokenKind.Comma && !inner.IsDelim(k, '/'))
            {
                if (arguments.Count == 5)
                {
                    return null;
                }

                arguments.Add(k);
            }
        }

        if (!CssColor.TryParse(r.Sub(i, r.Next(i)).ToList(), out CssColor color))
        {
            return null;
        }

        if (legacy && constant)
        {
            return color.ToCss();
        }

        int first = name == "color" ? 1 : 0;
        if (arguments.Count - first is not (3 or 4))
        {
            return null;
        }

        var sb = new StringBuilder(name switch { "rgba" => "rgb", "hsla" => "hsl", _ => name }).Append('(');
        if (first == 1)
        {
            string space = inner.IdentString(arguments[0]).AsciiLower();
            sb.Append(space == "xyz" ? "xyz-d65" : space).Append(' ');
        }

        for (int k = first; k < arguments.Count; k++)
        {
            int c = k - first;
            // What 100% is, and the range a constant is held to, of each channel and of alpha.
            (double percent, double min, double max) = c == 3 ? (1, 0, 1) : name switch
            {
                "rgb" or "rgba" => (255, 0, 255),
                "hsl" or "hsla" or "hwb" => (100, c == 0 ? double.MinValue : 0, double.MaxValue),
                "lab" => c == 0 ? (100, 0, 100) : (125, double.MinValue, double.MaxValue),
                "lch" => c == 0 ? (100, 0, 100) : (150, c == 1 ? 0 : double.MinValue, double.MaxValue),
                "oklab" => c == 0 ? (1, 0, 1) : (0.4, double.MinValue, double.MaxValue),
                "oklch" => c == 0 ? (1, 0, 1) : (0.4, c == 1 ? 0 : double.MinValue, double.MaxValue),
                _ => (1.0, double.MinValue, double.MaxValue),
            };
            int a = arguments[k];
            string? text;
            switch (inner.Kind(a))
            {
                case CssTokenKind.Function:
                    if (!SpecifiedValueText.TryMath(inner, a, out text))
                    {
                        return null;
                    }

                    break;
                case CssTokenKind.Ident:
                    text = inner.IdentString(a).AsciiLower();
                    break;
                case CssTokenKind.Number:
                    text = ColorSerializer.Num(Math.Clamp(inner.Number(a), min, max));
                    break;
                case CssTokenKind.Percentage:
                    text = ColorSerializer.Num(Math.Clamp(inner.Number(a) / 100 * percent, min, max));
                    break;
                default:
                    if (!CssQuantity.TryParse(inner, a, QuantityKinds.Angle, null, out CssQuantity angle, out _))
                    {
                        return null;
                    }

                    text = ColorSerializer.Num(angle.Value * CssUnits.GetCanonicalFactor(angle.Unit));
                    break;
            }

            if (c == 3)
            {
                if (text == "1")
                {
                    continue;
                }

                sb.Append(" /");
            }

            if (c > 0)
            {
                sb.Append(' ');
            }

            sb.Append(text);
        }

        return sb.Append(')').ToString();
    }

    // CSS Color 4 section 15: a colour with only constant arguments is written in its serialized form. Relative colours and arguments that
    // still need computing are left as written.
    private static string? Color(TokenRange r, int i)
    {
        TokenRange inner = r.Inner(i);
        string name = r.IdentOfFunction(i).AsciiLower();
        int first = inner.SkipWs(inner.From);
        if (first < inner.To && inner.IsIdent(first, "from"))
        {
            return Relative(r, i, name);
        }

        for (int k = inner.From; k < inner.To; k++)
        {
            if (inner.Kind(k) == CssTokenKind.Function)
            {
                return Calculated(r, i, name);
            }
        }

        return CssColor.TryParse(r.Sub(i, r.Next(i)).ToList(), out CssColor color) ? color.ToCss() : null;
    }

    // Filter Effects 1 section 6: a zero length or angle is written with its unit, an amount above the whole reads as the whole, and a
    // drop-shadow()'s colour comes first.
    private static string? FilterFunctionText(string name, TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, property, depth + 1, ref changed);
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            string? text = null;
            if (item.Kind == CssTokenKind.Number && item.Text == "0" && name is "blur" or "drop-shadow" or "hue-rotate")
            {
                text = name == "hue-rotate" ? "0deg" : "0px";
            }
            else if (name is "grayscale" or "invert" or "opacity" or "sepia" && item.Kind is CssTokenKind.Number or CssTokenKind.Percentage
                && double.TryParse(item.Text.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double amount)
                && amount > (item.Kind == CssTokenKind.Number ? 1 : 100))
            {
                text = item.Kind == CssTokenKind.Number ? "1" : "100%";
            }

            if (text is not null)
            {
                items[i] = item with { Text = text, Kind = text.EndsWith('%') ? CssTokenKind.Percentage : char.IsAsciiLetter(text[^1]) ? CssTokenKind.Dimension : CssTokenKind.Number };
                changed = true;
            }
        }

        // The colour is the part that is not a length, written last here.
        if (name == "drop-shadow" && items.Count > 2 && items[^1] is { IsDimension: false, IsNumber: false } colour && (items[0].IsDimension || items[0].IsNumber))
        {
            items.RemoveAt(items.Count - 1);
            items.Insert(0, colour);
            changed = true;
        }

        return changed ? name + "(" + Join(items) + ")" : null;
    }

    // CSS Transforms 2: a percentage scale factor is written as the number it stands for.
    private static string? ScaleFunction(string name, TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, property, depth + 1, ref changed);
        for (int i = 0; i < items.Count; i++)
        {
            if (AsNumber(items[i]) is { } number)
            {
                items[i] = new Item(number, CssTokenKind.Number, "");
                changed = true;
            }
        }

        string written = name switch { "scalex" => "scaleX", "scaley" => "scaleY", "scalez" => "scaleZ", _ => name };
        return changed ? written + "(" + Join(items) + ")" : null;
    }

    // Motion Path 1: ray( <angle> && <ray-size>? && contain? && [at <position>]? ), closest-side being the default size.
    private static string? Ray(TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, property, depth + 1, ref changed);
        string angle = "", size = "", contain = "", at = "";
        for (int i = 0; i < items.Count; i++)
        {
            Item x = items[i];
            if (x.Word == "at")
            {
                int end = i + 1;
                while (end < items.Count && end - i <= 4 && (items[end].Kind != CssTokenKind.Ident || items[end].Word is "left" or "right" or "top" or "bottom" or "center")
                    && !(items[end].Kind == CssTokenKind.Dimension && angle.Length == 0 && items[end].Text.EndsWith("deg", StringComparison.OrdinalIgnoreCase)))
                {
                    end++;
                }

                if (Position(items.GetRange(i + 1, end - i - 1)) is not { } position)
                {
                    return null;
                }

                at = " at " + position;
                i = end - 1;
            }
            else if (x.Word == "contain")
            {
                contain = " contain";
            }
            else if (x.Word is "closest-side" or "closest-corner" or "farthest-side" or "farthest-corner" or "sides")
            {
                size = x.Word == "closest-side" ? "" : " " + x.Word;
            }
            else
            {
                angle = x.Text;
            }
        }

        return "ray(" + angle + size + contain + at + ")";
    }

    // The position after "at" in a gradient's first argument.
    private static bool GradientPosition(List<Item> items)
    {
        int at = items.FindIndex(x => x.Word == "at");
        if (at < 0)
        {
            return false;
        }

        int end = at + 1;
        while (end < items.Count && !items[end].IsComma && items[end].Word != "in")
        {
            end++;
        }

        List<Item> position = items.GetRange(at + 1, end - at - 1);
        if (Position(position) is not { } text || text == Join(position))
        {
            return false;
        }

        items.RemoveRange(at + 1, end - at - 1);
        items.Insert(at + 1, new Item(text, CssTokenKind.Ident, ""));
        return true;
    }

    // CSS Counter Styles 3 section 4: symbolic is the default type of symbols().
    private static string? Symbols(TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, property, depth + 1, ref changed);
        return items.Count > 1 && items[0].Word == "symbolic" ? "symbols(" + Join(items, 1, items.Count) + ")" : null;
    }

    // CSS Lists 3 section 4.6: the decimal style is the default.
    private static string? Counter(string name, TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<List<Item>> args = Layers(Items(inner, property, depth + 1, ref changed));
        if (args.Count == (name == "counter" ? 2 : 3) && args[^1].Count == 1 && args[^1][0].Word == "decimal")
        {
            args.RemoveAt(args.Count - 1);
            changed = true;
        }

        return changed ? name + "(" + string.Join(", ", args.ConvertAll(Join)) + ")" : null;
    }

    private static string? Steps(TokenRange inner, int depth)
    {
        bool changed = false;
        List<Item> items = Items(inner, "", depth + 1, ref changed);
        return items.Count == 3 && items[1].IsComma && items[2].Word is "end" or "jump-end" ? "steps(" + items[0].Text + ")" : null;
    }

    // CSS Easing 2 section 2.1: each stop is written with its output before its input percentages.
    private static string? Linear(TokenRange inner, int depth)
    {
        bool changed = false;
        var sb = new StringBuilder("linear(");
        bool moved = false;
        foreach (List<Item> layer in Layers(Items(inner, "", depth + 1, ref changed)))
        {
            int output = layer.FindIndex(x => x.Kind != CssTokenKind.Percentage);
            if (output > 0)
            {
                Item item = layer[output];
                layer.RemoveAt(output);
                layer.Insert(0, item);
                moved = true;
            }

            sb.Append(sb.Length > "linear(".Length ? ", " : "").Append(Join(layer));
        }

        return moved ? sb.Append(')').ToString() : null;
    }

    // palette-mix(): a percentage given for one side is also written for the other (CSS Fonts 4 section 9.2).
    private static string? Mix(string name, TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<List<Item>> layers = Layers(Items(inner, property, depth + 1, ref changed));
        if (layers.Count != 3 || layers[1].Count is < 1 or > 2 || layers[2].Count is < 1 or > 2)
        {
            return null;
        }

        (string First, double? Percent) Side(List<Item> side)
        {
            string value = "";
            double? percent = null;
            foreach (Item item in side)
            {
                if (item.Kind == CssTokenKind.Percentage
                    && double.TryParse(item.Text.AsSpan(0, item.Text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double p))
                {
                    percent = p;
                }
                else
                {
                    value = item.Text;
                }
            }

            return (value, percent);
        }

        (string a, double? pa) = Side(layers[1]);
        (string b, double? pb) = Side(layers[2]);
        if (pa is null && pb is null)
        {
            return changed ? name + "(" + Join(layers[0]) + ", " + a + ", " + b + ")" : null;
        }

        // Equal halves are the default; otherwise both are written when they are known to add to one hundred.
        double first = pa ?? (100 - pb!.Value);
        double second = pb ?? (100 - pa!.Value);
        string Percent(double v) => " " + CssUnits.FormatNumber(v) + "%";
        bool halves = first == 50 && second == 50;
        return name + "(" + Join(layers[0]) + ", " + a + (halves ? "" : Percent(first)) + ", " + b + (halves ? "" : Percent(second)) + ")";
    }

    // CSS Images 4 section 2.4: a string option is an image address, and the prefixed name is the legacy spelling.
    private static string? ImageSet(TokenRange inner, string property, int depth)
    {
        bool changed = false;
        List<List<Item>> options = Layers(Items(inner, property, depth + 1, ref changed));
        var sb = new StringBuilder("image-set(");
        for (int i = 0; i < options.Count; i++)
        {
            sb.Append(i == 0 ? "" : ", ");
            bool resolved = options[i].Exists(x => x.Kind == CssTokenKind.Dimension || (x.Kind == CssTokenKind.Function && CalcParser.IsMathFunctionName(x.Word)));
            for (int k = 0; k < options[i].Count; k++)
            {
                Item item = options[i][k];
                string text = item.Text;
                if (k == 0)
                {
                    // CSS Images 4 section 2.4: a string is a url, and a url is written quoted; a candidate without a resolution has 1x.
                    text = item.Kind == CssTokenKind.QuotedString ? "url(" + text + ")"
                        : text.StartsWith("url(", StringComparison.OrdinalIgnoreCase) && text.Length > 5 && text[4] is not ('"' or '\'') ? "url(" + CssSerializer.SerializeString(text[4..^1].Trim()) + ")"
                        : text;
                }
                else if (item.Word == "type" && text.Contains('\'', StringComparison.Ordinal))
                {
                    text = text.Replace('\'', '"');
                }

                sb.Append(k == 0 ? "" : " ").Append(text);
                if (k == 0 && !resolved)
                {
                    sb.Append(" 1x");
                }
            }
        }

        return sb.Append(')').ToString();
    }
}
