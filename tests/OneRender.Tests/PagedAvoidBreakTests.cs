using System.Collections.Generic;
using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Regression tests for break-inside: avoid on pages (CSS Fragmentation 3 section 4.4) and for the canvas of a paged document.</summary>
public class PagedAvoidBreakTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0}p{height:96px;width:96px;margin:0;background:blue}.avoid{break-inside:avoid}";

    // A 2in high page area, so two of the 1in paragraphs fit on a page.
    private static (PagedDocument Document, DisplayList List) Paginate(string html)
    {
        PagedDocument doc = PagedDocument.Create(Head + html, new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(480, 288, 48, 48, 48, 48) });
        var list = new DisplayList();
        doc.PaintContent(list);
        return (doc, list);
    }

    // The top of each filled 96px square, as (page, y) in page-area coordinates.
    private static List<(int Page, int Y)> Squares(PagedDocument doc, DisplayList list)
    {
        var squares = new List<(int, int)>();
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind != ItemKind.FillRect || item.Rect.Width != 96)
            {
                continue;
            }

            int page = 0;
            while (page + 1 < doc.PageCount && item.Rect.X >= doc.GetPage(page + 1).ContentRegion.X)
            {
                page++;
            }

            squares.Add((page, (int)item.Rect.Y));
        }

        return squares;
    }

    [Fact]
    public void AnAvoidBoxInsideOneTooTallForThePageStaysWhole()
    {
        (PagedDocument doc, DisplayList list) = Paginate("</style><div class=avoid><p></p><div class=avoid><p></p><p></p></div></div>");

        Assert.Equal([(0, 0), (1, 0), (1, 96)], Squares(doc, list));
    }

    [Fact]
    public void ABoxTooTallToKeepWholeStartsAPageBeforeItIsCut()
    {
        (PagedDocument doc, DisplayList list) = Paginate("</style><div style='height:20px'></div><div class=avoid><p></p><div class=avoid><p></p><p></p></div></div>");

        Assert.Equal(3, doc.PageCount);
        Assert.Equal([(1, 0), (2, 0), (2, 96)], Squares(doc, list));
    }

    [Fact]
    public void AClippingBoxThatGrowsWithItsContentBreaksBetweenItsChildren()
    {
        (PagedDocument doc, DisplayList list) = Paginate("</style><div style='overflow:hidden'><p></p><div class=avoid><p></p><p></p></div></div>");

        Assert.Equal([(0, 0), (1, 0), (1, 96)], Squares(doc, list));
    }

    [Fact]
    public void AFloatThatAvoidsBreaksMovesToTheNextPage()
    {
        (PagedDocument doc, DisplayList list) = Paginate(".f{float:left;break-inside:avoid}</style><div style='clear:both'><p></p></div><div class=f><p></p><p></p></div>");

        Assert.Equal([(0, 0), (1, 0), (1, 96)], Squares(doc, list));
    }

    [Fact]
    public void TheCanvasIsPaintedInEachPageAreaAndNotBetweenThem()
    {
        (PagedDocument doc, DisplayList list) = Paginate("body{background:yellow}</style><div style='height:300px'></div>");

        var canvas = new List<RectF>();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Kind == ItemKind.FillRect)
            {
                canvas.Add(list[i].Rect);
            }
        }

        Assert.Equal([doc.GetPage(0).ContentRegion, doc.GetPage(1).ContentRegion], canvas);
    }

    [Fact]
    public void ColumnsOnPagesKeepUnbreakableBoxesWholeAndBreakBetweenPages()
    {
        // Multicol 1 section 7.1: balanced columns are no taller than the page, and each page holds its own row of them.
        (PagedDocument doc, DisplayList list) = Paginate("</style><div style='columns:2;column-gap:0'>"
            + "<div class=avoid><p></p><p></p></div><div class=avoid><p></p><p></p></div>"
            + "<div class=avoid><p></p><p></p></div></div>");

        Assert.Equal(2, doc.PageCount);
        // Each page is painted from the whole flow and clipped to its area.
        Assert.Equal([(0, 0), (0, 96), (0, 0), (0, 96), (1, 0), (1, 96)], Squares(doc, list).FindAll(s => s.Y is >= 0 and < 192));
    }

    [Fact]
    public void ABreakAfterAnyItemOfAFlexLineBreaksAfterTheLine()
    {
        // Flexbox section 10: forced breaks of the items belong to their line.
        (PagedDocument doc, DisplayList list) = Paginate("div{display:flex;flex-wrap:wrap;width:192px}</style><div><p style='break-after:page'></p><p></p><p></p></div>");

        Assert.Equal(2, doc.PageCount);
        Assert.Equal([(0, 0), (0, 0), (1, 0)], Squares(doc, list).FindAll(s => s.Y == 0));
    }
}
