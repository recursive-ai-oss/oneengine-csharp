using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// The canonical order and shortest form of each property's grammar.
internal static partial class CanonicalValueText
{
    private static readonly string[][] s_touchAction = [["pan-x", "pan-left", "pan-right"], ["pan-y", "pan-up", "pan-down"], ["pinch-zoom"]];
    private static readonly string[][] s_decorationLines = [["underline"], ["overline"], ["line-through"], ["blink"]];
    private static readonly string[][] s_eastAsian =
        [["jis78", "jis83", "jis90", "jis04", "simplified", "traditional"], ["full-width", "proportional-width"], ["ruby"]];
    private static readonly string[][] s_synthesis = [["weight"], ["style"], ["small-caps"], ["position"]];
    private static readonly string[][] s_contain = [["size", "inline-size"], ["layout"], ["style"], ["paint"]];
    private static readonly string[][] s_underlinePosition = [["from-font", "under"], ["left", "right"]];
    private static readonly string[][] s_containerType = [["size", "inline-size"], ["scroll-state"], ["anchored"]];
    private static readonly string[][] s_gutter = [["stable"], ["both-edges"]];
    private static readonly string[][] s_clip = [["border-area"], ["text"]];

    private static readonly HashSet<string> s_lineStyles =
        new(StringComparer.Ordinal) { "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" };

    // Each entry of position-try-fallbacks as its computed value is written: a name before its tactics, a position area in its short form.
    private static string TryList(List<Item> items, int from)
    {
        var parts = new List<string>();
        var entry = new StringBuilder();
        for (int i = from; i <= items.Count; i++)
        {
            if (i < items.Count && !items[i].IsComma)
            {
                entry.Append(entry.Length == 0 ? "" : " ").Append(items[i].Text);
                continue;
            }

            string text = entry.ToString();
            parts.Add(OneRender.Style.StyleComputer.TryEntryText(text) ?? text);
            entry.Clear();
        }

        return string.Join(", ", parts);
    }

    private static string? Property(string property, List<Item> items)
    {
        if (items.Count == 0)
        {
            return null;
        }

        bool zeroed = false;
        if (property.StartsWith("padding", StringComparison.Ordinal) || property.StartsWith("margin", StringComparison.Ordinal)
            || property.StartsWith("inset", StringComparison.Ordinal) || property.StartsWith("scroll-margin", StringComparison.Ordinal)
            || property.StartsWith("scroll-padding", StringComparison.Ordinal))
        {
            for (int i = 0; i < items.Count; i++)
            {
                Item zero = Zero(items[i]);
                zeroed |= zero != items[i];
                items[i] = zero;
            }
        }

        switch (property)
        {
            case "text-decoration-line": return Ordered(items, s_decorationLines);
            case "justify-items": return items.Count == 2 && items[1].Word == "legacy" ? "legacy " + items[0].Text : null;
            // Pointer Events 3: both axes and pinch-zoom together say what manipulation says.
            case "touch-action":
                string? pans = Ordered(items, s_touchAction);
                return (pans ?? Join(items)) == "pan-x pan-y pinch-zoom" ? "manipulation" : pans;
            case "font-variant-east-asian": return Ordered(items, s_eastAsian);
            case "font-synthesis": return Ordered(items, s_synthesis);
            case "contain": return Ordered(items, s_contain);
            // CSS Box 4 section 3.2: both block sides are written as block.
            case "margin-trim":
                return items.Count == 2 && items.Exists(x => x.Word == "block-start") && items.Exists(x => x.Word == "block-end") ? "block" : null;
            case "container-type": return Ordered(items, s_containerType);
            case "position-try-fallbacks": return TryList(items, 0);
            case "position-try":
            {
                // Anchor Positioning 1 §6: the order, left out when normal, then the fallbacks.
                bool order = items.Count > 1 && items[0].Word is "normal" or "most-width" or "most-height" or "most-block-size" or "most-inline-size";
                string list = TryList(items, order ? 1 : 0);
                return !order || items[0].Word == "normal" ? list : items[0].Word + " " + list;
            }
            case "text-justify": return items.Count == 1 && items[0].Word == "distribute" ? "inter-character" : null;
            case "text-orientation": return items.Count == 1 && items[0].Word == "sideways-right" ? "sideways" : null;
            case "initial-letter": return items.Count == 2 && items[0].Word is "drop" or "raise" ? items[1].Text + " " + items[0].Text : null;
            case "text-underline-position": return Ordered(items, s_underlinePosition);
            case "scrollbar-gutter": return Ordered(items, s_gutter);
            case "background-clip": return PerLayer(items, l => Ordered(l, s_clip) ?? Join(l));
            case "color-scheme": return ColorScheme(items);
            case "text-indent": return TextIndent(items);
            case "offset-rotate": return OffsetRotate(items);
            case "rotate": return Rotate(items);
            case "clip-path" or "offset-path": return ShapeAndBox(items, "border-box");
            case "shape-outside": return ShapeAndBox(items, "margin-box");
            case "scale": return Scale(items);
            case "opacity" or "shape-image-threshold" or "fill-opacity" or "stroke-opacity" or "flood-opacity" or "stop-opacity":
                return items.Count == 1 && AsNumber(items[0]) is { } alpha ? alpha : null;
            case "aspect-ratio": return AspectRatio(items);
            case "text-wrap": return TextWrap(items);
            case "white-space": return WhiteSpace(items);
            case "display": return Display(items);
            case "font-style": return items.Count == 2 && items[0].Word == "oblique" && items[1].Text == "0deg" ? "normal" : null;
            case "flex-flow": return FlexFlow(items);
            case "flex-wrap": return FlexWrap(items);
            case "paint-order": return PaintOrder(items);
            case "grid-auto-flow": return GridAutoFlow(items);
            // SVG 2 section 13.5.6: the dashes are a comma-separated list, also when written with spaces.
            case "stroke-dasharray": return string.Join(", ", items.FindAll(x => !x.IsComma).ConvertAll(x => x.Text));
            case "flex": return Flex(items);
            case "columns": return Columns(items);
            case "overflow-clip-margin": return OverflowClipMargin(items);
            case "scroll-snap-type": return items.Count == 2 && items[1].Word == "proximity" ? items[0].Text : null;
            case "scroll-snap-align" or "overscroll-behavior" or "border-image-repeat" or "mask-border-repeat"
                or "border-block-width" or "border-inline-width" or "border-block-style" or "border-inline-style"
                or "border-block-color" or "border-inline-color" or "margin-block" or "margin-inline" or "padding-block" or "padding-inline"
                or "inset-block" or "inset-inline" or "scroll-margin-block" or "scroll-margin-inline" or "scroll-padding-block"
                or "scroll-padding-inline":
                return items.Count == 2 && items[0].Text == items[1].Text ? items[0].Text : null;
            case "contain-intrinsic-size": return IntrinsicSize(items);
            case "background-size" or "mask-size": return PerLayer(items, BackgroundSize);
            case "object-position" or "perspective-origin" or "offset-anchor" or "offset-position" or "background-position" or "mask-position":
                return PerLayer(items, l => Position(l) ?? Join(l));
            case "border-radius" or "-webkit-border-radius": return BorderRadius(items);
            case "border" or "border-top" or "border-right" or "border-bottom" or "border-left" or "border-block" or "border-inline"
                or "border-block-start" or "border-block-end" or "border-inline-start" or "border-inline-end" or "column-rule" or "row-rule":
                return LineShorthand(items);
            case "text-decoration": return TextDecoration(items);
            case "transition": return PerLayer(items, Transition);
            case "animation": return PerLayer(items, Animation);
            case "animation-range": return PerLayer(items, AnimationRange);
            case "scroll-timeline" or "view-timeline": return PerLayer(items, NamedTimeline);
            case "view-timeline-inset": return PerLayer(items, l => l.Count == 2 && l[0].Text == l[1].Text ? l[0].Text : Join(l));
            case "timeline-trigger-activation-range": return PerLayer(items, AnimationRange);
            case "timeline-trigger-active-range": return PerLayer(items, l => Range(l, "auto"));
            case "timeline-trigger-activation-range-start" or "timeline-trigger-active-range-start":
                return PerLayer(items, l => RangeEdge(l, "0%"));
            case "timeline-trigger-activation-range-end" or "timeline-trigger-active-range-end":
                return PerLayer(items, l => RangeEdge(l, "100%"));
            case "timeline-trigger-source" or "animation-timeline": return PerLayer(items, TimelineFunction);
            case "animation-range-start": return PerLayer(items, l => l.Count == 2 && l[1].Text == "0%" ? l[0].Text : Join(l));
            case "animation-range-end": return PerLayer(items, l => l.Count == 2 && l[1].Text == "100%" ? l[0].Text : Join(l));
            case "transition-property" or "font-family" or "will-change" or "page" or "view-transition-group" or "view-transition-name": return PerLayer(items, l => LowerKeyword(property, l));
            case "animation-name": return PerLayer(items, l => l.Count == 1 && l[0].Kind == CssTokenKind.QuotedString ? NameText(l[0]) : LowerKeyword(property, l));
            case "grid-row-start" or "grid-row-end" or "grid-column-start" or "grid-column-end": return GridLine(items);
            case "grid-row" or "grid-column" or "grid-area": return GridLines(items);
            case "counter-reset" or "counter-set": return Counters(items, "0");
            case "counter-increment": return Counters(items, "1");
            case "font-feature-settings": return PerLayer(items, FeatureSetting);
            case "font-variation-settings": return PerLayer(items, VariationSetting);
            case "font-language-override":
                return items.Count == 1 && items[0].Kind == CssTokenKind.QuotedString ? CssSerializer.SerializeString(items[0].Word.TrimEnd(' ')) : null;
            case "grid-template-areas": return Areas(items);
            case "grid" or "grid-template" or "grid-template-columns" or "grid-template-rows": return GridTemplate(property, items);
            case "list-style": return ListStyle(items);
            case "font": return Font(items);
            case "offset": return PerLayer(items, Offset);
            case "container": return Container(items);
            case "border-image-slice" or "mask-border-slice": return FillLast(items);
            case "font-size-adjust": return items.Count == 2 && items[0].Word == "ex-height" ? items[1].Text : null;
            default: return zeroed ? Join(items) : null;
        }
    }

