using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Safe alignment of an absolutely positioned flex child at its static position (CSS Box Alignment 3 section 4.4).</summary>
public class SafeStaticPositionTests
{
    [Theory]
    [InlineData("row", "box div [0, 0, 70 x 70]")]
    [InlineData("column", "box div [0, 0, 70 x 70]")]
    public void AnOverflowingSafeCenteredChildStartsAtTheStartEdge(string direction, string expected)
    {
        string doc = "<!DOCTYPE html><style>body{margin:0}section{display:flex;position:relative;width:50px;height:50px;flex-direction:" + direction
            + ";justify-content:safe center}div{position:absolute;width:70px;height:70px;align-self:safe center}</style><section><div></div></section>";
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        Assert.Contains(expected, page.Page.Fragments.Dump());
    }

    // The containing block is an ancestor 200px wide and the 50px flex container sits 125px into it, so the static-position rectangle of a
    // centred child is centred 150px in and reaches 50px to either side inside the containing block (CSS Position 3 section 3.5.1).
    [Theory]
    [InlineData("flex-direction:column", "width:120px;align-self:safe center", 100)]
    [InlineData("flex-direction:column", "width:80px;align-self:safe center", 110)]
    [InlineData("flex-direction:column", "width:220px;align-self:safe end", 0)]
    [InlineData("flex-direction:column", "width:220px;align-self:center", 40)]
    [InlineData("flex-direction:column;writing-mode:vertical-rl", "width:220px;align-self:safe center", 0)]
    public void ASafeChildFallsBackInsideTheInsetModifiedContainingBlock(string flex, string child, double left)
    {
        string doc = "<!DOCTYPE html><style>body{margin:0}main{position:relative;width:200px;height:50px}section{display:flex;width:50px;height:50px;margin-left:125px;"
            + flex + "}div{position:absolute;height:30px;" + child + "}</style><main><section><div id=t></div></section></main>";
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 200 });
        Assert.Equal(left, page.Layout.GetBoundingClientRect(Ix.Id(page, "t")).X);
    }
}
