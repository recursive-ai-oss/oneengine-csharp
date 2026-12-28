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
}
