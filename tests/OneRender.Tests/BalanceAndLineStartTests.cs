using System;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Balancing beside <c>::first-line</c>, lines that start with an end tag, and compressible controls in grids.</summary>
public class BalanceAndLineStartTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create(
        "<!DOCTYPE html><style>@font-face{font-family:h;src:url(data:font/ttf;base64," + Convert.ToBase64String(Text.TestFonts.Data("Ahem.ttf"))
        + ")}body{margin:0;font:10px/20px h}</style>" + body,
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });

    // Words of 100 px. With the first line's 60 px word spacing, balancing has to count the later lines with the normal spacing.
    [Fact]
    public void BalancingCountsOnlyTheFirstLineWithFirstLineSpacing()
    {
        InteractivePage p = Page("<style>div{width:480px;text-wrap:balance}div::first-line{word-spacing:60px}</style>"
            + "<div id=t>aaaaaaaaaa bbbbbbbbbb <span id=s>cccccccccc</span> dddddddddd eeeeeeeeee ffffffffff</div>");
        Assert.Equal(40, p.Layout.OffsetHeight(Ix.Id(p, "t")));
        Assert.Equal(25, p.Layout.GetBoundingClientRect(Ix.Id(p, "s")).Y, 0);
    }

    [Theory]
    [InlineData("<span>pp\n</span>pppp", 100)]
    [InlineData("<span style='border-right:1px solid'>pp\n</span>pppp", 100)]
    [InlineData("<span><i>pp\n</i></span>pppp", 100)]
    [InlineData("a\n<span></span>b", 100)]
    [InlineData("a\n<span>b</span>", 100)]
    public void AnEndTagAloneAtTheStartOfALineDoesNotSizeIt(string content, double height)
    {
        // The span's lines are 80 px high and the block's 20 px.
        InteractivePage p = Page("<style>div{white-space:pre;line-height:2}span{font-size:40px}</style><div id=t>" + content + "</div>");
        bool spanOnSecondLine = content.StartsWith('a');
        Assert.Equal(spanOnSecondLine ? height : 100, p.Layout.OffsetHeight(Ix.Id(p, "t")));
    }

    [Theory]
    [InlineData("<input type=range>")]
    [InlineData("<input>")]
    [InlineData("<input type=button value=abcdefghij>")]
    public void AControlWithAPercentageMaximumWidthCanBeCompressedInAGrid(string control)
    {
        InteractivePage p = Page("<style>input{margin:0;max-width:50%}#g{display:inline-grid;grid-template-columns:minmax(auto,30px)}</style><div id=g>" + control + "</div>");
        Assert.Equal(30, p.Layout.OffsetWidth(Ix.Id(p, "g")));
    }

    // A 2:1 image filling a 100 px high cell gives its column 200 px.
    [Fact]
    public void ACellHeightCarriesThroughAnImageRatioIntoItsColumn()
    {
        InteractivePage p = Page("<style>table{width:max-content;border-spacing:0}td{padding:0;height:100px}img{display:block;width:100%;height:100%}</style>"
            + "<table id=t><td><img width=40 height=20></table>");
        Assert.Equal(200, p.Layout.OffsetWidth(Ix.Id(p, "t")));
    }
}
