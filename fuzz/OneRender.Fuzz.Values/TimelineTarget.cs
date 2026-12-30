using System;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneRender.Fuzz;

/// <summary>
/// Scroll and view timeline and timeline trigger values on hostile text. Two bytes pick two timeline properties, the rest is one value for each, split at the
/// first newline, which also serve as keyframe selectors and script timeline offsets. A page with a scroller, a view subject and animations takes them from its style sheet and inline style, then ticks and
/// scrolls; the same text goes to the script entry points that parse a range or an inset. Computed values must serialize, and only
/// argument exceptions may leave those entry points.
/// </summary>
internal static class TimelineTarget
{
    private static readonly string[] Props =
    [
        "animation-timeline", "animation-range", "animation-range-start", "animation-range-end", "scroll-timeline", "scroll-timeline-name",
        "scroll-timeline-axis", "view-timeline", "view-timeline-name", "view-timeline-axis", "view-timeline-inset", "timeline-scope", "animation",
        "animation-trigger", "timeline-trigger", "timeline-trigger-name", "timeline-trigger-source", "timeline-trigger-activation-range",
        "timeline-trigger-active-range", "timeline-trigger-range", "trigger-scope",
    ];

    public static void Run(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
        {
            return;
        }

        string raw = Encoding.UTF8.GetString(data[2..]);
        int cut = raw.IndexOf('\n', StringComparison.Ordinal);
        string first = cut < 0 ? raw : raw[..cut];
        string second = cut < 0 ? raw : raw[(cut + 1)..];
        string a = Props[data[0] % Props.Length], b = Props[data[1] % Props.Length];
        string css = "@keyframes k{from{opacity:0}to{opacity:1;width:50px}}"
            + "#s{overflow:scroll;height:100px;scroll-timeline:--s block}#v{height:50px;view-timeline:--v;animation:k 1s linear;animation-timeline:--v}"
            + "#t{animation:k linear;animation-timeline:scroll(nearest)}#u{animation:r linear both;animation-timeline:view();animation-range:entry 10% exit 90%}"
            + "@keyframes r{" + first + "{opacity:0}" + second + "{opacity:1}entry 0%,exit 100%{left:1px}50%{left:2px}}"
            + "#v{timeline-trigger:--g view() contain}#t,#u{animation-trigger:--g play-forwards play-backwards}"
            + "#v{" + a + ":" + first + "}#t{" + b + ":" + second + "}#s{" + a + ":" + second + "}body{" + b + ":" + first + "}";
        string html = "<style>" + css + "</style><div id=s><div style='height:300px'></div><div id=v>v</div><div id=t>t</div><div id=u>u</div>"
            + "<div style='height:300px'></div></div>";

        InteractivePage p;
        try
        {
            p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200 }, new InteractionOptions { AnimationStartTime = 0 });
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return;
        }

        Node s = p.Page.Document.GetElementById("s");
        Node v = p.Page.Document.GetElementById("v");
        Serialize(p, "v");
        Serialize(p, "t");
        Serialize(p, "s");
        p.Advance(16);
        p.ScrollTo(s, new ScrollToOptions { Top = 250 });
        p.Advance(32);
        if (!v.IsNull)
        {
            try
            {
                PageTimeline view = p.CreateViewTimeline(v, TimelineAxis.Block, first);
                _ = view.CurrentTime;
                _ = view.StartOffset;
                _ = view.EndOffset;
            }
            catch (ArgumentException)
            {
            }
        }

        foreach (PageAnimation animation in p.GetAnimations())
        {
            try
            {
                animation.RangeStart = first;
                animation.RangeEnd = second;
            }
            catch (ArgumentException)
            {
            }

            _ = animation.RangeStart;
            _ = animation.RangeEnd;
            _ = animation.CurrentTime;
        }

        if (!v.IsNull)
        {
            RangeKeyframes(p, v, first, second);
        }

        p.ScrollTo(s, new ScrollToOptions { Top = 0 });
        p.Advance(48);
    }

    private static void RangeKeyframes(InteractivePage p, Node v, string first, string second)
    {
        try
        {
            PageTimeline view = p.CreateViewTimeline(v);
            _ = view.TryGetRange(first, out _, out _);
            PageAnimation a = p.Animate(v, [new AnimationKeyframe { TimelineOffset = first }.Set("opacity", "0"), new AnimationKeyframe { TimelineOffset = second }.Set("opacity", "1")],
                new AnimationTiming { Duration = 100 });
            _ = a.GetKeyframes();
            a.PlaceTimelineKeyframes(view, first.Length, second.Length);
            _ = a.GetKeyframes();
            a.PlaceTimelineKeyframes(null, 0, 0);
            a.Timeline = view;
            _ = a.GetKeyframes();
        }
        catch (ArgumentException)
        {
        }

        foreach (PageAnimation animation in p.GetAnimations())
        {
            _ = animation.GetKeyframes();
        }
    }

    private static void Serialize(InteractivePage p, string id)
    {
        Node n = p.Page.Document.GetElementById(id);
        if (n.IsNull)
        {
            return;
        }

        // An element with no styled node has no computed values.
        var styled = p.Page.Styled.FindBySource(n.Index);
        if (styled.IsNull)
        {
            return;
        }

        ComputedValues v = styled.Values;
        for (PropertyId property = PropertyId.AnimationTimeline; property <= PropertyId.TriggerScope; property++)
        {
            _ = ComputedValueText.Get(property, v);
        }
    }
}
