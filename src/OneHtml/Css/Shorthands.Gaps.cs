using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// The shorthands of CSS Gap Decorations 1: the gap rules and their lists (section 4), break and visibility (section 3) and insets (section 5).
public static partial class Shorthands
{
    private static readonly FrozenSet<string> RuleBreakWords = ValueKinds.Set("none", "normal", "intersection");
    private static readonly FrozenSet<string> RuleVisibilityWords = ValueKinds.Set("all", "around", "between", "normal");
    private static readonly string[] RuleParts = ["width", "style", "color"];
    private static readonly string[] RuleInitials = ["medium", "none", "currentcolor"];

    // What a gap shorthand is made of: the axes it sets, and for insets which of the segment ends.
    private enum GapForm : byte
    {
        None,
        Rule,
        WidthList,
        StyleList,
        ColorList,
        Break,
        Visibility,
        Inset,
        InsetCap,
        InsetJunction,
        InsetStart,
        InsetEnd,
    }

    private static (GapForm Form, bool Column, bool Row) GapShorthand(string name)
    {
        // -webkit-column-rule is an alias of column-rule.
        if (name.StartsWith("-webkit-", StringComparison.Ordinal))
        {
            name = name.Substring(8);
        }

        bool column = name.StartsWith("column-", StringComparison.Ordinal), row = name.StartsWith("row-", StringComparison.Ordinal);
        string rest = column ? name.Substring(7) : row ? name.Substring(4) : name;
        GapForm form = rest switch
        {
            "rule" => GapForm.Rule,
            "rule-width" when !column && !row => GapForm.WidthList,
            "rule-style" when !column && !row => GapForm.StyleList,
            "rule-color" when !column && !row => GapForm.ColorList,
            "rule-break" when !column && !row => GapForm.Break,
            "rule-visibility-items" when !column && !row => GapForm.Visibility,
            "rule-inset" => GapForm.Inset,
            "rule-inset-cap" => GapForm.InsetCap,
            "rule-inset-junction" => GapForm.InsetJunction,
            "rule-inset-start" => GapForm.InsetStart,
            "rule-inset-end" => GapForm.InsetEnd,
            _ => GapForm.None,
        };
        return (form, column || !row, row || !column);
    }

    private static bool Gaps(TokenRange r, string name, Dictionary<string, Slot> slots)
    {
        (GapForm form, bool column, bool row) = GapShorthand(name);
        ReadOnlySpan<string> axes = column && row ? ["column-rule", "row-rule"] : column ? ["column-rule"] : ["row-rule"];
        switch (form)
        {
            case GapForm.Rule:
            {
                var lists = new[] { new StringBuilder(), new StringBuilder(), new StringBuilder() };
                if (!GapList(r, lists, GapRuleItem))
                {
                    return false;
                }

                foreach (string axis in axes)
                {
                    for (int p = 0; p < 3; p++)
                    {
                        slots[axis + "-" + RuleParts[p]] = new Slot { Text = lists[p].ToString() };
                    }
                }

                return true;
            }

            case GapForm.WidthList:
            case GapForm.StyleList:
            case GapForm.ColorList:
            {
                Func<TokenRange, int, int> match = form switch
                {
                    GapForm.WidthList => ValueKinds.LineWidth,
                    GapForm.StyleList => ValueKinds.LineStyle,
                    _ => ValueKinds.Color,
                };
                if (!GapList(r, [new StringBuilder()], (item, lists) => match(item, item.From) == item.To && Append(lists[0], item.RawText())))
                {
                    return false;
                }

                foreach (string axis in axes)
                {
                    slots[axis + "-" + RuleParts[form - GapForm.WidthList]] = new Slot { From = r.From, To = r.To };
                }

                return true;
            }

            case GapForm.Break:
            case GapForm.Visibility:
            {
                if (ValueKinds.Keyword(r, r.From, form == GapForm.Break ? RuleBreakWords : RuleVisibilityWords) != r.To)
                {
                    return false;
                }

                string suffix = form == GapForm.Break ? "-break" : "-visibility-items";
                foreach (string axis in axes)
                {
                    slots[axis + suffix] = new Slot { From = r.From, To = r.To };
                }

                return true;
            }

            default:
                return GapInsets(r, form, axes, slots);
        }
    }

