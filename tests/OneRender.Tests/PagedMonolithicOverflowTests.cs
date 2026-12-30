using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Break 3 section 4.1: monolithic content taller than a page runs over pages of their full size; repeated table groups are drawn over it.</summary>
public class PagedMonolithicOverflowTests
{
    private static List<(int Page, double Y, double Height)> Boxes(string body, double width, out int pages)
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>html,body{margin:0}thead,tfoot,.head,.foot{break-inside:avoid}.head{display:table-header-group}.foot{display:table-footer-group}"
            + ".row{display:table-row}</style>" + body,
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(200, 100, 0, 0, 0, 0) });
        var list = new DisplayList();
        doc.PaintContent(list);
        pages = doc.PageCount;
        var boxes = new List<(int, double, double)>();
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind != ItemKind.FillRect || item.Rect.Width != width)
            {
                continue;
            }

            int page = 0;
            while (page + 1 < doc.PageCount && item.Rect.X >= doc.GetPage(page + 1).ContentRegion.X)
            {
                page++;
            }

            boxes.Add((page, item.Rect.Y, item.Rect.Height));
        }

        return boxes;
    }

    [Fact]
    public void ARowNoPageHoldsBelowTheHeaderStaysAndTheNextRowStartsBelowTheHeader()
    {
        var rows = Boxes("<div style='display:table'><div class=head><div style='height:20px'></div></div>"
            + "<div class=row><div style='height:90px;contain:size'></div></div>"
            + "<div class=row><div style='height:10px;width:30px;background:blue'></div></div></div>", 30, out int pages);
        Assert.Equal(2, pages);
        Assert.Equal([(1, 20.0, 10.0)], rows);
    }

    [Fact]
    public void ClonedBordersDoNotShortenPagesFilledByMonolithicOverflow()
    {
        var borders = Boxes("<div style='box-decoration-break:clone;height:225px;width:40px;border:solid black;border-width:10px 0'>"
            + "<div style='contain:size;width:20px;height:480px;background:yellow'></div></div>", 20, out int pages);
        Assert.Equal(5, pages);
        Assert.Equal([(0, 10.0, 90.0), (1, 0.0, 100.0), (2, 0.0, 100.0), (3, 0.0, 100.0), (4, 0.0, 90.0)], borders);
    }

    [Fact]
    public void ABoxPlacedFromThePageBottomKeepsItsPageAcrossAForcedBreak()
    {
        var foot = Boxes("<div style='position:absolute;bottom:-100px;width:40px;height:10px;background:blue'></div>"
            + "<div style='height:175px'></div><div style='break-before:page'>z</div>", 40, out int pages);
        Assert.Equal(3, pages);
        Assert.Equal([(1, 90.0, 10.0)], foot);
    }

    [Theory]
    [InlineData("<div style='position:absolute;overflow-y:clip;contain:size;width:40px;height:400px;background:blue'></div>a")]
    [InlineData("<div style='position:absolute;top:0;contain:size;width:40px;height:400px;background:blue'></div>a")]
    [InlineData("<div style='position:absolute;top:0;overflow:clip;contain:size;width:40px;height:200px;background:blue'></div>a<div style='break-before:page;height:50px'>b</div>")]
    public void APositionedBoxTakesThePagesItReachesAndNoMore(string body)
    {
        var boxes = Boxes(body, 40, out int pages);
        Assert.Equal(body.Contains("break-before") ? 2 : 4, pages);
        Assert.Equal(pages, boxes.Count);
    }

    [Fact]
    public void AFixedBoxInsideAnOffsetBoxStillRepeats()
    {
        var marks = Boxes("<div style='height:250px'>a</div><div style='position:absolute;bottom:-100px'><div style='position:fixed;top:0;width:40px;height:10px;background:blue'></div>b</div>", 40, out int pages);
        Assert.Equal(pages, marks.Count);
        Assert.True(pages >= 3);
    }
}
