using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests;

// HTML 15.3.2: a frame element's marginwidth and marginheight give the margins of the body it shows.
public class ContainerMarginTests
{
    private static double[] Margins(InteractivePage p)
    {
        var r = p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("t"));
        return [r.X, r.Y];
    }

    [Theory]
    [InlineData("", 100, 50)]
    [InlineData("leftmargin=3", 3, 50)]
    [InlineData("style=margin:1px", 1, 1)]
    public void TheFramesAttributesMarginTheBodyUnlessItSaysOtherwise(string body, double x, double y)
    {
        InteractivePage p = InteractivePage.Create($"<!DOCTYPE html><body {body}><div id=t>x</div>", new HtmlPageOptions(FontProviders.CreateDefault()) { ContainerMarginWidth = "100", ContainerMarginHeight = "50" });
        Assert.Equal([x, y], Margins(p));
    }

    [Fact]
    public void AChangeOfTheAttributesShows()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=t>x</div>", new HtmlPageOptions(FontProviders.CreateDefault()));
        p.SetContainerMargins("20", null);
        Assert.Equal([20, 8], Margins(p));
        p.SetContainerMargins(null, null);
        Assert.Equal([8, 8], Margins(p));
    }
}
