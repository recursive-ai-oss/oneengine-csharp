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

/// <summary>CSS Logical 1 in page margin boxes: logical sizes and margins follow the box's writing mode.</summary>
public class MarginBoxLogicalPropertyTests
{
    [Fact]
    public void LogicalSizeAndMarginsFollowTheBoxWritingMode()
    {
        PagedDocument d = PagedDocument.Create("<!DOCTYPE html><style>@page{size:300px 300px;margin:100px;@right-top{writing-mode:vertical-rl;content:'x';"
            + "font:16px/1 monospace;margin:auto;block-size:20px;inline-size:30px;background:#00f;print-color-adjust:exact}}</style><p>a</p>",
            new PagedOptions(FontProviders.CreateDefault()));
        DisplayList list = d.GetPageLayer(0)!;
        RgbaImage image = DisplayListRasterizer.Render(list, 300, 300);
        int left = 300, right = -1;
        for (int x = 0; x < 300; x++)
        {
            int p = ((110 * 300) + x) * 4;
            if (image.Pixels[p] == 0 && image.Pixels[p + 2] == 255)
            {
                left = Math.Min(left, x);
                right = Math.Max(right, x);
            }
        }

        // Auto margins centre the 20px wide box in the 100px right margin.
        Assert.Equal((240, 259), (left, right));
    }
}
