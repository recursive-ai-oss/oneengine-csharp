using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>The content keywords of flex-basis on an item whose writing mode is orthogonal to the container's.</summary>
public class FlexOrthogonalBasisTests
{
    [Theory]
    // In a row the item's width is its block size, at the line length its stretched height gives, whatever its width says.
    [InlineData("row", "min-content", "", 100)]
    [InlineData("row", "max-content", "width:300px", 100)]
    // In a column its height is its lines' length.
    [InlineData("column", "min-content", "", 50)]
    [InlineData("column", "max-content", "", 100)]
    public void AKeywordNamesASizeOfTheTurnedContent(string flow, string basis, string style, double size)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>#f{display:flex;width:75px;height:75px;flex-direction:" + flow + "}b{float:left;width:50px;height:50px}</style>"
            + "<div id=f><div id=i style='writing-mode:vertical-rl;flex:none;min-width:0;min-height:0;flex-basis:" + basis + ";" + style + "'><b></b><b></b></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var box = p.Layout.GetBoundingClientRect(Ix.Id(p, "i"));
        Assert.Equal(size, flow == "row" ? box.Width : box.Height);
    }
}
