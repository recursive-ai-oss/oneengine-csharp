using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>An element with no style yet, or no box, transitions from its <c>@starting-style</c> (CSS Transitions 2 §3.2).</summary>
public class StartingStyleTransitionTests
{
    private const string Rules = "#a{width:100px;height:10px;transition:width 1s linear} @starting-style{#a{width:0px}} #b{display:none}";

    private static InteractivePage Page(string css, string body)
    {
        string html = Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + body + "</body></html>";
        return InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
    }

    private static string Width(InteractivePage p, string id) => p.GetResolvedValue(Ix.Id(p, id), "width")!;

    [Fact]
    public void AtTheFirstStyle()
    {
        InteractivePage p = Page(Rules, "<div id=a></div>");
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("50px", Width(p, "a"));
        p.Advance(1100);
        Assert.Equal("100px", Width(p, "a"));
    }

    [Fact]
    public void WhenTheElementStartsToGenerateABox()
    {
        InteractivePage p = Page("#a{display:none} #a:target{display:block} " + Rules.Replace("#a{", "#a{color:red;", StringComparison.Ordinal) + " div:hover + #a{display:block}", "<div id=h style='height:20px'></div><div id=a></div>");
        p.Advance(0);
        p.HandlePointer(Ix.Move(10, 10, 100));
        p.Advance(100);
        p.Advance(600);
        Assert.Equal("50px", Width(p, "a"));
    }

    [Fact]
    public void NotForAnElementThatWasThereWithABox()
    {
        InteractivePage p = Page(Rules + " div:hover + #a{width:200px}", "<div id=h style='height:20px'></div><div id=a></div>");
        p.Advance(0);
        p.Advance(2000);
        p.HandlePointer(Ix.Move(10, 10, 2100));
        p.Advance(2100);
        p.Advance(2600);
        Assert.Equal("150px", Width(p, "a"));
    }

    [Fact]
    public void ALegendIsBlockifiedInItsStartingStyleToo()
    {
        InteractivePage p = Page("legend{transition:display 1s step-end allow-discrete} @starting-style{legend{display:inline}}", "<legend id=l></legend>");
        p.Advance(0);
        p.Advance(100);
        Assert.Equal("block", p.GetResolvedValue(Ix.Id(p, "l"), "display"));
    }

    [Fact]
    public void InheritsFromTheParentsAfterChangeStyle()
    {
        InteractivePage p = Page("#p,#c{transition:color 1s linear} #p{color:rgb(0,128,0)} @starting-style{#p{color:rgb(0,0,0)}} #c{color:rgb(0,255,0)} @starting-style{#c{color:inherit}}", "<div id=p><div id=c></div></div>");
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("rgb(0, 192, 0)", p.GetResolvedValue(Ix.Id(p, "c"), "color"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IsAnsweredByTheContainerSizesOfTheSameChange(bool styleChangesToo)
    {
        // The target's own style is the same under both widths of the container unless asked otherwise; only its starting style differs.
        string css = "#c{container-type:inline-size;width:100px} #t{display:none;background-color:rgb(0,255,0);transition:background-color 1s linear}"
            + " #h:hover + #c{width:400px} #h:hover + #c > #t{display:block}"
            + " @container (width > 300px){@starting-style{#t{background-color:rgb(255,255,255)}}}"
            + " @container (width < 200px){@starting-style{#t{background-color:rgb(255,0,0)}}}"
            + (styleChangesToo ? " @container (width > 300px){#t{height:7px}}" : string.Empty);
        InteractivePage p = Page(css, "<div id=h style='height:20px'></div><div id=c><div id=t></div></div>");
        p.Advance(0);
        p.HandlePointer(Ix.Move(10, 10, 100));
        p.Advance(100);
        p.Advance(600);
        Assert.Equal("rgb(128, 255, 128)", p.GetResolvedValue(Ix.Id(p, "t"), "background-color"));
    }
}
