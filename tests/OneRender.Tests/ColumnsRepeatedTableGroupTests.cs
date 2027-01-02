using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Table header and footer groups repeated in the columns a table is broken across (CSS Tables 3 section 9.1).</summary>
public class ColumnsRepeatedTableGroupTests
{
    private const string Group = "break-inside:avoid'><div style='height:20px'></div></div>";

    [Fact]
    public void ColumnsHoldingOnlyCaptionsKeepNoRoomForAHeaderOrFooter()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:4;column-fill:auto;column-gap:0;width:100px;height:100px'><div style='display:table'>"
            + "<div id=top style='display:table-caption;height:150px'></div>"
            + "<div id=h style='display:table-header-group;" + Group + "<div style='width:25px;height:20px'></div>"
            + "<div id=f style='display:table-footer-group;" + Group
            + "<div id=bottom style='display:table-caption;caption-side:bottom;height:150px'></div></div></div>");

        // The first column is all caption, as is the last; the header and footer are in the two between.
        Assert.Equal(100, l.Pieces("top")[0].Height, 2);
        Assert.Equal(2, l.Pieces("h").Length);
        Assert.Equal(2, l.Pieces("f").Length);
        Assert.Equal(100, l.Pieces("bottom")[^1].Height, 2);
    }

    [Fact]
    public void ARowTallerThanTheColumnStaysBelowTheRepeatedHeader()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-fill:auto;column-gap:0;width:100px;height:100px'><div style='display:table;width:100%'>"
            + "<div style='display:table-header-group;" + Group
            + "<div id=a style='contain:size;height:100px'></div><div id=b style='contain:size;height:100px'></div></div></div>");

        Rect a = Assert.Single(l.Pieces("a"));
        Rect b = Assert.Single(l.Pieces("b"));
        Assert.Equal(a.Y, b.Y, 2);
        Assert.Equal(a.X + 50, b.X, 2);
    }

    [Fact]
    public void ATableInAMulticolThatIsItselfInColumnsRepeatsItsGroups()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:3;column-fill:auto;column-gap:0;width:300px;height:100px'>"
            + "<div style='columns:1;column-fill:auto;height:250px'><div style='display:table'>"
            + "<div id=h style='display:table-header-group;" + Group + "<div style='height:130px'></div>"
            + "<div id=f style='display:table-footer-group;" + Group + "</div></div></div>");

        Assert.Equal(3, l.Pieces("h").Length);
        Assert.Equal(3, l.Pieces("f").Length);
    }
}
