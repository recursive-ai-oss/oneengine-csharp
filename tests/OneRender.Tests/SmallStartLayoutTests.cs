using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// The layout engine's stacks start small and its column cutter is made by the first multi-column box.
public class SmallStartLayoutTests
{
    private static InteractivePage Open(string body, out MutableDocument document)
    {
        document = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:14px/20px sans-serif}.f{display:flex;flex-direction:column}</style><body>" + body);
        return InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
    }

    [Fact]
    public void DeepBlocksAndNestedFlexContainersAreLaidOut()
    {
        string deep = string.Concat(Enumerable.Repeat("<div style='padding-top:1px'>", 100)) + "<div id=leaf style='height:5px'></div>" + string.Concat(Enumerable.Repeat("</div>", 100));
        string items = string.Concat(Enumerable.Repeat("<div style='height:2px'></div>", 20));
        string flex = "<div class=f>" + items + "<div class=f>" + items + "<div class=f>" + items + "<div id=last style='height:3px'></div></div></div></div>";
        InteractivePage page = Open(deep + flex, out MutableDocument document);

        Assert.Equal(100, page.GetBoundingClientRect(document.GetElementById("leaf")).Y);
        Assert.Equal(105 + 120, page.GetBoundingClientRect(document.GetElementById("last")).Y);
    }

    [Fact]
    public void ColumnsGivenToALaidOutPageAreCut()
    {
        InteractivePage page = Open("<div id=c><div style='height:40px'></div><div id=second style='height:40px'></div></div>", out MutableDocument document);
        Assert.Equal(40, page.GetBoundingClientRect(document.GetElementById("second")).Y);

        document.GetElementById("c").SetAttribute("style", "column-count:2;column-gap:0");

        Assert.Equal((200.0, 0.0), ((double)page.GetBoundingClientRect(document.GetElementById("second")).X, (double)page.GetBoundingClientRect(document.GetElementById("second")).Y));
    }
}
