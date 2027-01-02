using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// The scroll-timeline and view-timeline shorthands (Scroll-driven Animations 1) and the timeline-trigger shorthands (Animation Triggers 1 sections 3.4 to 3.7).
public static partial class Shorthands
{
    // scroll-timeline: [ <name> <axis>? ]#; view-timeline: [ <name> [ <axis> || <inset>{1,2} ]? ]# (Scroll-driven Animations 1 sections 2.3.3
    // and 3.4.4).
    private static bool NamedTimelines(TokenRange r, bool view, Dictionary<string, Slot> slots)
    {
        var names = new List<string>();
        var axes = new List<string>();
        var insets = new List<string>();
        foreach (TokenRange layer in SplitCommas(r))
        {
            List<(int From, int To)> c = Components(layer);
            if (c.Count == 0 || layer.Kind(c[0].From) != CssTokenKind.Ident)
            {
                return false;
            }

            string name = layer.IdentString(c[0].From);
            if (!name.StartsWith("--", StringComparison.Ordinal) && name.AsciiLower() != "none")
            {
                return false;
            }

            names.Add(layer.Sub(c[0].From, c[0].To).RawText());
            string? axis = null, inset = null;
            for (int k = 1; k < c.Count;)
            {
                if (axis is null && layer.Kind(c[k].From) == CssTokenKind.Ident && layer.IdentString(c[k].From).AsciiLower() is "block" or "inline" or "x" or "y")
                {
                    axis = layer.IdentString(c[k].From).AsciiLower();
                    k++;
                    continue;
                }

                if (!view || inset is not null || !Inset(layer, c[k]))
                {
                    return false;
                }

                inset = layer.Sub(c[k].From, c[k].To).RawText();
                k++;
                if (k < c.Count && Inset(layer, c[k]))
                {
                    inset += " " + layer.Sub(c[k].From, c[k].To).RawText();
                    k++;
                }
            }

            axes.Add(axis ?? "block");
            insets.Add(inset ?? "auto");
        }

        string prefix = view ? "view-timeline" : "scroll-timeline";
        slots[prefix + "-name"] = new Slot { Text = string.Join(", ", names) };
        slots[prefix + "-axis"] = new Slot { Text = string.Join(", ", axes) };
        if (view)
        {
            slots["view-timeline-inset"] = new Slot { Text = string.Join(", ", insets) };
        }

        return true;

        static bool Inset(TokenRange layer, (int From, int To) part) =>
            layer.Kind(part.From) == CssTokenKind.Ident ? layer.IdentString(part.From).AsciiLower() == "auto" : ValueKinds.LengthPercentage(layer, part.From) == part.To;
    }

    // timeline-trigger-activation-range and -active-range: [ <start> <end>? ]#.
    private static bool TriggerRange(TokenRange r, bool active, Dictionary<string, Slot> slots)
    {
        var starts = new List<string>();
        var ends = new List<string>();
        foreach (TokenRange layer in SplitCommas(r))
        {
            List<(int From, int To)> c = Components(layer);
            int k = 0;
            if (!TriggerEdges(layer, c, ref k, active, starts, ends) || k != c.Count)
            {
                return false;
            }
        }

        SetTriggerRange(active ? "timeline-trigger-active-range" : "timeline-trigger-activation-range", starts, ends, slots);
        return true;
    }

    // timeline-trigger-range: [ <activation> [ / <active> ]? ]#, and timeline-trigger: none | [ <name> <source> [ <range> ]? ]#.
    private static bool TimelineTrigger(TokenRange r, bool named, Dictionary<string, Slot> slots)
    {
        var names = new List<string>();
        var sources = new List<string>();
        List<string> activationStarts = [], activationEnds = [], activeStarts = [], activeEnds = [];
        foreach (TokenRange layer in SplitCommas(r))
        {
            List<(int From, int To)> c = Components(layer);
            int k = 0;
            bool none = false;
            if (named)
            {
                if (c.Count == 1 && layer.Kind(c[0].From) == CssTokenKind.Ident && layer.IdentString(c[0].From).AsciiLower() == "none")
                {
                    none = true;
                    k = 1;
                    names.Add("none");
                    sources.Add("none");
                }
                else if (!TriggerNameAndSource(layer, c, ref k, names, sources))
                {
                    return false;
                }
            }

            bool slash = k < c.Count && layer.Kind(c[k].From) == CssTokenKind.Delim && layer.Sub(c[k].From, c[k].To).RawText() == "/";
            if (none || (named && (k == c.Count || slash)))
            {
                activationStarts.Add("normal");
                activationEnds.Add("normal");
            }
            else if (slash || !TriggerEdges(layer, c, ref k, active: false, activationStarts, activationEnds))
            {
                return false;
            }

            if (k < c.Count)
            {
                if (layer.Kind(c[k].From) != CssTokenKind.Delim || layer.Sub(c[k].From, c[k].To).RawText() != "/")
                {
                    return false;
                }

                k++;
                if (!TriggerEdges(layer, c, ref k, active: true, activeStarts, activeEnds) || k != c.Count)
                {
                    return false;
                }
            }
            else
            {
                activeStarts.Add("auto");
                activeEnds.Add("auto");
            }
        }

        if (named)
        {
            slots["timeline-trigger-name"] = new Slot { Text = string.Join(", ", names) };
            slots["timeline-trigger-source"] = new Slot { Text = string.Join(", ", sources) };
        }

        SetTriggerRange("timeline-trigger-activation-range", activationStarts, activationEnds, slots);
        SetTriggerRange("timeline-trigger-active-range", activeStarts, activeEnds, slots);
        return true;
    }

