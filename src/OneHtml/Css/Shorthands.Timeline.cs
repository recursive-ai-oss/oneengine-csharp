using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// The timeline-trigger shorthands (Animation Triggers 1 sections 3.4 to 3.7).
public static partial class Shorthands
{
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
                else
                {
                    if (c.Count < 2 || layer.Kind(c[0].From) != CssTokenKind.Ident || !layer.IdentString(c[0].From).StartsWith("--", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    names.Add(layer.Sub(c[0].From, c[0].To).RawText());
                    sources.Add(layer.Sub(c[1].From, c[1].To).RawText());
                    k = 2;
                }
            }

            bool slash = k < c.Count && layer.Kind(c[k].From) == CssTokenKind.Delim && layer.Sub(c[k].From, c[k].To).RawText() == "/";
            if (none || (named && k == c.Count))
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

    private static void SetTriggerRange(string name, List<string> starts, List<string> ends, Dictionary<string, Slot> slots)
    {
        slots[name + "-start"] = new Slot { Text = string.Join(", ", starts) };
        slots[name + "-end"] = new Slot { Text = string.Join(", ", ends) };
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
