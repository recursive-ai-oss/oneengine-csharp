using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// Percentage columns that fill a table make it ask for all the room only in block flow: anywhere inside a flex container or a grid its
// max-content width is that of its content, as in Chrome.
public class FlexTableWidthTests
{
    private const string Table = "<table cellpadding=0 cellspacing=0><tr><td style='width:100%'><div style='width:10px'></div></td><td><div style='width:10px'></div></td></tr></table>";

    [Theory]
    [InlineData("<div style='display:flex;width:300px'><div id=i>" + Table + "</div><div style='width:100px;flex:none'></div></div>", 20)]
    [InlineData("<div style='display:flex;width:300px'><div><div id=i style='float:left'>" + Table + "</div></div></div>", 20)]
    [InlineData("<div style='display:grid;width:300px'><div style='width:200px'><div id=i style='float:left'>" + Table + "</div></div></div>", 20)]
    [InlineData("<div style='width:300px'><div id=i style='float:left;display:flex'><div>" + Table + "</div></div></div>", 20)]
    [InlineData("<div style='width:300px'><div id=i style='float:left'>" + Table + "</div></div>", 300)]
    public void Widths(string body, int width)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><body style='margin:0'>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(width, p.Layout.OffsetWidth(Ix.Id(p, "i")));
    }
}
