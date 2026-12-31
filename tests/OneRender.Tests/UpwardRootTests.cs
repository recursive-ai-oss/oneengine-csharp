using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A root whose lines run upward starts at the bottom of the initial containing block, and scrolls upward from there.</summary>
public class UpwardRootTests
{
    private const string Body = "<body><div id=d style='width:100px;height:100px'></div><div id=a style='position:absolute;top:10px;left:30px;width:20px;height:20px'></div>"
        + "<div id=f style='position:fixed;bottom:10px;left:60px;width:20px;height:20px'></div>";

    [Theory]
    [InlineData("writing-mode:vertical-lr;direction:rtl")]
    [InlineData("writing-mode:vertical-rl;direction:rtl")]
    [InlineData("writing-mode:sideways-lr")]
    public void TheRootStandsOnTheBottomEdgeAndWhatTheViewportHoldsStaysPut(string mode)
    {
        foreach (int height in new[] { 300, 900 })
        {
            InteractivePage p = Ix.Page(Body, 400, 600, "html{" + mode + ";height:" + height + "px;margin-bottom:20px}");
            Assert.Equal(580 - 100, Y(p, "d"));
            Assert.Equal(10, Y(p, "a"));
            Assert.Equal(570, Y(p, "f"));
            // What does not fit is reached with negative offsets.
            p.ScrollViewport(new ScrollToOptions { Top = -5000 });
            Assert.Equal(height == 900 ? 580 - 100 + 320 : 480, Y(p, "d"));
        }
    }

    [Fact]
    public void ARootThatGrowsStaysOnTheBottomEdge()
    {
        InteractivePage p = Ix.Page(Body, 400, 600, "html{writing-mode:vertical-lr;direction:rtl;height:300px}");
        p.SetAttribute(p.Page.Document.DocumentElement, "style", "height:900px");
        Assert.Equal(500, Y(p, "d"));
        Assert.Equal(10, Y(p, "a"));
    }

    private static double Y(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Y;
}
