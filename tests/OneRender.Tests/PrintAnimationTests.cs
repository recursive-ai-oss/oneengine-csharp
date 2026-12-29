using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;

namespace OneRender.Tests;

/// <summary>Pages are printed as the document stands at the start of its timeline, animations applied.</summary>
public class PrintAnimationTests
{
    [Fact]
    public void AnimationsThatBeginAtOnceAreAppliedToElementsAndPseudoElements()
    {
        PagedDocument d = PagedDocument.Create("<!DOCTYPE html><style>@keyframes a{from,to{background-color:#00f}}html,body{margin:0;print-color-adjust:exact}div{print-color-adjust:exact}"
            + "div,div::after{width:100px;height:50px;background:#f00;animation:a 1s infinite}div::after{content:'';position:absolute;left:0;top:50px}</style><div></div>",
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new(200, 200, 0, 0, 0, 0) });
        var list = new DisplayList();
        RectF region = d.GetPage(0).ContentRegion;
        d.PaintContent(list, region.X, region.Y);
        RgbaImage image = DisplayListRasterizer.Render(list, 200, 200);
        foreach (int y in new[] { 10, 60 })
        {
            int p = ((y * 200) + 10) * 4;
            Assert.Equal((0, 0, 255), (image.Pixels[p], image.Pixels[p + 1], image.Pixels[p + 2]));
        }
    }
}
