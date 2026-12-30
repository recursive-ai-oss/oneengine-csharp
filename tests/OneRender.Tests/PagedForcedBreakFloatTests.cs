using OneRender.Image;
using OneRender.Layout;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Break 3 section 3.1: what follows a forced page break starts a page, clear of the floats of the page before.</summary>
public class PagedForcedBreakFloatTests
{
    [Fact]
    public void AFloatOfTheEarlierPageIsNotBesideTheContentAfterTheBreak()
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>html,body{margin:0}.f{float:right;width:50px;height:80px}</style><div class=f></div>Text"
            + "<div style='break-before:page'><div class=f></div>Text</div>",
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(200, 100, 0, 0, 0, 0) });
        Assert.Equal(2, doc.PageCount);
    }
}

/// <summary>Fragmentation 3 section 4.1: a forced break cuts the flow it stands in, not a float that began before it and fits the page.</summary>
public class PagedForcedBreakParallelFloatTests
{
    [Theory]
    [InlineData("<div><div class=f></div><div>b</div></div><div style='break-before:page'>z</div>")]
    [InlineData("<div><div class=f></div>a<div style='break-before:page'>z</div></div>")]
    public void AFloatPushedDownByItsMarginStaysOnThePageItStartsOn(string body)
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>html,body{margin:0}.f{float:right;width:50px;height:40px;margin-top:60px;background:blue}</style>" + body,
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(200, 100, 0, 0, 0, 0) });
        var list = new DisplayList();
        doc.PaintContent(list);
        Assert.Equal(2, doc.PageCount);
        var floats = new List<(bool FirstPage, double Y)>();
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind == ItemKind.FillRect && item.Rect.Width == 50)
            {
                floats.Add((item.Rect.X < doc.GetPage(1).ContentRegion.X, item.Rect.Y));
            }
        }

        Assert.Equal([(true, 60.0)], floats);
    }
}