    private static bool Append(StringBuilder sb, string text)
    {
        // No comma after the head of a repeat(), which ends in one.
        if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
        {
            sb.Append(", ");
        }

        sb.Append(text);
        return true;
    }

    // <list> = <item-or-repeat>#, one of which may be repeat(auto, ...): repeat( [<integer [1,inf]> | auto], <item># ). The item callback
    // validates one item and appends its text to each output list.
    private static bool GapList(TokenRange r, StringBuilder[] lists, Func<TokenRange, StringBuilder[], bool> item)
    {
        bool auto = false;
        foreach (TokenRange part in SplitCommas(r))
        {
            if (part.IsEmpty)
            {
                return false;
            }

            if (!part.IsFunction(part.From, "repeat") || part.Next(part.From) != part.To)
            {
                if (!item(part, lists))
                {
                    return false;
                }

                continue;
            }

            List<TokenRange> args = SplitCommas(part.Inner(part.From).Trim());
            if (args.Count < 2 || args[0].IsEmpty)
            {
                return false;
            }

            string count;
            if (args[0].IsIdent(args[0].From, "auto") && args[0].Next(args[0].From) == args[0].To)
            {
                if (auto)
                {
                    return false;
                }

                auto = true;
                count = "auto";
            }
            else if (RepeatCount(args[0]))
            {
                count = args[0].RawText();
            }
            else
            {
                return false;
            }

            foreach (StringBuilder sb in lists)
            {
                Append(sb, "repeat(" + count + ", ");
            }

            for (int i = 1; i < args.Count; i++)
            {
                if (args[i].IsEmpty || !item(args[i], lists))
                {
                    return false;
                }
            }

            foreach (StringBuilder sb in lists)
            {
                sb.Append(')');
            }
        }

        return true;
    }

    private static bool RepeatCount(TokenRange r)
    {
        if (r.Next(r.From) != r.To)
        {
            return false;
        }

        if (r.Kind(r.From) == CssTokenKind.Number)
        {
            return r.IsInteger(r.From) && r.Number(r.From) >= 1;
        }

        // A math function; its value is clamped to the range when it is computed.
        return r.Kind(r.From) == CssTokenKind.Function && ValueKinds.Number(r, r.From, nonNegative: false) == r.To;
    }

    // <gap-rule> = <line-width> || <line-style> || <color>
    private static bool GapRuleItem(TokenRange r, StringBuilder[] lists)
    {
        var found = new string?[3];
        int i = r.From;
        while (i < r.To)
        {
            int part = -1, end = -1;
            for (int p = 0; p < 3 && part < 0; p++)
            {
                if (found[p] is null)
                {
                    end = p switch { 0 => ValueKinds.LineWidth(r, i), 1 => ValueKinds.LineStyle(r, i), _ => ValueKinds.Color(r, i) };
                    part = end > i ? p : -1;
                }
            }

            if (part < 0)
            {
                return false;
            }

            found[part] = r.Sub(i, end).RawText();
            i = r.SkipWs(end);
        }

        for (int p = 0; p < 3; p++)
        {
            Append(lists[p], found[p] ?? RuleInitials[p]);
        }

        return true;
    }

