namespace OneRender.Style;

/// <summary>Serialization of the timeline properties (Scroll-driven Animations 1; the shortest form).</summary>
internal static partial class ComputedValueText
{
    private static readonly string[] TimelineRangeTexts = ["cover", "contain", "entry", "exit", "entry-crossing", "exit-crossing", "scroll"];
    private static readonly string[] TimelineAxisTexts = ["block", "inline", "x", "y"];

    private static string TimelineText(PropertyId id, TimelineStyle t) => id switch
    {
        PropertyId.AnimationTimeline => Join(t.Timelines, static r => TimelineRefText(r)),
        PropertyId.AnimationRangeStart => Join(t.RangeStart, static e => RangeEdgeText(e, 0)),
        PropertyId.AnimationRangeEnd => Join(t.RangeEnd, static e => RangeEdgeText(e, 100)),
        PropertyId.ScrollTimelineName => NameList(t.ScrollNames),
        PropertyId.ViewTimelineName => NameList(t.ViewNames),
        PropertyId.ScrollTimelineAxis => Join(t.ScrollAxes, static a => TimelineAxisTexts[(int)a]),
        PropertyId.ViewTimelineAxis => Join(t.ViewAxes, static a => TimelineAxisTexts[(int)a]),
        PropertyId.ViewTimelineInset => Join(t.ViewInsets, static i => InsetPairText(i.Start, i.End)),
        PropertyId.TimelineScope => ScopeText(t.Scope, t.ScopeAll),
        PropertyId.AnimationTrigger => Join(t.AnimationTriggers, static u => TriggerUseText(u)),
        PropertyId.TimelineTriggerName => NameList(t.TriggerNames),
        PropertyId.TimelineTriggerSource => Join(t.TriggerSources, static r => TimelineRefText(r)),
        PropertyId.TimelineTriggerActivationRangeStart => Join(t.ActivationStart, static e => RangeEdgeText(e, 0)),
        PropertyId.TimelineTriggerActivationRangeEnd => Join(t.ActivationEnd, static e => RangeEdgeText(e, 100)),
        PropertyId.TimelineTriggerActiveRangeStart => Join(t.ActiveStart, static e => RangeEdgeText(e, 0)),
        PropertyId.TimelineTriggerActiveRangeEnd => Join(t.ActiveEnd, static e => RangeEdgeText(e, 100)),
        _ => ScopeText(t.TriggerScope, t.TriggerScopeAll),
    };

    private static string ScopeText(string[] scope, bool all) =>
        all ? "all" : scope.Length == 0 ? "none" : Join(scope, static n => StyleComputer.AnimationNameText(n));

    private static readonly string[] TriggerActionTexts = ["none", "play", "play-once", "play-forwards", "play-backwards", "pause", "reset", "replay"];

    private static string TriggerUseText(TriggerUse u) => u.Name is null ? "none"
        : StyleComputer.AnimationNameText(u.Name) + " " + TriggerActionTexts[(int)u.Enter] + (u.Exit == TriggerAction.None ? string.Empty : " " + TriggerActionTexts[(int)u.Exit]);

    private static string NameList(string?[] names) =>
        names.Length == 0 ? "none" : Join(names, static n => n is null ? "none" : StyleComputer.AnimationNameText(n));

    private static string InsetPairText(Length start, Length end) => start.Equals(end) ? start.ToCss() : start.ToCss() + " " + end.ToCss();

    internal static string RangeEdgeText(TimelineRangeEdge e, double omitted)
    {
        if (e.Range == TimelineRangeName.Auto)
        {
            return "auto";
        }

        if (e.Range is TimelineRangeName.Normal or TimelineRangeName.Whole)
        {
            return e.Range == TimelineRangeName.Normal ? "normal" : e.Offset.ToCss();
        }

        string name = TimelineRangeTexts[e.Range - TimelineRangeName.Cover];
        return e.Offset.Kind == LengthKind.Percent && e.Offset.Value == omitted ? name : name + " " + e.Offset.ToCss();
    }

    private static string TimelineRefText(TimelineRef r)
    {
        switch (r.Kind)
        {
            case TimelineRefKind.Auto: return "auto";
            case TimelineRefKind.None: return "none";
            case TimelineRefKind.Name: return StyleComputer.AnimationNameText(r.Name!);
            case TimelineRefKind.Scroll:
            {
                string scroller = r.Scroller switch { TimelineScrollerKind.Root => "root", TimelineScrollerKind.Self => "self", _ => string.Empty };
                string axis = r.Axis == TimelineAxisKind.Block ? string.Empty : TimelineAxisTexts[(int)r.Axis];
                return "scroll(" + scroller + (scroller.Length > 0 && axis.Length > 0 ? " " : string.Empty) + axis + ")";
            }

            default:
            {
                string axis = r.Axis == TimelineAxisKind.Block ? string.Empty : TimelineAxisTexts[(int)r.Axis];
                bool auto = r.InsetStart.Kind == LengthKind.Auto && r.InsetEnd.Kind == LengthKind.Auto;
                string inset = auto ? string.Empty : InsetPairText(r.InsetStart, r.InsetEnd);
                return "view(" + axis + (axis.Length > 0 && inset.Length > 0 ? " " : string.Empty) + inset + ")";
            }
        }
    }
}
