using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Scroll Snap 1 section 4.1.2: when the boxes snapped to before a layout can no longer be snapped together, the scroll follows one of
/// them on both axes: the focused one, else the one snapped on the block axis.
/// </summary>
public class ResnapPreferredAreaTests
{
    [Theory]
    [InlineData(false, 300, 0)]
    [InlineData(true, 0, 150)]
    public void TheScrollFollowsOneBoxOnBothAxes(bool focusTheOneBelow, double left, double top)
    {
        const string area = "position:absolute;width:50px;height:50px;scroll-snap-align:start";
        var md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'><div id=s style='width:200px;height:200px;overflow:hidden;position:relative;scroll-snap-type:both mandatory'>"
            + $"<div id=a tabindex=1 style='{area};left:150px;top:0'></div><div id=b tabindex=1 style='{area};left:0;top:150px'></div><div style='width:1000px;height:1000px'></div></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });
        if (focusTheOneBelow)
        {
            page.Focus(md.GetElementById("b"));
        }

        md.GetElementById("a").SetAttribute("style", area + ";left:300px;top:0");
        page.Flush();
        MutableNode s = md.GetElementById("s");
        Assert.Equal((left, top), (page.Layout.ScrollLeft(s), page.Layout.ScrollTop(s)));
    }
}