    // <inset-value> = <length-percentage> | overlap-join. Cap and junction take a start and an end value, start and end take one value for
    // both segment ends, and rule-inset takes cap values and, after a slash, junction values that default to the cap values.
    private static bool GapInsets(TokenRange r, GapForm form, ReadOnlySpan<string> axes, Dictionary<string, Slot> slots)
    {
        var cap = new List<Slot>(2);
        var junction = new List<Slot>(2);
        List<Slot> into = cap;
        int i = r.From;
        while (i < r.To)
        {
            if (form == GapForm.Inset && r.IsDelim(i, '/') && into == cap && cap.Count > 0)
            {
                into = junction;
                i = r.SkipWs(i + 1);
                if (i >= r.To)
                {
                    return false;
                }

                continue;
            }

            int end = r.IsIdent(i, "overlap-join") ? i + 1 : ValueKinds.LengthPercentage(r, i);
            if (end <= i || into.Count == (form is GapForm.InsetStart or GapForm.InsetEnd ? 1 : 2))
            {
                return false;
            }

            bool zero = r.Kind(i) == CssTokenKind.Number;
            into.Add(zero ? new Slot { Text = "0px" } : new Slot { From = i, To = end });
            i = r.SkipWs(end);
        }

        if (cap.Count == 0)
        {
            return false;
        }

        if (junction.Count == 0)
        {
            junction = cap;
        }

        foreach (string axis in axes)
        {
            string inset = axis + "-inset-";
            switch (form)
            {
                case GapForm.Inset or GapForm.InsetCap or GapForm.InsetJunction:
                    if (form != GapForm.InsetJunction)
                    {
                        slots[inset + "cap-start"] = cap[0];
                        slots[inset + "cap-end"] = cap[cap.Count - 1];
                    }

                    if (form != GapForm.InsetCap)
                    {
                        List<Slot> j = form == GapForm.InsetJunction ? cap : junction;
                        slots[inset + "junction-start"] = j[0];
                        slots[inset + "junction-end"] = j[j.Count - 1];
                    }

                    break;
                default:
                    string side = form == GapForm.InsetStart ? "-start" : "-end";
                    slots[inset + "cap" + side] = cap[0];
                    slots[inset + "junction" + side] = cap[0];
                    break;
            }
        }

        return true;
    }

    /// <summary>
    /// The value of a gap decoration shorthand (CSS Gap Decorations 1: <c>rule</c>, <c>column-rule</c>, <c>rule-width</c>, <c>rule-break</c>,
    /// <c>rule-inset</c> and the rest), or of a scroll, view or trigger timeline shorthand, as its longhands form it, in the shortest form. The longhand texts may be specified or computed values.
    /// </summary>
    /// <param name="shorthand">A property name in lower case.</param>
    /// <param name="longhand">The value of a longhand by name; an empty string when it has none.</param>
    /// <returns>
    /// Null when <paramref name="shorthand"/> is none of those shorthands; the empty string when the longhands cannot be written with it
    /// (or one is missing, or is a CSS-wide keyword that the others do not share).
    /// </returns>
    public static string? SerializeGaps(string shorthand, Func<string, string> longhand)
    {
        ArgumentNullException.ThrowIfNull(shorthand);
        ArgumentNullException.ThrowIfNull(longhand);
        if (SerializeTimelines(shorthand, longhand) is { } timelines)
        {
            return timelines;
        }

        (GapForm form, bool column, bool row) = GapShorthand(shorthand);
        if (form == GapForm.None)
        {
            return null;
        }

        if (!(column && row))
        {
            return SerializeAxis(form, column ? "column-rule" : "row-rule", longhand);
        }

        string first = SerializeAxis(form, "column-rule", longhand);
        return first == SerializeAxis(form, "row-rule", longhand) ? first : string.Empty;
    }