    private static string? FillLast(List<Item> items)
    {
        int fill = items.FindIndex(x => x.Word == "fill");
        if (fill < 0 || fill == items.Count - 1 || items.Exists(x => x.IsSlash))
        {
            return null;
        }

        Item word = items[fill];
        items.RemoveAt(fill);
        items.Add(word);
        return Join(items);
    }

    /// <summary>The keywords of a "a || b || c" grammar in the grammar's order, or null when the value is something else.</summary>
    private static string? Ordered(List<Item> items, string[][] groups)
    {
        var found = new string?[groups.Length];
        foreach (Item item in items)
        {
            int g = Array.FindIndex(groups, words => Array.IndexOf(words, item.Word) >= 0);
            if (g < 0 || found[g] is not null)
            {
                return null;
            }

            found[g] = item.Word;
        }

        return string.Join(' ', Array.FindAll(found, x => x is not null));
    }

    // SVG 2 section 13.10: what is left out is painted after, in the order fill, stroke, markers; written as short as that allows.
    private static string? PaintOrder(List<Item> items)
    {
        List<string> order = ["fill", "stroke", "markers"];
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Word is not { } word || order.IndexOf(word) < i)
            {
                return null;
            }

            order.Remove(word);
            order.Insert(i, word);
        }

        int keep = 1;
        while (keep < order.Count && !InPaintOrder(order, keep))
        {
            keep++;
        }

        return items.Count == 0 ? null : string.Join(' ', order.GetRange(0, keep));

        static bool InPaintOrder(List<string> order, int from)
        {
            for (int i = from + 1; i < order.Count; i++)
            {
                if (Array.IndexOf(["fill", "stroke", "markers"], order[i - 1]) > Array.IndexOf(["fill", "stroke", "markers"], order[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private static string? AsNumber(Item item) =>
        item.Kind == CssTokenKind.Percentage && double.TryParse(item.Text.AsSpan(0, item.Text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? CssUnits.FormatNumber(v / 100)
            : null;

    private static bool IsZero(Item item) => item.Kind is CssTokenKind.Number or CssTokenKind.Dimension && item.Text is "0" or "0px";

    private static string? ColorScheme(List<Item> items)
    {
        int only = items.FindIndex(x => x.Word == "only");
        if (only < 0 || only == items.Count - 1)
        {
            return null;
        }

        Item word = items[only];
        items.RemoveAt(only);
        items.Add(word);
        return Join(items);
    }

    private static string? TextIndent(List<Item> items)
    {
        var parts = new List<string>();
        foreach (Item x in items)
        {
            if (x.Word is not ("hanging" or "each-line"))
            {
                parts.Add(x.Text == "0" ? "0px" : x.Text);
            }
        }

        foreach (string keyword in (ReadOnlySpan<string>)["hanging", "each-line"])
        {
            if (items.Exists(x => x.Word == keyword))
            {
                parts.Add(keyword);
            }
        }

        return string.Join(' ', parts);
    }

    private static string? OffsetRotate(List<Item> items)
    {
        Item? keyword = null, angle = null;
        foreach (Item x in items)
        {
            if (x.Word is "auto" or "reverse")
            {
                keyword = x;
            }
            else
            {
                angle = x;
            }
        }

        if (keyword is not { } k)
        {
            return angle?.Text;
        }

        return angle is { } a && !IsZeroAngle(a) ? k.Word + " " + a.Text : k.Word;
    }

    private static bool IsZeroAngle(Item x) => x.Text is "0" or "0deg" or "0rad" or "0grad" or "0turn";

    // CSS Transforms 2 section 5: an axis written as three numbers takes its keyword, the z axis is the default, and the angle comes last.
    private static string? Rotate(List<Item> items)
    {
        if (items.Count == 1)
        {
            return null;
        }

        // A math function may be one of the axis numbers: the angle is the dimension, or the function that does not come to a number.
        int at = items.FindIndex(x => x.Kind == CssTokenKind.Dimension
            || (x.Kind == CssTokenKind.Function && x.IsDimension && !CssQuantity.TryParse(CssTree.ParseComponentValueList(x.Text).Values, QuantityKinds.Number, out _)));
        if (at < 0)
        {
            return null;
        }

        // A rotation by nothing keeps the axis it was written with: interpolation takes the other end's axis for it.
        if (items[at].Text is "0" or "0deg" or "0rad" or "0grad" or "0turn")
        {
            return null;
        }

        string angle = items[at].Text;
        items.RemoveAt(at);
        if (items.Count == 1)
        {
            return items[0].Word switch { "z" => angle, "x" or "y" => items[0].Word + " " + angle, _ => null };
        }

        if (items.Count != 3 || !items.TrueForAll(x => x.IsNumber))
        {
            return items.Count == 3 ? Join(items) + " " + angle : null;
        }

        Span<double> v = stackalloc double[3];
        for (int i = 0; i < 3; i++)
        {
            v[i] = double.Parse(items[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        return (v[0], v[1], v[2]) switch
        {
            ( > 0, 0, 0) => "x " + angle,
            (0, > 0, 0) => "y " + angle,
            (0, 0, > 0) => angle,
            // An axis pointing the other way turns the angle round (CSS Transforms 2 section 5).
            ( < 0, 0, 0) when Negated(angle) is { } a => "x " + a,
            (0, < 0, 0) when Negated(angle) is { } a => "y " + a,
            (0, 0, < 0) when Negated(angle) is { } a => a,
            _ => Join(items) + " " + angle,
        };
    }

    // Null for a calculation, whose sign is not in its text.
    private static string? Negated(string angle) => angle.EndsWith(')') ? null : angle[0] == '-' ? angle[1..] : "-" + angle.TrimStart('+');

    // CSS Shapes 1 section 3 and CSS Masking 1: the shape comes before its reference box, and the box a property takes by itself is left out.
    private static string? ShapeAndBox(List<Item> items, string initial)
    {
        if (items.Count != 2)
        {
            return null;
        }

        int box = items.FindIndex(x => x.Kind == CssTokenKind.Ident && x.Word.EndsWith("-box", StringComparison.Ordinal));
        if (box < 0 || items[1 - box].Kind == CssTokenKind.Ident)
        {
            return null;
        }

        return items[box].Word == initial ? items[1 - box].Text : items[1 - box].Text + " " + items[box].Word;
    }

    private static string? Scale(List<Item> items)
    {
        if (items.Count > 3)
        {
            return null;
        }

        var parts = new List<string>();
        foreach (Item x in items)
        {
            if (x.Word == "none")
            {
                return null;
            }

            parts.Add(AsNumber(x) ?? x.Text);
        }

        if (parts.Count == 3 && parts[2] == "1")
        {
            parts.RemoveAt(2);
        }

        if (parts.Count == 2 && parts[0] == parts[1])
        {
            parts.RemoveAt(1);
        }

        return string.Join(' ', parts);
    }

    private static string? AspectRatio(List<Item> items)
    {
        bool auto = items.RemoveAll(x => x.Word == "auto") > 0;
        string ratio;
        if (items.Count == 0)
        {
            return null;
        }
        else if (items.Count == 1 && (items[0].IsNumber || items[0].Kind == CssTokenKind.Function))
        {
            ratio = items[0].Text + " / 1";
        }
        else if (items.Count == 3 && items[1].IsSlash)
        {
            ratio = Join(items);
        }
        else
        {
            return null;
        }

        return auto ? "auto " + ratio : ratio;
    }

    private static string? TextWrap(List<Item> items)
    {
        string mode = "wrap", style = "auto";
        foreach (Item x in items)
        {
            switch (x.Word)
            {
                case "wrap" or "nowrap": mode = x.Word; break;
                case "auto" or "balance" or "stable" or "pretty": style = x.Word; break;
                default: return null;
            }
        }

        return style == "auto" ? mode : mode == "wrap" ? style : mode + " " + style;
    }

    // CSS Text 4 section 3: the shorthand is written as its legacy keyword where one stands for the values.
    private static string? WhiteSpace(List<Item> items)
    {
        string collapse = "collapse", mode = "wrap", trim = "none";
        foreach (Item x in items)
        {
            switch (x.Word)
            {
                case "collapse" or "preserve" or "preserve-breaks" or "preserve-spaces" or "break-spaces": collapse = x.Word; break;
                case "wrap" or "nowrap": mode = x.Word; break;
                case "discard-before" or "discard-after" or "discard-inner": trim = trim == "none" ? x.Word : trim + " " + x.Word; break;
                case "none": break;
                default: return null;
            }
        }

        if (trim == "none")
        {
            switch (collapse, mode)
            {
                case ("collapse", "wrap"): return "normal";
                case ("preserve", "nowrap"): return "pre";
                case ("preserve", "wrap"): return "pre-wrap";
                case ("preserve-breaks", "wrap"): return "pre-line";
            }
        }

        var parts = new List<string>();
        if (collapse != "collapse")
        {
            parts.Add(collapse);
        }

        if (mode != "wrap")
        {
            parts.Add(mode);
        }

        if (trim != "none")
        {
            parts.Add(trim);
        }

        return parts.Count == 0 ? "normal" : string.Join(' ', parts);
    }

    // CSS Display 3 section 2: the short form of an outer and inner display type.
    private static string? Display(List<Item> items)
    {
        string? outside = null, inside = null;
        bool listItem = false;
        foreach (Item x in items)
        {
            switch (x.Word)
            {
                case "block" or "inline" or "run-in" when outside is null: outside = x.Word; break;
                case "flow" or "flow-root" or "table" or "flex" or "grid" or "grid-lanes" or "ruby" or "math" when inside is null: inside = x.Word; break;
                case "list-item": listItem = true; break;
                default: return null;
            }
        }

        if (listItem)
        {
            var parts = new List<string>();
            if (outside is not (null or "block"))
            {
                parts.Add(outside);
            }

            if (inside is not (null or "flow"))
            {
                parts.Add(inside);
            }

            parts.Add("list-item");
            return string.Join(' ', parts);
        }

        inside ??= "flow";
        outside ??= inside == "ruby" || inside == "math" ? "inline" : "block";
        return (outside, inside) switch
        {
            ("block", "flow") => "block",
            ("block", "flow-root") => "flow-root",
            ("inline", "flow") => "inline",
            ("inline", "flow-root") => "inline-block",
            ("run-in", "flow") => "run-in",
            ("inline", "ruby") => "ruby",
            ("inline", "math") => "math",
            ("inline", "grid-lanes") => "inline grid-lanes",
            ("block", "ruby" or "math") => "block " + inside,
            ("block", _) => inside,
            ("inline", _) => "inline-" + inside,
            _ => outside + " " + inside,
        };
    }

    private static string? FlexFlow(List<Item> items)
    {
        string direction = "row";
        List<Item> wraps = [];
        foreach (Item x in items)
        {
            if (x.Word is "row" or "row-reverse" or "column" or "column-reverse")
            {
                direction = x.Word;
            }
            else
            {
                wraps.Add(x);
            }
        }

        string? wrap = wraps.Count == 0 ? "nowrap" : FlexWrap(wraps);
        return wrap is null ? null : wrap == "nowrap" ? direction : direction == "row" ? wrap : direction + " " + wrap;
    }

    // Flexbox 2 section 5.2: balance implies wrap, and wrap-reverse goes before it.
    private static string? FlexWrap(List<Item> items)
    {
        bool balance = false, reverse = false;
        foreach (Item x in items)
        {
            switch (x.Word)
            {
                case "balance": balance = true; break;
                case "wrap-reverse": reverse = true; break;
                case "wrap": break;
                case "nowrap" when items.Count == 1: return "nowrap";
                default: return null;
            }
        }

        return balance ? (reverse ? "wrap-reverse balance" : "balance") : reverse ? "wrap-reverse" : "wrap";
    }

    private static string? GridAutoFlow(List<Item> items)
    {
        if (items.Count != 2)
        {
            return null;
        }

        int dense = items.FindIndex(x => x.Word == "dense");
        if (dense < 0)
        {
            return null;
        }

        string axis = items[1 - dense].Word;
        return axis == "row" ? "dense" : axis == "column" ? "column dense" : null;
    }

    private static string? Flex(List<Item> items)
    {
        var numbers = new List<string>();
        string? basis = null;
        if (items.Count == 1 && items[0].Word is "none" or "auto")
        {
            return items[0].Word == "none" ? "0 0 auto" : "1 1 auto";
        }

        for (int i = 0; i < items.Count; i++)
        {
            Item x = items[i];
            // A unitless zero is a factor until both factors are written; a math function beside another number is one too.
            bool factor = x.IsNumber || (x.Kind == CssTokenKind.Function && x.IsDimension && !HasUnit(x.Text));
            if (factor && numbers.Count < 2)
            {
                numbers.Add(x.Text);
            }
            else if (basis is null)
            {
                basis = x.Text == "0" ? "0px" : x.Text;
            }
            else
            {
                return null;
            }
        }

        string grow = numbers.Count > 0 ? numbers[0] : "1";
        string shrink = numbers.Count > 1 ? numbers[1] : "1";
        return grow + " " + shrink + " " + (basis ?? "0%");
    }

    // Whether a math function's text holds a dimension or percentage.
    private static bool HasUnit(string text)
    {
        CssTree tree = CssTree.ParseComponentValueList(text);
        TokenRange r = TokenRange.Of(tree.Values);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) is CssTokenKind.Dimension or CssTokenKind.Percentage)
            {
                return true;
            }
        }

        return false;
    }

    private static string? Columns(List<Item> items)
    {
        int slash = items.FindIndex(x => x.IsSlash);
        if (slash > 0)
        {
            string first = Columns(items.GetRange(0, slash)) ?? Join(items, 0, slash), height = Join(items, slash + 1, items.Count);
            return height.Equals("auto", StringComparison.OrdinalIgnoreCase) ? first : first + " / " + height;
        }

        if (slash == 0 || items.Exists(x => x.IsComma))
        {
            return null;
        }

        string? width = null, count = null;
        foreach (Item x in items)
        {
            if (x.Word == "auto")
            {
                continue;
            }

            if (items.Count == 2 && (x.IsNumber && x.Text != "0") && count is null)
            {
                count = x.Text;
            }
            else if (width is null)
            {
                width = x.Text == "0" ? "0px" : x.Text;
            }
            else
            {
                count = x.Text;
            }
        }

        if (items.Count == 1)
        {
            return null;
        }

        return width is null ? count ?? "auto" : count is null ? width : width + " " + count;
    }

    private static string? OverflowClipMargin(List<Item> items)
    {
        string box = "padding-box", length = "0px";
        foreach (Item x in items)
        {
            if (x.Word is "content-box" or "padding-box" or "border-box")
            {
                box = x.Word;
            }
            else
            {
                length = x.Text == "0" ? "0px" : x.Text;
            }
        }

        return box == "padding-box" ? length : length == "0px" ? box : box + " " + length;
    }

    private static string? IntrinsicSize(List<Item> items)
    {
        var sizes = new List<string>();
        for (int i = 0; i < items.Count; i++)
        {
            sizes.Add(items[i].Word == "auto" && i + 1 < items.Count ? "auto " + items[++i].Text : items[i].Text);
        }

        return sizes.Count == 2 && sizes[0] == sizes[1] ? sizes[0] : null;
    }

    private static string? BackgroundSize(List<Item> l)
    {
        if (l.Count == 2 && l[0].Word == "auto" && l[1].Word == "auto")
        {
            return "auto";
        }

        return l.Count == 1 && l[0].IsDimension ? l[0].Text + " auto" : Join(l);
    }

    private static string? BorderRadius(List<Item> items)
    {
        int slash = items.FindIndex(x => x.IsSlash);
        string? first = Sides(items, 0, slash < 0 ? items.Count : slash);
        if (first is null || slash < 0)
        {
            return first;
        }

        string? second = Sides(items, slash + 1, items.Count);
        return second is null ? null : first == second ? first : first + " / " + second;
    }

    private static string? Sides(List<Item> items, int from, int to)
    {
        var v = new List<string>();
        for (int i = from; i < to; i++)
        {
            v.Add(items[i].Text == "0" ? "0px" : items[i].Text);
        }

        if (v.Count is 0 or > 4)
        {
            return null;
        }

        if (v.Count == 4 && v[3] == v[1])
        {
            v.RemoveAt(3);
        }

        if (v.Count == 3 && v[2] == v[0])
        {
            v.RemoveAt(2);
        }

        if (v.Count == 2 && v[1] == v[0])
        {
            v.RemoveAt(1);
        }

        return string.Join(' ', v);
    }

    private static bool IsLineWidth(Item x) => x.Word is "thin" or "medium" or "thick" || x.IsNumber || x.IsDimension;

    // CSS Backgrounds 3 section 3.4: width, style, colour, each left out at its initial value.
    private static string? LineShorthand(List<Item> items)
    {
        if (items.Count > 3 || items.Exists(x => x.IsComma || x.IsSlash || x.Word is "repeat"))
        {
            return null;
        }

        string? width = null, style = null, color = null;
        foreach (Item x in items)
        {
            if (s_lineStyles.Contains(x.Word) && style is null)
            {
                style = x.Word;
            }
            else if (IsLineWidth(x) && width is null)
            {
                width = x.Text == "0" ? "0px" : x.Word.Length > 0 && x.Kind == CssTokenKind.Ident ? x.Word : x.Text;
            }
            else if (color is null)
            {
                color = x.Text;
            }
            else
            {
                return null;
            }
        }

        var parts = new List<string>();
        if (width is not (null or "medium"))
        {
            parts.Add(width);
        }

        if (style is not (null or "none"))
        {
            parts.Add(style);
        }

        if (color is not null && !color.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(color);
        }

        return parts.Count == 0 ? "medium" : string.Join(' ', parts);
    }

    private static string? TextDecoration(List<Item> items)
    {
        var lines = new List<Item>();
        string? style = null, color = null, thickness = null;
        foreach (Item x in items)
        {
            if (x.Word is "none")
            {
                continue;
            }

            if (x.Word is "underline" or "overline" or "line-through" or "blink" or "spelling-error" or "grammar-error")
            {
                lines.Add(x);
            }
            else if (x.Word is "solid" or "double" or "dotted" or "dashed" or "wavy")
            {
                style = x.Word;
            }
            else if (x.Word is "auto" or "from-font" || x.IsNumber || x.IsDimension)
            {
                thickness = x.Text == "0" ? "0px" : x.Text;
            }
            else
            {
                color = x.Text;
            }
        }

        var parts = new List<string>();
        if (lines.Count > 0)
        {
            parts.Add(Ordered(lines, s_decorationLines) ?? Join(lines));
        }

        if (thickness is not (null or "auto"))
        {
            parts.Add(thickness);
        }

        if (style is not (null or "solid"))
        {
            parts.Add(style);
        }

        if (color is not null && !color.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(color);
        }

        return parts.Count == 0 ? "none" : string.Join(' ', parts);
    }

    private static bool IsTiming(Item x) =>
        x.Word is "ease" or "linear" or "ease-in" or "ease-out" or "ease-in-out" or "step-start" or "step-end" or "cubic-bezier" or "steps";

    private static bool IsTime(Item x) => (x.Kind == CssTokenKind.Dimension && x.Text.EndsWith('s')) || (x.Kind == CssTokenKind.Function && x.IsDimension);

    private static string? Transition(List<Item> l)
    {
        string? property = null, duration = null, timing = null, delay = null, behavior = null;
        foreach (Item x in l)
        {
            if (IsTime(x))
            {
                if (duration is null)
                {
                    duration = x.Text;
                }
                else
                {
                    delay = x.Text;
                }
            }
            else if (IsTiming(x))
            {
                timing = x.Text;
            }
            else if (x.Word is "allow-discrete" or "normal")
            {
                behavior = x.Word;
            }
            else
            {
                property = x.Word == "all" ? "all" : x.Text;
            }
        }

        var parts = new List<string>();
        if (property is not (null or "all"))
        {
            parts.Add(property);
        }

        bool delayed = delay is not (null or "0s");
        if (duration is not null && (duration != "0s" || delayed))
        {
            parts.Add(duration);
        }

        if (timing is not (null or "ease"))
        {
            parts.Add(timing);
        }

        if (delayed)
        {
            parts.Add(delay!);
        }

        if (behavior is not (null or "normal"))
        {
            parts.Add(behavior);
        }

        return parts.Count == 0 ? "all" : string.Join(' ', parts);
    }

    private static string? Animation(List<Item> l)
    {
        string? duration = null, timing = null, delay = null, count = null, direction = null, fill = null, play = null, name = null;
        foreach (Item x in l)
        {
            if (x.IsNumber || (x.Kind == CssTokenKind.Function && x.IsDimension && !HasUnit(x.Text)))
            {
                count = x.Text;
            }
            else if (IsTime(x) || (x.Word == "auto" && duration is null))
            {
                if (duration is null)
                {
                    duration = x.Text;
                }
                else
                {
                    delay = x.Text;
                }
            }
            else if (IsTiming(x) && timing is null)
            {
                timing = x.Text;
            }
            else if (x.Word == "infinite" && count is null)
            {
                count = x.Word;
            }
            else if (x.Word is "normal" or "reverse" or "alternate" or "alternate-reverse" && direction is null)
            {
                direction = x.Word;
            }
            else if (x.Word is "none" or "forwards" or "backwards" or "both" && fill is null)
            {
                fill = x.Word;
            }
            else if (x.Word is "running" or "paused" && play is null)
            {
                play = x.Word;
            }
            else if (name is null)
            {
                name = x.Word == "none" ? "none" : x.Text;
            }
            else
            {
                return null;
            }
        }

        // A name that reads as one of the other keywords keeps every keyword, so that it parses back as the name.
        bool all = name is "normal" or "reverse" or "alternate" or "alternate-reverse" or "forwards" or "backwards" or "both" or "running" or "paused";
        // So does one that reads as a timing function or an iteration count, for those components.
        if (name is "linear" or "ease" or "ease-in" or "ease-out" or "ease-in-out" or "step-start" or "step-end")
        {
            timing ??= "ease";
        }

        var parts = new List<string>();
        bool delayed = delay is not (null or "0s");
        if (duration is not null and not "auto" && (duration != "0s" || delayed))
        {
            parts.Add(duration);
        }

        if (timing is not (null or "ease") || (timing is not null && name is "linear" or "ease" or "ease-in" or "ease-out" or "ease-in-out" or "step-start" or "step-end"))
        {
            parts.Add(timing);
        }

        if (delayed)
        {
            parts.Add(delay!);
        }

        if (count is not (null or "1"))
        {
            parts.Add(count);
        }

        if (all || direction is not (null or "normal"))
        {
            parts.Add(direction ?? "normal");
        }

        if (all || fill is not (null or "none"))
        {
            parts.Add(fill ?? "none");
        }

        if (all || play is not (null or "running"))
        {
            parts.Add(play ?? "running");
        }

        if (name is not (null or "none"))
        {
            parts.Add(name);
        }

        return parts.Count == 0 ? "none" : string.Join(' ', parts);
    }

    // Scroll-driven Animations section 4: an end that the start already implies is left out.
    private static string? AnimationRange(List<Item> l) => Range(l, "normal");

    // The same for any range shorthand; `open` is what an omitted end means after a start that names no range.
    private static string? Range(List<Item> l, string open)
    {
        static (string? Name, string? Offset) Read(List<Item> l, ref int i)
        {
            if (i >= l.Count)
            {
                return (null, null);
            }

            Item x = l[i++];
            if (x.Kind != CssTokenKind.Ident)
            {
                // A sum that comes to nothing or to the whole says no more than the default it equals.
                return (null, x.Text is "0" or "calc(0%)" ? "0%" : x.Text == "calc(100%)" ? "100%" : x.Text);
            }

            if (x.Word == "normal" || i >= l.Count || l[i].Kind == CssTokenKind.Ident)
            {
                return (x.Word, null);
            }

            string offset = l[i++].Text;
            return (x.Word, offset == "calc(0%)" ? "0%" : offset == "calc(100%)" ? "100%" : offset);
        }

        int at = 0;
        (string? startName, string? startOffset) = Read(l, ref at);
        bool hasEnd = at < l.Count;
        (string? endName, string? endOffset) = Read(l, ref at);
        if (at != l.Count)
        {
            return null;
        }

        string start = startName is null ? startOffset! : startOffset is null or "0%" ? startName : startName + " " + startOffset;
        if (!hasEnd)
        {
            return start;
        }

        string end = endName is null ? endOffset! : endOffset is null or "100%" ? endName : endName + " " + endOffset;
        bool named = startName is not (null or "normal" or "auto");
        bool implied = named ? end == startName : end == open || (open == "normal" && startName is null && end == "100%");
        return implied ? start : start + " " + end;
    }

    // One edge of a range: a range name is written in lower case, and says nothing about its own end of the range.
    private static string? RangeEdge(List<Item> l, string whole) =>
        l.Count is 1 or 2 && l[0].Kind == CssTokenKind.Ident ? l.Count == 1 || l[1].Text == whole ? l[0].Word : l[0].Word + " " + l[1].Text : Join(l);

    // scroll-timeline and view-timeline (Scroll-driven Animations 1 sections 2.3.3 and 3.4.4): the name, the axis, then the insets, the
    // axis `block` and the insets `auto` left out and equal insets written once.
    private static string? NamedTimeline(List<Item> l)
    {
        if (l.Count == 0)
        {
            return null;
        }

        string axis = string.Empty;
        var insets = new List<string>(2);
        for (int i = 1; i < l.Count; i++)
        {
            if (l[i].Word is "block" or "inline" or "x" or "y")
            {
                axis = l[i].Word == "block" ? string.Empty : " " + l[i].Word;
            }
            else
            {
                insets.Add(l[i].Text);
            }
        }

        if (insets.Count == 2 && insets[0] == insets[1])
        {
            insets.RemoveAt(1);
        }

        if (insets is ["auto"])
        {
            insets.Clear();
        }

        return l[0].Text + axis + (insets.Count == 0 ? string.Empty : " " + string.Join(' ', insets));
    }

    // scroll() and view() (Scroll-driven Animations 1 sections 2.1 and 3.1): the scroller before the axis, without the defaults.
    private static string? TimelineFunction(List<Item> l)
    {
        if (l.Count != 1 || !(l[0].IsFunction("scroll") || l[0].IsFunction("view")))
        {
            return Join(l);
        }

        string text = l[0].Text;
        int open = text.IndexOf('(', StringComparison.Ordinal);
        var scroller = string.Empty;
        var axis = string.Empty;
        var insets = new List<string>(2);
        int depth = 0, from = open + 1;
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            depth += c == '(' ? 1 : c == ')' ? -1 : 0;
            if (depth < 0 || (depth == 0 && c == ' '))
            {
                if (i > from)
                {
                    string part = text[from..i];
                    string word = part.AsciiLower();
                    if (word is "root" or "self" or "nearest")
                    {
                        scroller = word == "nearest" ? string.Empty : word;
                    }
                    else if (word is "block" or "inline" or "x" or "y")
                    {
                        axis = word == "block" ? string.Empty : word;
                    }
                    else
                    {
                        insets.Add(part);
                    }
                }

                from = i + 1;
            }
        }

        if (insets.Count == 2 && insets[0] == insets[1])
        {
            insets.RemoveAt(1);
        }

        if (insets is ["auto"])
        {
            insets.Clear();
        }

        var parts = new List<string> { scroller, axis };
        parts.AddRange(insets);
        parts.RemoveAll(p => p.Length == 0);
        return text[..(open + 1)] + string.Join(' ', parts) + ")";
    }

    // A keyframes name written as a string is the identifier it names, unless that identifier would read as a keyword.
    private static string NameText(Item item)
    {
        string name = item.Word;
        return name.Length == 0 || name.AsciiLower() is "none" or "initial" or "inherit" or "unset" or "revert" or "revert-layer" or "default"
            ? item.Text
            : CssSerializer.SerializeIdentifier(name);
    }

    private static string? LowerKeyword(string property, List<Item> l)
    {
        if (l.Count != 1 || l[0].Kind != CssTokenKind.Ident)
        {
            return Join(l);
        }

        string word = l[0].Word;
        bool keyword = property switch
        {
            "transition-property" => word is "all" or "none",
            "animation-name" => word is "none",
            "will-change" or "page" => word is "auto",
            "view-transition-name" => word is "none" or "match-element" or "auto",
            "view-transition-group" => word is "normal" or "contain" or "nearest",
            _ => word is "serif" or "sans-serif" or "monospace" or "cursive" or "fantasy" or "system-ui" or "math" or "ui-serif" or "ui-sans-serif"
                or "ui-monospace" or "ui-rounded",
        };
        return keyword ? word : l[0].Text;
    }

    // CSS Grid 2 section 8.3: span, then the number, then the name; a span of one beside a name is implied.
    private static string? GridLine(List<Item> items)
    {
        Item? span = null, number = null, name = null;
        foreach (Item x in items)
        {
            if (x.Word == "span" && span is null)
            {
                span = x;
            }
            else if ((x.IsNumber || x.Kind == CssTokenKind.Function) && number is null)
            {
                number = x;
            }
            else if (x.Kind == CssTokenKind.Ident && name is null)
            {
                name = x;
            }
            else
            {
                return null;
            }
        }

        var parts = new List<string>();
        if (span is not null)
        {
            parts.Add("span");
        }

        if (number is { } n && !(span is not null && name is not null && n.Text == "1"))
        {
            parts.Add(n.Text);
        }

        if (name is { } id)
        {
            parts.Add(id.Word == "auto" ? "auto" : id.Text);
        }

        return string.Join(' ', parts);
    }

    private static string? GridLines(List<Item> items)
    {
        var lines = new List<string>();
        var names = new List<bool>();
        var current = new List<Item>();
        for (int i = 0; i <= items.Count; i++)
        {
            if (i < items.Count && !items[i].IsSlash)
            {
                current.Add(items[i]);
                continue;
            }

            if (GridLine(current) is not { } line)
            {
                return null;
            }

            lines.Add(line);
            names.Add(current.Count == 1 && current[0].Kind == CssTokenKind.Ident && current[0].Word != "auto");
            current.Clear();
        }

        if (lines.Count > 4)
        {
            return null;
        }

        // A later line may be left out when it is what its omission means: the opposite line's name, else auto.
        while (lines.Count > 1)
        {
            int last = lines.Count - 1;
            int from = last == 3 ? 1 : 0;
            if (lines[last] != (names[from] ? lines[from] : "auto"))
            {
                break;
            }

            lines.RemoveAt(last);
        }

        return string.Join(" / ", lines);
    }

    private static string? Counters(List<Item> items, string fallback)
    {
        var parts = new List<string>();
        for (int i = 0; i < items.Count; i++)
        {
            Item x = items[i];
            if (x.Word == "none")
            {
                return null;
            }

            // A function after a name is its number, a math function that stays one, unless it is the next counter, reversed().
            bool numbered = i + 1 < items.Count && (items[i + 1].IsNumber || (items[i + 1].Kind == CssTokenKind.Function && !items[i + 1].IsFunction("reversed")));
            parts.Add(x.Text);
            if (numbered)
            {
                parts.Add(items[++i].Text);
            }
            else if (!x.IsFunction("reversed"))
            {
                parts.Add(fallback);
            }
        }

        return string.Join(' ', parts);
    }

    private static string? FeatureSetting(List<Item> l)
    {
        if (l.Count != 2)
        {
            return Join(l);
        }

        return l[1].Text is "1" || l[1].Word == "on" ? l[0].Text : l[0].Text + " " + (l[1].Word == "off" ? "0" : l[1].Text);
    }

    private static string? VariationSetting(List<Item> l)
    {
        if (l.Count == 2 && l[1].IsNumber && double.TryParse(l[1].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
        {
            return l[0].Text + " " + CssUnits.FormatNumber(v);
        }

        return Join(l);
    }

    // CSS Grid 2 section 7.3: cells are separated by one space and a run of full stops is one null cell.
    private static string? Areas(List<Item> items)
    {
        var rows = new List<string>();
        foreach (Item x in items)
        {
            if (x.Kind != CssTokenKind.QuotedString)
            {
                return null;
            }

            var cells = new List<string>();
            foreach (string part in x.Word.Split([' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                int start = 0;
                for (int i = 1; i <= part.Length; i++)
                {
                    if (i == part.Length || (part[i] == '.') != (part[start] == '.'))
                    {
                        cells.Add(part[start] == '.' ? "." : part[start..i]);
                        start = i;
                    }
                }
            }

            rows.Add(CssSerializer.SerializeString(string.Join(' ', cells)));
        }

        return string.Join(' ', rows);
    }

    // Empty line name lists are dropped, adjacent ones are one list, and a bare zero size is a length.
    private static void LineNames(List<Item> items)
    {
        // In a subgrid every line name list stands for a line of its own.
        if (items.Exists(x => x.Word == "subgrid") || items.TrueForAll(x => x.Kind == CssTokenKind.LeftBracket))
        {
            return;
        }

        var kept = new List<Item>(items.Count);
        var names = new List<string>();
        void EndNames()
        {
            if (names.Count > 0)
            {
                kept.Add(new Item("[" + string.Join(' ', names) + "]", CssTokenKind.LeftBracket, ""));
                names.Clear();
            }
        }

        foreach (Item item in items)
        {
            if (item.Kind == CssTokenKind.LeftBracket)
            {
                string inside = item.Text.Length > 1 ? item.Text[1..^1].Trim() : "";
                if (inside.Length > 0)
                {
                    names.Add(inside);
                }

                continue;
            }

            EndNames();
            kept.Add(Zero(item));
        }

        EndNames();
        items.Clear();
        items.AddRange(kept);
    }

    private static string? GridTemplate(string property, List<Item> items)
    {
        LineNames(items);
        if (property is "grid" or "grid-template")
        {
            if (items.Count == 3 && items[0].Word == "none" && items[1].IsSlash && items[2].Word == "none")
            {
                return "none";
            }

            var kept = new List<Item>(items.Count);
            foreach (Item item in items)
            {
                if (item.Word != "auto" || kept.Count == 0 || kept[^1].Kind != CssTokenKind.QuotedString)
                {
                    kept.Add(item);
                }
            }

            items = kept;
        }

        return Join(items);
    }

    private static string? ListStyle(List<Item> items)
    {
        string? position = null, image = null, type = null;
        int nones = 0;
        foreach (Item x in items)
        {
            if (x.Word is "inside" or "outside")
            {
                position = x.Word;
            }
            else if (x.Word == "none")
            {
                nones++;
            }
            else if (x.Kind == CssTokenKind.Function ? x.Word != "symbols" : x.Text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                image = x.Text;
            }
            else
            {
                type = x.Text;
            }
        }

        // A lone "none" stands for both the image and the type.
        if (nones > 0 && type is null && (image is not null || nones == 2))
        {
            type = "none";
        }
        else if (nones > 0 && type is null)
        {
            type = "none";
        }

        var parts = new List<string>();
        if (position is not (null or "outside"))
        {
            parts.Add(position);
        }

        if (image is not null)
        {
            parts.Add(image);
        }

        if (type is not (null or "disc"))
        {
            parts.Add(type);
        }

        return parts.Count == 0 ? "outside" : string.Join(' ', parts);
    }

    // CSS Fonts 4 section 2.7: the parts before the size in the order style, variant, weight, width, each left out when normal.
    private static string? Font(List<Item> items)
    {
        string? style = null, variant = null, weight = null, width = null;
        int i = 0;
        for (; i < items.Count; i++)
        {
            Item x = items[i];
            if (x.Word == "normal")
            {
                continue;
            }

            if (x.Word is "italic" or "oblique")
            {
                style = x.Word;
                if (x.Word == "oblique" && i + 1 < items.Count && items[i + 1].Kind == CssTokenKind.Dimension
                    && (items[i + 1].Text.EndsWith("deg", StringComparison.OrdinalIgnoreCase) || items[i + 1].Text.EndsWith("rad", StringComparison.OrdinalIgnoreCase)
                        || items[i + 1].Text.EndsWith("turn", StringComparison.OrdinalIgnoreCase)))
                {
                    style += " " + items[++i].Text;
                }
            }
            else if (x.Word == "small-caps")
            {
                variant = x.Word;
            }
            else if (x.Word is "bold" or "bolder" or "lighter" || (x.IsNumber && x.Text != "0"))
            {
                weight = x.Kind == CssTokenKind.Ident ? x.Word : x.Text;
            }
            else if (x.Word is "ultra-condensed" or "extra-condensed" or "condensed" or "semi-condensed" or "semi-expanded" or "expanded"
                or "extra-expanded" or "ultra-expanded")
            {
                width = x.Word;
            }
            else
            {
                break;
            }
        }

        // What is left is the size, an optional line height and the family; a system font keyword has none of these.
        if (items.Count - i < 2)
        {
            return null;
        }

        var parts = new List<string>();
        foreach (string? part in (ReadOnlySpan<string?>)[style, variant, weight, width])
        {
            if (part is not null)
            {
                parts.Add(part);
            }
        }

        parts.Add(items[i].Text);
        i++;
        if (items[i].IsSlash && i + 1 < items.Count)
        {
            if (items[i + 1].Word != "normal")
            {
                parts.Add("/");
                parts.Add(items[i + 1].Text);
            }

            i += 2;
        }

        // The family list keeps its own commas.
        parts.Add(Join(items, i, items.Count));
        return string.Join(' ', parts);
    }

    // Motion Path 1 section 7: [position]? [path [distance | rotate]*]? [/ anchor]?.
    private static string? Offset(List<Item> l)
    {
        int slash = l.FindIndex(x => x.IsSlash);
        List<Item> main = slash < 0 ? l : l.GetRange(0, slash);
        int path = main.FindIndex(x => x.Word == "none" || (x.Kind == CssTokenKind.Function && !x.IsDimension) || x.Text.StartsWith("url(", StringComparison.OrdinalIgnoreCase));
        var parts = new List<string>();
        List<Item> position = main.GetRange(0, path < 0 ? main.Count : path);
        if (position.Count > 0 && !(position.Count == 1 && position[0].Word == "normal" && path >= 0))
        {
            parts.Add(position.Count == 1 && position[0].Word is "auto" or "normal" ? position[0].Word : Position(position) ?? Join(position));
        }

        if (path >= 0)
        {
            parts.Add(main[path].Text);
            var rotate = new List<Item>();
            for (int i = path + 1; i < main.Count; i++)
            {
                Item x = main[i];
                if (x.Word is "auto" or "reverse" || (x.Kind == CssTokenKind.Dimension
                    && (x.Text.EndsWith("deg", StringComparison.OrdinalIgnoreCase) || x.Text.EndsWith("rad", StringComparison.OrdinalIgnoreCase)
                        || x.Text.EndsWith("turn", StringComparison.OrdinalIgnoreCase))))
                {
                    rotate.Add(x);
                }
                else
                {
                    parts.Add(x.Text == "0" ? "0px" : x.Text);
                }
            }

            if (rotate.Count > 0 && OffsetRotate(rotate) is { } turned && turned != "auto")
            {
                parts.Add(turned);
            }
        }

        if (slash >= 0)
        {
            List<Item> anchor = l.GetRange(slash + 1, l.Count - slash - 1);
            if (!(anchor.Count == 1 && anchor[0].Word == "auto"))
            {
                parts.Add("/");
                parts.Add(anchor.Count == 1 && anchor[0].Word == "auto" ? "auto" : Position(anchor) ?? Join(anchor));
            }
        }

        return parts.Count == 0 ? "normal" : string.Join(' ', parts);
    }

    private static string? Container(List<Item> items)
    {
        int slash = items.FindIndex(x => x.IsSlash);
        if (slash < 0)
        {
            return null;
        }

        string name = Join(items, 0, slash), type = Join(items, slash + 1, items.Count);
        return type.Equals("normal", StringComparison.OrdinalIgnoreCase) ? name : name + " / " + type;
    }
}
