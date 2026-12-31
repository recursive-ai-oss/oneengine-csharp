using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Multi-column 2: a container's columns are snap areas as its <c>::column</c> style says (scroll-snap-align and scroll-margin), for
/// scrolls (CSS Scroll Snap 1) and for the column scroll markers (CSS Overflow 5 section 3.1).
/// </summary>
public class ColumnSnapTests
{
    private static InteractivePage Open(string html) =>
        InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 700, ViewportHeight = 500 });

    private const string TwoColumns = "<style>body{margin:0}#c{scroll-snap-type:both mandatory;overflow:hidden;columns:1;gap:0;column-fill:auto;"
        + "width:100px;height:100px}.snap::column{scroll-snap-align:start}div div{height:100px}</style><div id=c><div></div><div></div></div>";

    [Fact]
    public void AScrollSnapsToAColumnOnceARuleAlignsTheColumns()
    {
        InteractivePage p = Open(TwoColumns);
        p.ScrollTo(Ix.Id(p, "c"), new ScrollToOptions { Left = 51 });
        Assert.Equal(51, p.Layout.ScrollLeft(Ix.Id(p, "c")), 1);

        p.ScrollTo(Ix.Id(p, "c"), new ScrollToOptions { Left = 0 });
        p.SetAttribute(Ix.Id(p, "c"), "class", "snap");
        p.ScrollTo(Ix.Id(p, "c"), new ScrollToOptions { Left = 51 });
        Assert.Equal(100, p.Layout.ScrollLeft(Ix.Id(p, "c")), 1);
    }

    [Theory]
    [InlineData("scroll-snap-align:center", 140)]
    [InlineData("scroll-snap-align:end", 0)]
    [InlineData("scroll-snap-align:start;scroll-margin:0 0 0 30px", 250)]
    [InlineData("", 280)]
    public void AColumnMarkerAlignsItsColumnAsTheColumnStyleSays(string column, double expected)
    {
        // Five columns of 140 px in a 420 px scrollport; the third marker is clicked.
        InteractivePage p = Open("<style>body{margin:0}#c{overflow:hidden;columns:3;column-fill:auto;gap:0;width:420px;height:100px;line-height:20px;"
            + "scroll-marker-group:before}#c::scroll-marker-group{display:flex;height:50px}#c::column{" + column + "}"
            + "#c::column::scroll-marker{content:'';width:50px;height:50px}</style><div id=c><div style='height:500px'></div></div>");
        const double x = 125, y = 25;
        p.HandlePointer(Ix.Move(x, y, 1));
        p.HandlePointer(Ix.Down(x, y, 2));
        p.HandlePointer(Ix.Up(x, y, 3));
        Assert.Equal(expected, p.Layout.ScrollLeft(Ix.Id(p, "c")), 1);
    }
}
