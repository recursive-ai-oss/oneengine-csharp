using OneRender.Image;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>A clip path wholly inside an ancestor's paints exactly as it does alone.</summary>
public class NestedClipPathTests
{
    private static byte[] Pixels(string body) => HtmlRender.ToImage(
        "<!DOCTYPE html><style>body{margin:8px;background:#fff}div{width:100px;height:100px;background:green;clip-path:circle(35px at 10px 10px)}" + body + "</style><div></div>",
        new HtmlRenderOptions { Width = 200, Height = 200 }).Pixels[..];

    [Fact]
    public void TheInnerEdgeIsNotMoved() => Assert.Equal(Pixels(string.Empty), Pixels("body{clip-path:circle(50% at 0 0)}"));
}
