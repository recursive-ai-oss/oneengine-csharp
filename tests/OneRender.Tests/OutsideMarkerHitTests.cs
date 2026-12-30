using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Hit testing an outside <c>::marker</c>: a point anywhere in the marker's line box is the list item's (measured in Chrome with
/// <c>elementFromPoint</c>), not only one level with its text.
/// </summary>
public sealed class OutsideMarkerHitTests
{
    [Theory]
    [InlineData("list-style-type:'XXX'")]
    [InlineData("list-style-type:decimal")]
    [InlineData("list-style-type:disc")]
    [InlineData("list-style-type:'XXX';line-height:5")]
    public void TheWholeLineOfTheMarkerHitsTheItem(string style)
    {
        InteractivePage page = Ix.Page($"<ol style='padding-left:200px;margin:0'><li id=a style=\"{style}\">one<br>two</li></ol>", 600, 500,
            "li{font:20px/100px monospace}");
        Node item = Ix.Id(page, "a");

        Assert.All(new[] { 2d, 20, 50, 80, 98 }, y =>
        {
            Assert.True(page.Hits.HitTest(190, y, out HitResult hit));
            Assert.Equal("li", hit.Element.TagName);
            Assert.Equal(PseudoElementTarget.Marker, hit.PseudoElement);
            Assert.Equal(item, page.ElementFromPoint(190, y));
        });

        // The marker is beside the first line only.
        Assert.NotEqual(item, page.ElementFromPoint(190, 150));
    }

    [Fact]
    public void TheContentOfAMarkerRuleIsHitTheSameWay()
    {
        InteractivePage page = Ix.Page("<ol style='padding-left:200px;margin:0'><li id=a>one</li></ol>", 600, 500,
            "li{font:20px/100px monospace}li::marker{content:'XXX'}");

        Assert.Equal(Ix.Id(page, "a"), page.ElementFromPoint(190, 2));
        Assert.Equal(Ix.Id(page, "a"), page.ElementFromPoint(190, 98));
        Assert.NotEqual(Ix.Id(page, "a"), page.ElementFromPoint(190, 102));
    }

    [Theory]
    [InlineData("list-style-type:'XXX'")]
    [InlineData("list-style-type:disc")]
    [InlineData("list-style-type:'XXX';list-style-position:inside")]
    public void ACaretAtAPointOnTheMarkerIsAtTheStartOfTheItem(string style)
    {
        InteractivePage page = Ix.Page($"<ol style='padding-left:200px;margin:0'><li id=a style=\"{style}\">one</li></ol>", 600, 500,
            "li{font:20px/100px monospace}");

        double x = style.EndsWith("inside", StringComparison.Ordinal) ? 205 : 190;
        foreach (double y in new[] { 2d, 50 })
        {
            Assert.True(page.CaretPositionFromPoint(x, y, out Node node, out int offset));
            Assert.Equal("one", node.TextContent);
            Assert.Equal(0, offset);
        }
    }
}
