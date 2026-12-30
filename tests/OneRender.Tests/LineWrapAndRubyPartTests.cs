using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Wrapping after spaces (CSS Text 3 section 5.1), balancing under <c>::first-line</c> and misplaced ruby parts.</summary>
public class LineWrapAndRubyPartTests
{
    private static InteractivePage Page(string body) =>
        InteractivePage.Create("<!DOCTYPE html><style>body{margin:0;font:20px/1 'Liberation Mono'}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 300 });

    private static double Top(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Y;

    [Theory]
    [InlineData("!bbb", "normal")]
    [InlineData(")bbb", "normal")]
    [InlineData("}}}", "pre-wrap")]
    [InlineData("/bbb", "pre-wrap")]
    public void ALineWrapsAfterASpaceWhateverFollows(string rest, string whiteSpace)
    {
        InteractivePage p = Page("<div style='width:7ch;white-space:" + whiteSpace + "'><span id=a>aaaa</span> <span id=b>" + rest + "</span></div>");
        Assert.Equal(Top(p, "a") + 20, Top(p, "b"), 1.0);
    }

    [Theory]
    [InlineData("1234 <span id=b> </span>567")]
    [InlineData("1234 <span id=b><i></i></span>567")]
    public void AnEmptyInlineBoxAfterASpaceStaysOnTheLineTheSpaceEnds(string content)
    {
        InteractivePage p = Page("<div style='width:5.5ch'><span id=a>12</span></div><div style='width:5.5ch'>" + content + "</div>");
        Assert.Equal(Top(p, "a") + 20, Top(p, "b"), 1.0);
    }

    [Fact]
    public void BalancingNeverAddsALineToABlockWithFirstLineSpacing()
    {
        const string Words = "This passes if this div has the exact correct breaking points";
        InteractivePage p = Page("<style>div{width:500px;font-size:12px}#t{text-wrap-style:balance}div::first-line{word-spacing:30px}</style>"
            + "<div id=g>" + Words + "</div><div id=t>" + Words + "</div>");
        Assert.Equal(p.Layout.GetBoundingClientRect(Ix.Id(p, "g")).Height, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Height);
    }

    [Theory]
    [InlineData("<span><div id=t style='display:table'>b</div></span>c")]
    [InlineData("<span><div id=t style='display:flex'>b</div></span>c")]
    public void ABlockInsideAnInlineBoxOfARubyBaseStaysOnItsLine(string content)
    {
        InteractivePage p = Page("<div><ruby><rb><span id=a>a</span>" + content + "</rb></ruby></div>");
        Assert.Equal(Top(p, "a"), Top(p, "t"), 2.0);
    }

    [Fact]
    public void AnAnnotationInsideABaseGetsARubyContainerOfItsOwn()
    {
        InteractivePage p = Page("<div style='margin-top:40px'><ruby><rb><span id=a>a</span><rt id=t>b</rt></rb></ruby></div>");
        Assert.True(Top(p, "t") < Top(p, "a"));
    }
}
