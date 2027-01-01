using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// SVG 2 section 5.6: animations and transitions run on the elements of a use instance apart from those on the elements it was made from.
public class SvgUseInstanceMotionTests
{
    private static InteractivePage Open(string rule, out MutableDocument document)
    {
        document = MutableDocument.Parse(
            "<!DOCTYPE html><style>use{font-size:40px}g{font-size:120px}" + rule + "</style>" +
            "<svg width=300 height=150><use id=u href='#t'/><g><text id=t x=10 y=100>Hello!</text></g></svg>");
        return InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
    }

    private static double Width(InteractivePage page, MutableDocument document, string id) => page.GetBoundingClientRect(document.GetElementById(id)).Width;

    // The same page at rest with the use and the group at the sizes the effects should show.
    private static (double Use, double Text) Sized(int use, int group)
    {
        InteractivePage page = Open("#u{font-size:" + use + "px}g{font-size:" + group + "px}", out MutableDocument document);
        return (Width(page, document, "u"), Width(page, document, "t"));
    }

    [Fact]
    public void AnAnimationInAnInstanceStartsFromTheInstancesOwnValue()
    {
        InteractivePage page = Open("@keyframes a{to{font-size:80px}}text{animation:a 100s steps(2,start)}", out MutableDocument document);
        page.Advance(16);
        page.Advance(32);

        // 40px inherited from the use in the instance, 120px from the group where the text stands: each half way to 80px.
        (double use, double text) = Sized(60, 100);
        Assert.Equal((use, text), (System.Math.Round(Width(page, document, "u"), 5), System.Math.Round(Width(page, document, "t"), 5)));
        Assert.Equal(text, Width(page, document, "t"), 1);
    }

    [Fact]
    public void ATransitionInAnInstanceStartsFromTheInstancesOwnValue()
    {
        InteractivePage page = Open("text{transition:font-size 100s steps(2,start)}", out MutableDocument document);
        page.Advance(16);
        document.GetElementById("t").SetAttribute("style", "font-size:80px");
        page.Advance(32);
        page.Advance(48);

        (double use, double text) = Sized(60, 100);
        Assert.Equal((use, text), (System.Math.Round(Width(page, document, "u"), 5), System.Math.Round(Width(page, document, "t"), 5)));
        Assert.Equal(text, Width(page, document, "t"), 1);
    }

    [Fact]
    public void AnInstanceThatStopsMovingOrGoesAwayLeavesNothingBehind()
    {
        InteractivePage page = Open("@keyframes a{to{font-size:80px}}text{animation:a 100s steps(2,start)}", out MutableDocument document);
        page.Advance(16);
        document.GetElementById("t").SetAttribute("style", "animation:none");
        page.Advance(32);
        page.Advance(48);

        (double use, double text) = Sized(40, 120);
        Assert.Equal((use, text), (System.Math.Round(Width(page, document, "u"), 5), System.Math.Round(Width(page, document, "t"), 5)));

        document.GetElementById("t").SetAttribute("style", "");
        page.Advance(64);
        document.GetElementById("u").Remove();
        page.Advance(80);
        page.Advance(96);
        Assert.True(Width(page, document, "t") > 0);
    }
}
