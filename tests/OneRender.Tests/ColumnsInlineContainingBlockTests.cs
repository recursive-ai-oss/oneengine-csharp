using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Positioned boxes inside a filtered inline box that a block splits (CSS2 section 9.2.1.1, Filter Effects 1 section 5).</summary>
public class ColumnsInlineContainingBlockTests
{
    private static RgbaImage Draw(string body) => HtmlRender.ToImage(
        "<!DOCTYPE html><html><body style='margin:0'>" + body + "</body></html>", new HtmlRenderOptions { Width = 100, Height = 100 });

    private const string Green = "<div style='width:100px;height:100px;background:#008000'></div>";

    [Theory]
    [InlineData("<div style='position:fixed;top:0;left:0;width:50px;height:200px;background:#008000'></div>")]
    [InlineData("<div style='position:absolute'><div style='position:fixed;top:0;left:0;width:50px;height:200px;background:#008000'></div></div>")]
    public void TheyAreCutByTheColumnsAndPlacedByTheInlineBox(string positioned)
    {
        RgbaImage drawn = Draw("<div style='columns:2;column-fill:auto;column-gap:0;width:100px;height:100px;margin-left:-100px'><div style='height:200px'></div>"
            + "<span style='filter:blur(0px)'><div style='height:200px'></div>" + positioned + "</span></div>");
        Assert.True(drawn.Pixels.SequenceEqual(Draw(Green).Pixels));
    }

    [Fact]
    public void ABoxInANestedContainerGoesUnderTheInlineBoxBesideItsBlocks()
    {
        RgbaImage drawn = Draw("<div style='columns:2;column-fill:auto;column-gap:0;width:100px;height:100px;margin-left:-100px'><div style='height:200px'></div>"
            + "<span style='filter:blur(0px)'><div style='height:200px'></div><div style='columns:2;column-gap:0;width:50px;height:700px'>"
            + "<div style='position:relative'><div style='height:800px'></div><div style='position:absolute'><div style='height:400px'></div>"
            + "<div style='position:fixed;top:0;left:0;width:50px;height:200px;background:#008000'></div></div></div></div></span></div>");
        Assert.True(drawn.Pixels.SequenceEqual(Draw(Green).Pixels));
    }

    // The box's static position counts the offsets of the boxes inside its containing block, and the inline box's own offset moves the
    // pieces (CSS Position 3 section 3.4), so the box lands where an abspos one with the same insets from the inline box does.
    [Fact]
    public void AFixedBoxAtItsStaticPositionMovesWithTheRelativeInlineBoxOnce()
    {
        RgbaImage drawn = Draw("<div style='columns:2;column-fill:auto;column-gap:0;width:100px;height:100px;margin-top:-100px;margin-left:-150px'>"
            + "<span style='position:relative;top:100px;left:50px;filter:blur(0px)'><div style='position:relative;top:100px;left:50px'>"
            + "<div style='position:absolute'><div style='position:fixed;width:50px;height:200px;background:#008000'></div></div></div></span></div>");
        Assert.True(drawn.Pixels.SequenceEqual(Draw(Green).Pixels));
    }
}
