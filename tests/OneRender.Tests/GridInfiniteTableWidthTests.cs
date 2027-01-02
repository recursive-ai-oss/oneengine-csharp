using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// A table with percentage columns has no max-content width a grid track could take: the track gets its min-content width.
public class GridInfiniteTableWidthTests
{
    [Fact]
    public void AMaxContentColumnIsNotSizedToATablesUnboundedWidth()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0'><div style='display:grid;grid-template-columns:max-content;width:100px'><div id=i>"
            + "<table cellpadding=0 cellspacing=0><tr><td style='width:100%'><div style='width:10px'></div></td><td><div style='width:10px'></div></td></tr></table></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(20, p.Layout.OffsetWidth(Ix.Id(p, "i")));
    }
}
