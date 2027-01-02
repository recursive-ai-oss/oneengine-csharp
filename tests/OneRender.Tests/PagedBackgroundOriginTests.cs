using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using OneRender.Text;

namespace OneRender.Tests;

public class PagedBackgroundOriginTests
{
    // CSS Paged Media 3 section 3.1: the page background covers the sheet and is positioned in the page box, inside the margins.
    [Theory]
    [InlineData("", 20)]
    [InlineData("background-origin:border-box;", 10)]
    [InlineData("background-origin:content-box;", 25)]
    public void ThePageBackgroundImageIsPositionedInThePageBox(string origin, int at)
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>@page{size:200px 100px;margin:10px;border:10px solid blue;padding:5px;"
            + "background:linear-gradient(red,red) no-repeat;background-size:30px 30px;" + origin + "}</style><p>x</p>",
            new PagedOptions(FontProviders.CreateDefault()));
        RgbaImage image = DisplayListRasterizer.Render(doc.GetPageLayer(0)!, 200, 100);
        byte Green(int x) => image.Pixels[(((at + 29) * 200) + x) * 4 + 1];

        // The 30 px square ends 30 px past where it is positioned.
        Assert.Equal(0, Green(at + 29));
        Assert.Equal(255, Green(at + 31));
    }
}
