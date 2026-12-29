using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>The rendered legend and the anonymous content box of a fieldset (HTML Standard §15.3.13).</summary>
public class FieldsetContentBoxTests
{
    private static InteractivePage Page(string body) =>
        InteractivePage.Create("<!doctype html><style>body{margin:0}fieldset{margin:0;padding:0;border:10px solid}legend{padding:0}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 400, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });

    private static Layout.Rect Of(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Theory]
    // A legend taller than the border takes its own height; a shorter one is centred on the border.
    [InlineData("<legend id=a style='height:30px'></legend>", 0, 30)]
    [InlineData("<legend id=a style='height:4px'></legend>", 3, 4)]
    // Its margins add to the room it takes, but its border box does not end above the border's inner edge.
    [InlineData("<legend id=a style='height:20px;margin-top:5px'></legend>", 5, 20)]
    [InlineData("<legend id=a style='height:20px;margin-top:-30px'></legend>", -10, 20)]
    public void TheLegendSitsOnTheTopBorder(string legend, double y, double height)
    {
        Layout.Rect r = Of(Page("<fieldset>" + legend + "</fieldset>"), "a");
        Assert.Equal((y, height), (r.Y, r.Height));
    }

    [Theory]
    // Percentage heights in the content box leave out what the legend takes of a definite height.
    [InlineData("height:100px", "<legend style='height:30px'></legend><div id=a style='height:100%'></div>", 30, 80)]
    // Content written before the legend comes after it.
    [InlineData("", "<div id=a style='height:5px'></div><legend style='height:30px'></legend>", 30, 5)]
    // The padding is the content box's, so a percentage is of the room inside it, and the legend is held in by it too.
    [InlineData("padding:6px", "<legend style='height:30px'></legend><div id=a style='height:5px'></div>", 36, 5)]
    public void TheContentBoxHoldsTheRest(string style, string body, double y, double height)
    {
        Layout.Rect r = Of(Page("<fieldset style='" + style + "'>" + body + "</fieldset>"), "a");
        Assert.Equal((y, height), (r.Y, r.Height));
    }

    [Fact]
    public void OverflowScrollsTheContentBoxAndReportsTheFieldsetsOwnValues()
    {
        InteractivePage p = Page("<fieldset id=f style='overflow:auto;height:50px;padding:5px;display:grid'><legend style='height:30px'></legend><div style='height:200px'></div></fieldset>");
        Assert.True(p.ScrollElementTo(Ix.Id(p, "f"), 0, 40));
        Assert.Equal(40, p.Layout.ScrollTop(Ix.Id(p, "f")));
        Assert.Equal("auto", p.GetResolvedValue(Ix.Id(p, "f"), "overflow-y"));
        Assert.Equal("grid", p.GetResolvedValue(Ix.Id(p, "f"), "display"));
        Assert.Equal("5px", p.GetResolvedValue(Ix.Id(p, "f"), "padding-top"));
    }

    [Fact]
    public void ALegendThatStartsToFloatIsNoLongerTheRenderedLegend()
    {
        InteractivePage p = Page("<style>.f{float:left}</style><fieldset><legend id=a style='height:30px;width:10px'></legend></fieldset>");
        Assert.Equal(0, Of(p, "a").Y);
        p.SetAttribute(Ix.Id(p, "a"), "class", "f");
        Assert.Equal(10, Of(p, "a").Y);
    }

    // A display: contents element generates no box, so a legend inside one is the fieldset's rendered legend.
    [Fact]
    public void AFloatedOrPositionedLegendIsPassedOverForTheNextOne()
    {
        InteractivePage p = Page("<style>.f{float:left}.p{position:absolute}legend{height:30px;width:10px}</style><fieldset><legend id=a class=f></legend><legend id=b class=p></legend><legend id=c></legend></fieldset>");
        Assert.Equal(0, Of(p, "c").Y);
        Assert.NotEqual(0, Of(p, "a").Y);
        p.SetAttribute(Ix.Id(p, "a"), "class", "");
        Assert.Equal(0, Of(p, "a").Y);
        Assert.NotEqual(0, Of(p, "c").Y);
        p.SetAttribute(Ix.Id(p, "a"), "class", "f");
        Assert.Equal(0, Of(p, "c").Y);
    }

    [Fact]
    public void ALegendInsideADisplayContentsElementSitsOnTheTopBorder()
    {
        InteractivePage p = Page("<fieldset><div style='display:contents'><legend id=a style='height:30px'></legend></div><div id=b style='height:5px'></div></fieldset>");
        Assert.Equal((0, 30), (Of(p, "a").Y, Of(p, "a").Height));
        Assert.Equal(30, Of(p, "b").Y);
    }

    // CSS Sizing 3 §5.2.1: the content box's percentage basis is the fieldset's content height, whatever its percentage padding resolves
    // to and whichever physical axis is the block axis.
    [Theory]
    [InlineData("horizontal-tb", "min-content")]
    [InlineData("horizontal-tb", "fit-content")]
    [InlineData("vertical-rl", "min-content")]
    [InlineData("vertical-lr", "max-content")]
    public void AnIntrinsicFieldsetSizesItsContentFromItsDefiniteBlockSize(string mode, string inline)
    {
        InteractivePage p = Page("<div style='writing-mode:" + mode + ";inline-size:300px'><fieldset id=f style='border:0;block-size:100px;padding-block:10%;inline-size:" + inline
            + "'><div id=a style='block-size:100%;aspect-ratio:1'></div></fieldset></div>");
        Assert.Equal((100.0, 100.0), (Of(p, "a").Width, Of(p, "a").Height));
        Assert.Equal(100, mode == "horizontal-tb" ? Of(p, "f").Width : Of(p, "f").Height);
    }
}