    private static string SerializeAxis(GapForm form, string axis, Func<string, string> longhand)
    {
        switch (form)
        {
            case GapForm.Rule:
                return SerializeRules(longhand(axis + "-width"), longhand(axis + "-style"), longhand(axis + "-color"));
            case GapForm.WidthList:
                return longhand(axis + "-width");
            case GapForm.StyleList:
                return longhand(axis + "-style");
            case GapForm.ColorList:
                return longhand(axis + "-color");
            case GapForm.Break:
                return longhand(axis + "-break");
            case GapForm.Visibility:
                return longhand(axis + "-visibility-items");
        }

        string inset = axis + "-inset-";
        string Read(string end) => longhand(inset + end);
        string Pair(string part)
        {
            string a = Read(part + "-start"), b = Read(part + "-end");
            return a.Length == 0 || b.Length == 0 ? string.Empty : a == b ? a : a + " " + b;
        }

        switch (form)
        {
            case GapForm.InsetCap:
                return Pair("cap");
            case GapForm.InsetJunction:
                return Pair("junction");
            case GapForm.InsetStart or GapForm.InsetEnd:
            {
                string side = form == GapForm.InsetStart ? "-start" : "-end";
                string a = Read("cap" + side);
                return a == Read("junction" + side) ? a : string.Empty;
            }

            default:
            {
                string capStart = Read("cap-start"), capEnd = Read("cap-end"), junctionStart = Read("junction-start"), junctionEnd = Read("junction-end");
                if (capStart.Length == 0 || capEnd.Length == 0 || junctionStart.Length == 0 || junctionEnd.Length == 0)
                {
                    return string.Empty;
                }

                return capStart == capEnd && capStart == junctionStart && capStart == junctionEnd
                    ? capStart
                    : capStart + " " + capEnd + " / " + junctionStart + " " + junctionEnd;
            }
        }
    }

    // The three lists write one rule list when they have the same repeat notations over the same number of items.
    private static string SerializeRules(string widths, string styles, string colors)
    {
        List<(string? Count, List<string> Items)>? w = ReadGapList(widths), s = ReadGapList(styles), c = ReadGapList(colors);
        if (w is null || s is null || c is null || w.Count != s.Count || w.Count != c.Count)
        {
            return string.Empty;
        }

        var result = new StringBuilder();
        for (int e = 0; e < w.Count; e++)
        {
            if (w[e].Count != s[e].Count || w[e].Count != c[e].Count || w[e].Items.Count != s[e].Items.Count || w[e].Items.Count != c[e].Items.Count)
            {
                return string.Empty;
            }

            if (e > 0)
            {
                result.Append(", ");
            }

            if (w[e].Count is { } count)
            {
                result.Append("repeat(").Append(count).Append(", ");
            }

            for (int i = 0; i < w[e].Items.Count; i++)
            {
                if (i > 0)
                {
                    result.Append(", ");
                }

                // Initial components are left out; a rule of nothing else is written as its width.
                int before = result.Length;
                foreach ((string part, string initial) in new[] { (w[e].Items[i], "medium"), (s[e].Items[i], "none"), (c[e].Items[i], "currentcolor") })
                {
                    if (!part.Equals(initial, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Append(result.Length > before ? " " : string.Empty).Append(part);
                    }
                }

                if (result.Length == before)
                {
                    result.Append("medium");
                }
            }

            if (w[e].Count is not null)
            {
                result.Append(')');
            }
        }

        return result.ToString();
    }

    private static List<(string? Count, List<string> Items)>? ReadGapList(string text)
    {
        if (text.Length == 0 || CssWideKeywords.Detect(CssTree.ParseComponentValueList(text).Values) != CssWideKeyword.None)
        {
            return null;
        }

        TokenRange r = TokenRange.Parse(text).Trim();
        var result = new List<(string?, List<string>)>();
        foreach (TokenRange part in SplitCommas(r))
        {
            if (part.IsEmpty)
            {
                return null;
            }

            if (!part.IsFunction(part.From, "repeat"))
            {
                result.Add((null, [part.RawText()]));
                continue;
            }

            List<TokenRange> args = SplitCommas(part.Inner(part.From).Trim());
            if (args.Count < 2 || args.Exists(a => a.IsEmpty))
            {
                return null;
            }

            result.Add((args[0].RawText(), args.GetRange(1, args.Count - 1).ConvertAll(a => a.RawText())));
        }

        return result;
    }
}
