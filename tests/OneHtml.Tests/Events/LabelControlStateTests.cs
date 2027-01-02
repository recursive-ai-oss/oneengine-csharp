using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

public class LabelControlStateTests
{
    [Fact]
    public void A_query_on_the_live_tree_gives_a_labels_control_its_hover_and_active_state()
    {
        MutableDocument d = EV.Doc("<label id=l for=c>x</label><input id=c type=checkbox>");
        MutableNode label = EV.In(d, "l"), control = EV.In(d, "c");
        d.ActiveElement = label;
        d.HoverElement = label;
        Assert.True(control.Matches(":active:hover"));
    }

    [Fact]
    public void The_click_a_label_passes_on_names_the_same_pointer()
    {
        MutableDocument d = EV.Doc("<label id=l for=c>x</label><input id=c>");
        var seen = new List<(int, string, bool)>();
        EV.In(d, "c").SetEventHandler("click", e => seen.Add((((PointerEvent)e).PointerId, ((PointerEvent)e).PointerType, ((PointerEvent)e).IsPrimary)));
        EventDispatcher.Dispatch(EV.In(d, "l"), new PointerEvent("click", bubbles: true, cancelable: true) { PointerId = 1, PointerType = "mouse", IsPrimary = true });
        Assert.Equal([(1, "mouse", true)], seen);
    }
}