    // [ <dashed-ident> || <source> ], the source a timeline's name, auto, none, scroll() or view(); one left out is none or auto.
    private static bool TriggerNameAndSource(TokenRange layer, List<(int From, int To)> c, ref int k, List<string> names, List<string> sources)
    {
        bool Dashed(int i) => layer.Kind(c[i].From) == CssTokenKind.Ident && layer.IdentString(c[i].From).StartsWith("--", StringComparison.Ordinal);

        bool Source(int i) => layer.Kind(c[i].From) switch
        {
            CssTokenKind.Ident => Dashed(i) || layer.IdentString(c[i].From).AsciiLower() is "auto" or "none",
            CssTokenKind.Function => layer.IdentString(c[i].From).AsciiLower() is "scroll" or "view",
            _ => false,
        };

        string? name = null, source = null;
        if (k < c.Count && Dashed(k))
        {
            name = layer.Sub(c[k].From, c[k].To).RawText();
            k++;
        }

        if (k < c.Count && Source(k))
        {
            source = layer.Sub(c[k].From, c[k].To).RawText();
            k++;
        }

        if (name is null && source is null)
        {
            return false;
        }

        names.Add(name ?? "none");
        sources.Add(source ?? "auto");
        return true;
    }

    private static void SetTriggerRange(string name, List<string> starts, List<string> ends, Dictionary<string, Slot> slots)
    {
        slots[name + "-start"] = new Slot { Text = string.Join(", ", starts) };
        slots[name + "-end"] = new Slot { Text = string.Join(", ", ends) };
    }

    // CSSOM serialization of the timeline shorthands from their longhands; null when the name is none of them, and empty when the
    // longhands' lists differ in length, which no shorthand value can say.
    private static string? SerializeTimelines(string shorthand, Func<string, string> longhand) => shorthand switch
    {
        "timeline-trigger" => SerializeTrigger(longhand),
        "timeline-trigger-activation-range" => SerializeTriggerRanges(longhand, shorthand, "normal"),
        "timeline-trigger-active-range" => SerializeTriggerRanges(longhand, shorthand, "auto"),
        "scroll-timeline" => SerializeNamedTimelines(longhand, shorthand, inset: false),
        "view-timeline" => SerializeNamedTimelines(longhand, shorthand, inset: true),
        _ => null,
    };

    // Null when a list's length is not that of the first.
    private static List<string>[]? Lists(Func<string, string> longhand, params string[] names)
    {
        var lists = new List<string>[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string value = longhand(names[i]);
            // Split by tokens: a comma escaped in a name or held in a string separates nothing.
            var list = new List<string>();
            foreach (TokenRange item in SplitCommas(TokenRange.Parse(value).Trim()))
            {
                list.Add(item.RawText());
            }

            if (value is "" or "initial" or "inherit" or "unset" or "revert" or "revert-layer" || (i > 0 && list.Count != lists[0].Count))
            {
                return null;
            }

            lists[i] = list;
        }

        return lists;
    }

    private static string SerializeTriggerRanges(Func<string, string> longhand, string name, string open)
    {
        if (Lists(longhand, name + "-start", name + "-end") is not { } l)
        {
            return string.Empty;
        }

        var items = new string[l[0].Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = RangeText(l[0][i], l[1][i], open);
        }

        return string.Join(", ", items);
    }

