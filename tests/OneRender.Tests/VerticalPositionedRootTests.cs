using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>A positioned root element with a vertical writing mode: it has a fragment of its own before its content is measured.</summary>
public class VerticalPositionedRootTests
{
    [Theory]
    [InlineData("position:absolute;writing-mode:vertical-rl")]
    [InlineData("position:fixed;writing-mode:vertical-lr")]
    [InlineData("position:absolute;writing-mode:sideways-lr;display:grid")]
    [InlineData("position:absolute;writing-mode:vertical-rl;display:flex")]
    [InlineData("position:absolute;writing-mode:vertical-rl;display:table")]
    public void LaysOut(string style)
    {
        string html = "<!DOCTYPE html><style>html{" + style + "}body{margin:0}</style><body><div style='width:30px;height:20px'></div>x";
        var boxes = GeometryProbe.LayOut(html, null, null, 800, 600, FontProviders.ForCurrentThread());
        Assert.Contains(boxes, b => b.Width == 30 && b.Height == 20);
    }

    // A positioned box sits in no line, so a replaced one is placed as any other box (CSS Writing Modes 4 section 7.1).
    [Theory]
    [InlineData("canvas")]
    [InlineData("img")]
    [InlineData("div")]
    public void APositionedBoxInVerticalLrSitsAtItsLeftOffset(string tag)
    {
        string html = "<!DOCTYPE html><style>body{margin:0}#c{position:relative;writing-mode:vertical-lr;width:100px;height:50px}" +
            "#t{position:absolute;left:5px;top:3px;width:30px;height:20px}</style><div id=c><" + tag + " id=t></" + tag + ">";
        var boxes = GeometryProbe.LayOut(html, null, null, 800, 600, FontProviders.ForCurrentThread());
        var t = Assert.Single(boxes, b => b.Width == 30 && b.Height == 20);
        Assert.Equal((5d, 3d), (t.X, t.Y));
    }
}
