using System.Collections.Generic;
using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Columns filled in turn on pages (CSS Multi-column Layout 1 section 7.1).</summary>
public class PagedColumnFillTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("<div style='height:48px'></div>", 48)]
    public void ColumnsOfNoHeightOfTheirOwnAreAsTallAsTheRoomOnThePage(string lead, int used)
    {
        // Two pages of columns but for half a column, after what the lead takes of the first page's two.
        string html = "<!DOCTYPE html><style>body{margin:0}</style>" + lead + "<div style='columns:2;column-fill:auto'><div style='height:"
            + (480 - (2 * used)) + "px'></div></div><div style='height:10px;width:10px;background:blue'></div>";
        PagedDocument doc = PagedDocument.Create(html, new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(480, 288, 48, 48, 48, 48) });
        var list = new DisplayList();
        doc.PaintContent(list);

        Assert.Equal(2, doc.PageCount);
        var squares = new List<float>();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Kind == ItemKind.FillRect && list[i].Rect.Width == 10)
            {
                squares.Add((float)list[i].Rect.Y);
            }
        }

        Assert.Equal(96, Assert.Single(squares));
    }
}
