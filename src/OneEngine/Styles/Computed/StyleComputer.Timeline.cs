using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

internal sealed partial class StyleComputer
{
    private static readonly string[] TimelineAxisWords = ["block", "inline", "x", "y"];
    private static readonly string[] TimelineScrollerWords = ["nearest", "root", "self"];
    private static readonly string[] TimelineRangeWords = ["cover", "contain", "entry", "exit", "entry-crossing", "exit-crossing"];

    // Scroll-driven Animations 1 §2 to §4 and CSS Animations 2: the timeline properties, each a comma-separated list.
    private bool ApplyTimeline(PropertyId id, ComponentValueList v)
    {
        bool applied = SetTimelineProperty(id, v);
        if (TimelineStyle.Initial.Equals(_r.Timelines))
        {
            _r.Timelines = null;
        }

        return applied;
    }

    private bool SetTimelineProperty(PropertyId id, ComponentValueList v)
    {
        if (!SplitCommas(v, out List<ComponentValue[]> segs) || segs.Count > ComputedValues.MaxMotionListItems)
        {
            return false;
        }

        int n = segs.Count;
        TimelineStyle now = _r.Timelines ?? TimelineStyle.Initial;
        switch (id)
        {
            case PropertyId.AnimationTimeline:
            {
                var list = new TimelineRef[n];
                for (int i = 0; i < n; i++)
                {
                    if (segs[i].Length != 1 || !TimelineRefOf(segs[i][0], out list[i]))
                    {
                        return false;
                    }
                }

                _r.Timelines = now with { Timelines = list };
                return true;
            }

            case PropertyId.AnimationRangeStart:
            case PropertyId.AnimationRangeEnd:
            {
                bool start = id == PropertyId.AnimationRangeStart;
                var list = new TimelineRangeEdge[n];
                for (int i = 0; i < n; i++)
                {
                    if (!RangeEdgeOf(segs[i], start, out list[i]))
                    {
                        return false;
                    }
                }

                _r.Timelines = start ? now with { RangeStart = list } : now with { RangeEnd = list };
                return true;
            }

            case PropertyId.ScrollTimelineName:
            case PropertyId.ViewTimelineName:
            {
                var list = new string?[n];
                for (int i = 0; i < n; i++)
                {
                    if (segs[i].Length != 1 || !IsIdent(segs[i][0]))
                    {
                        return false;
                    }

                    string name = segs[i][0].Token.Value;
                    if (!name.StartsWith("--", StringComparison.Ordinal))
                    {
                        if (!name.Equals("none", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        list[i] = null;
                    }
                    else
                    {
                        list[i] = name;
                    }
                }

                _r.Timelines = id == PropertyId.ScrollTimelineName ? now with { ScrollNames = list } : now with { ViewNames = list };
                return true;
            }

            case PropertyId.ScrollTimelineAxis:
            case PropertyId.ViewTimelineAxis:
            {
                var list = new TimelineAxisKind[n];
                for (int i = 0; i < n; i++)
                {
                    if (segs[i].Length != 1 || !IdentIndex(segs[i][0], TimelineAxisWords, out int k))
                    {
                        return false;
                    }

                    list[i] = (TimelineAxisKind)k;
                }

                _r.Timelines = id == PropertyId.ScrollTimelineAxis ? now with { ScrollAxes = list } : now with { ViewAxes = list };
                return true;
            }

            case PropertyId.ViewTimelineInset:
            {
                var list = new (Length, Length)[n];
                for (int i = 0; i < n; i++)
                {
                    if (segs[i].Length is < 1 or > 2 || !InsetOf(segs[i][0], out Length a))
                    {
                        return false;
                    }

                    Length b = a;
                    if (segs[i].Length == 2 && !InsetOf(segs[i][1], out b))
                    {
                        return false;
                    }

                    list[i] = (a, b);
                }

                _r.Timelines = now with { ViewInsets = list };
                return true;
            }

            case PropertyId.TimelineScope:
            {
                if (n == 1 && segs[0].Length == 1 && IsIdent(segs[0][0]))
                {
                    if (segs[0][0].Token.ValueEqualsIgnoreCase("none"))
                    {
                        _r.Timelines = now with { Scope = [], ScopeAll = false };
                        return true;
                    }

                    if (segs[0][0].Token.ValueEqualsIgnoreCase("all"))
                    {
                        _r.Timelines = now with { Scope = [], ScopeAll = true };
                        return true;
                    }
                }

                var list = new string[n];
                for (int i = 0; i < n; i++)
                {
                    if (segs[i].Length != 1 || !IsIdent(segs[i][0]) || !segs[i][0].Token.Value.StartsWith("--", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    list[i] = segs[i][0].Token.Value;
                }

                _r.Timelines = now with { Scope = list, ScopeAll = false };
                return true;
            }

            default: return false;
        }
    }

    // Takes one timeline property from another style; a style that then has only initial values keeps no object.
    private static void CopyTimelineProperty(PropertyId id, ref ComputedValues d, in ComputedValues s)
    {
        if (d.Timelines is null && s.Timelines is null)
        {
            return;
        }

        TimelineStyle to = d.Timelines ?? TimelineStyle.Initial, from = s.Timelines ?? TimelineStyle.Initial;
        to = id switch
        {
            PropertyId.AnimationTimeline => to with { Timelines = from.Timelines },
            PropertyId.AnimationRangeStart => to with { RangeStart = from.RangeStart },
            PropertyId.AnimationRangeEnd => to with { RangeEnd = from.RangeEnd },
            PropertyId.ScrollTimelineName => to with { ScrollNames = from.ScrollNames },
            PropertyId.ScrollTimelineAxis => to with { ScrollAxes = from.ScrollAxes },
            PropertyId.ViewTimelineName => to with { ViewNames = from.ViewNames },
            PropertyId.ViewTimelineAxis => to with { ViewAxes = from.ViewAxes },
            PropertyId.ViewTimelineInset => to with { ViewInsets = from.ViewInsets },
            _ => to with { Scope = from.Scope, ScopeAll = from.ScopeAll },
        };
        d.Timelines = to.Equals(TimelineStyle.Initial) ? null : to;
    }

    /// <summary>One value of <c>animation-range-start</c> or <c>-end</c> as a script gives it; false when it is none.</summary>
    internal static bool TryParseRangeEdge(string text, bool start, out TimelineRangeEdge edge)
    {
        edge = default;
        var computer = new StyleComputer();
        PropertyId id = start ? PropertyId.AnimationRangeStart : PropertyId.AnimationRangeEnd;
        if (text.Length > 256 || !computer.IsValid(id, CssTree.ParseComponentValueList(text).Values) || text.Contains(','))
        {
            return false;
        }

        TimelineStyle style = computer._r.Timelines ?? TimelineStyle.Initial;
        edge = start ? style.RangeStart[0] : style.RangeEnd[0];
        return true;
    }

    /// <summary>One item of <c>view-timeline-inset</c> as a script gives it.</summary>
    internal static bool TryParseInset(string text, out Length start, out Length end)
    {
        start = end = Length.Auto;
        var computer = new StyleComputer();
        if (text.Length > 256 || text.Contains(',') || !computer.IsValid(PropertyId.ViewTimelineInset, CssTree.ParseComponentValueList(text).Values))
        {
            return false;
        }

        (start, end) = (computer._r.Timelines ?? TimelineStyle.Initial).ViewInsets[0];
        return true;
    }

    private static string TextOfPart(ComponentValue part) =>
        part.Kind == ComponentValueKind.Function ? part.Token.Value + "(" + part.Children.Raw.ToString() + ")" : part.Raw.ToString();

    private bool LengthPercentOfPart(ComponentValue part, LengthAllow allow, out Length length) =>
        Len(CssTree.ParseComponentValueList(TextOfPart(part)).Values, allow, out length);

    private bool InsetOf(ComponentValue part, out Length length) => LengthPercentOfPart(part, LengthAllow.Percent | LengthAllow.Auto, out length);

    // none | auto | <dashed-ident> | scroll( [ <scroller> || <axis> ]? ) | view( [ <axis> || <'view-timeline-inset'> ]? )
    private bool TimelineRefOf(ComponentValue part, out TimelineRef timeline)
    {
        timeline = TimelineRef.Auto;
        if (IsIdent(part))
        {
            string name = part.Token.Value;
            if (name.StartsWith("--", StringComparison.Ordinal))
            {
                timeline = timeline with { Kind = TimelineRefKind.Name, Name = name };
                return true;
            }

            if (name.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                timeline = timeline with { Kind = TimelineRefKind.None };
                return true;
            }

            return name.Equals("auto", StringComparison.OrdinalIgnoreCase);
        }

        bool scroll = part.IsFunctionNamed("scroll");
        if (!scroll && !part.IsFunctionNamed("view"))
        {
            return false;
        }

        bool hasAxis = false, hasScroller = false;
        int insets = 0;
        var axis = TimelineAxisKind.Block;
        var scroller = TimelineScrollerKind.Nearest;
        Length start = Length.Auto, end = Length.Auto;
        foreach (ComponentValue arg in part.Children)
        {
            if (arg.Kind == ComponentValueKind.Token && arg.Token.Kind == CssTokenKind.Whitespace)
            {
                continue;
            }

            if (!hasAxis && IdentIndex(arg, TimelineAxisWords, out int a))
            {
                hasAxis = true;
                axis = (TimelineAxisKind)a;
            }
            else if (scroll && !hasScroller && IdentIndex(arg, TimelineScrollerWords, out int s))
            {
                hasScroller = true;
                scroller = (TimelineScrollerKind)s;
            }
            else if (!scroll && insets < 2 && InsetOf(arg, out Length inset))
            {
                if (insets++ == 0)
                {
                    start = end = inset;
                }
                else
                {
                    end = inset;
                }
            }
            else
            {
                return false;
            }
        }

        timeline = new TimelineRef(scroll ? TimelineRefKind.Scroll : TimelineRefKind.View, null, scroller, axis, start, end);
        return true;
    }

    // normal | <length-percentage> | <timeline-range-name> <length-percentage>?; an omitted offset is the start or the end of the range.
    private bool RangeEdgeOf(ComponentValue[] parts, bool start, out TimelineRangeEdge edge)
    {
        edge = default;
        if (parts.Length is < 1 or > 2)
        {
            return false;
        }

        if (parts.Length == 1 && IsIdent(parts[0]) && parts[0].Token.ValueEqualsIgnoreCase("normal"))
        {
            return true;
        }

        if (IdentIndex(parts[0], TimelineRangeWords, out int name))
        {
            Length offset = new(LengthKind.Percent, start ? 0 : 100);
            if (parts.Length == 2 && !LengthPercentOfPart(parts[1], LengthAllow.Percent, out offset))
            {
                return false;
            }

            edge = new TimelineRangeEdge((TimelineRangeName)((int)TimelineRangeName.Cover + name), offset);
            return true;
        }

        if (parts.Length != 1 || !LengthPercentOfPart(parts[0], LengthAllow.Percent, out Length plain))
        {
            return false;
        }

        edge = new TimelineRangeEdge(TimelineRangeName.Whole, plain);
        return true;
    }
}
