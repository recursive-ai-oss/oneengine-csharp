using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>text-underline-offset</c> under <c>text-underline-position: from-font</c> (CSS Text Decoration 4 section 2.9).</summary>
public class UnderlineFromFontOffsetTests
{
    private static byte[] Render(string style) => HtmlRender.ToImage(
        "<!DOCTYPE html><div style='font:64px/2 serif;text-decoration:underline;" + style + "'>aaaa</div>", new HtmlRenderOptions { Width = 200, Height = 150 }).Pixels;

    [Fact]
    public void AZeroOffsetLeavesTheUnderlineWhereTheFontPutsIt() =>
        Assert.Equal(Render("text-underline-position:from-font"), Render("text-underline-position:from-font;text-underline-offset:0px"));
}
