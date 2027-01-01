using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// A grid's min-height above its max-height wins when its flexible rows are sized, as it does for the box (CSS 2 section 10.7).
public class GridMinOverMaxHeightTests
{
    [Fact]
    public void FlexibleRowsFillTheMinimumHeight()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0'><div style='display:grid;grid-template-rows:1fr 4fr;width:50px;min-height:100px;max-height:60px'><div></div><div id=b></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(80, p.Layout.OffsetHeight(Ix.Id(p, "b")));
    }
}
