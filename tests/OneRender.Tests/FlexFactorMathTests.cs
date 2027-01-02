using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// CSS Values 4 section 10.9: a math function out of range is clamped, so calc(-1) is a flex factor of zero and not an invalid value.
public class FlexFactorMathTests
{
    [Fact]
    public void ANegativeMathFactorIsClampedToZero()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0'><div style='display:flex;width:300px'><div id=i style='flex:calc(-1) calc(-1) 0;width:50px'></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(0, p.Layout.OffsetWidth(Ix.Id(p, "i")));
    }
}
