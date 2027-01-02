using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// CSS Logical 1 section 4: float: inline-start follows the containing block's direction, not the element's or an inline parent's.
public class LogicalFloatDirectionTests
{
    [Theory]
    [InlineData("<div><div id=f style='direction:rtl;float:inline-start;width:10px;height:3px'></div></div>", 0)]
    [InlineData("<div><span style='direction:rtl'><div id=f style='float:inline-start;width:10px;height:3px'></div></span></div>", 0)]
    [InlineData("<div style='direction:rtl'><span style='direction:ltr'><div id=f style='direction:ltr;float:inline-start;width:10px;height:3px'></div></span></div>", 90)]
    public void InlineStartIsTheContainingBlocks(string body, double left)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><body style='margin:0;width:100px'>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(left, p.Layout.GetBoundingClientRect(Ix.Id(p, "f")).X, 1);
    }
}