    // Animation Triggers 1 section 3.7: name, source and the ranges, each left out at its initial value.
    private static string SerializeTrigger(Func<string, string> longhand)
    {
        if (Lists(longhand, "timeline-trigger-name", "timeline-trigger-source", "timeline-trigger-activation-range-start",
            "timeline-trigger-activation-range-end", "timeline-trigger-active-range-start", "timeline-trigger-active-range-end") is not { } l)
        {
            return string.Empty;
        }

        var items = new string[l[0].Count];
        var parts = new List<string>(4);
        for (int i = 0; i < items.Length; i++)
        {
            string name = l[0][i], source = l[1][i];
            bool activation = l[2][i] != "normal" || l[3][i] != "normal";
            bool active = l[4][i] != "auto" || l[5][i] != "auto";
            if (name == "none" && !activation && !active && source is "auto" or "none")
            {
                items[i] = "none";
                continue;
            }

            parts.Clear();
            if (name != "none")
            {
                parts.Add(name);
            }

            if (source != "auto")
            {
                parts.Add(source);
            }

            if (activation)
            {
                parts.Add(RangeText(l[2][i], l[3][i], "normal"));
            }

            if (active)
            {
                parts.Add("/ " + RangeText(l[4][i], l[5][i], "auto"));
            }

            items[i] = string.Join(' ', parts);
        }

        return string.Join(", ", items);
    }

    // An end that the start already implies is left out.
    private static string RangeText(string start, string end, string open)
    {
        start = WithoutOffset(start, "0%", "calc(0%)");
        end = WithoutOffset(end, "100%", "calc(100%)");
        if (open == "auto" && end == "auto")
        {
            return start;
        }

        int space = start.IndexOf(' ');
        string first = space < 0 ? start : start[..space];
        bool named = first is "cover" or "contain" or "entry" or "exit" or "entry-crossing" or "exit-crossing" or "scroll";
        return (named ? end == first : end == open) ? start : start + " " + end;
    }

    // A range name's own end needs no offset.
    private static string WithoutOffset(string edge, string offset, string calc)
    {
        int space = edge.IndexOf(' ');
        return space > 0 && edge.AsSpan(space + 1) is var rest && (rest.SequenceEqual(offset) || rest.SequenceEqual(calc)) ? edge[..space] : edge;
    }

    // Scroll-driven Animations 1 sections 2.3.3 and 3.4.4: the name, then the axis and the insets where they are not the initial ones.
    private static string SerializeNamedTimelines(Func<string, string> longhand, string name, bool inset)
    {
        List<string>[]? l = inset ? Lists(longhand, name + "-name", name + "-axis", name + "-inset") : Lists(longhand, name + "-name", name + "-axis");
        if (l is null)
        {
            return string.Empty;
        }

        var items = new string[l[0].Count];
        for (int i = 0; i < items.Length; i++)
        {
            string item = l[0][i];
            if (l[1][i] != "block")
            {
                item += " " + l[1][i];
            }

            if (inset && l[2][i] is not ("auto" or "auto auto"))
            {
                string[] sides = l[2][i].Split(' ');
                item += " " + (sides is [var a, var b] && a == b ? a : l[2][i]);
            }

            items[i] = item;
        }

        return string.Join(", ", items);
    }

    // One or two edges. An omitted end repeats a start that names a range; otherwise it is `normal`, or `auto` for an active range.
    private static bool TriggerEdges(TokenRange r, List<(int From, int To)> c, ref int k, bool active, List<string> starts, List<string> ends)
    {
        if (!TriggerEdge(r, c, ref k, active, out string? startName, out string? startOffset))
        {
            return false;
        }

        string? endName = null, endOffset = null;
        if (k < c.Count && r.Kind(c[k].From) != CssTokenKind.Delim && !TriggerEdge(r, c, ref k, active, out endName, out endOffset))
        {
            return false;
        }

        if (endName is null && endOffset is null)
        {
            endName = startName is not (null or "normal" or "auto") ? startName : active ? "auto" : "normal";
        }

        starts.Add(EdgeText(startName, startOffset, "0%"));
        ends.Add(EdgeText(endName, endOffset, "100%"));
        return true;
    }

    private static bool TriggerEdge(TokenRange r, List<(int From, int To)> c, ref int k, bool active, out string? name, out string? offset)
    {
        if (active && k < c.Count && r.Kind(c[k].From) == CssTokenKind.Ident && r.IdentString(c[k].From).AsciiLower() == "auto")
        {
            name = "auto";
            offset = null;
            k++;
            return true;
        }

        return RangeEdge(r, c, ref k, out name, out offset);
    }
}
