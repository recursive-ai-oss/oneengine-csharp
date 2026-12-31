using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What the collapsing border model draws where borders meet, change along a cell's side or have no cell on one side (CSS2 §17.6.2).</summary>
public class CollapsedBorderPaintTests
{
    private const string Head = "<!DOCTYPE html><style>html,body{margin:0}table{border-collapse:collapse}td{width:40px;height:40px;padding:0}</style>";

    private const int Red = 0xff0000, Green = 0x008000, Blue = 0x0000ff, Yellow = 0xffff00, White = 0xffffff, Black = 0;

    private static Func<int, int, int> Render(string body)
    {
        var image = HtmlRender.ToImage(Head + body, new HtmlRenderOptions { Width = 200, Height = 200 });
        return (x, y) =>
        {
            int at = ((y * image.Width) + x) * 4;
            return (image.Pixels[at] << 16) | (image.Pixels[at + 1] << 8) | image.Pixels[at + 2];
        };
    }

    [Fact]
    public void AJointBetweenEqualBordersGoesToTheEarlierCell()
    {
        // Lines at 10, 70 and 130; the joint in the middle covers 60..80 both ways.
        var pixel = Render("<style>td{border:20px solid}#a{border-color:blue}#b{border-color:yellow yellow yellow red}"
            + "#c{border-color:red green green green}#d{border-color:red}</style><table><tr><td id=a><td id=b><tr><td id=c><td id=d></table>");
        Assert.All(new[] { pixel(62, 62), pixel(77, 62), pixel(62, 77), pixel(77, 77) }, c => Assert.Equal(Blue, c));
    }

    [Theory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public void TheCornersOfOneCellGoToItsBlockEndThenInlineEndThenBlockStartSides(string direction)
    {
        var pixel = Render("<table style='direction:" + direction + "'><tr><td style='border-top:16px solid red;border-right:16px solid yellow;"
            + "border-bottom:16px solid green;border-left:16px solid blue'></table>");
        int right = 16 + 40 + 2;
        Assert.Equal(direction == "ltr" ? Red : Blue, pixel(2, 2));
        Assert.Equal(direction == "ltr" ? Yellow : Red, pixel(right, 2));
        Assert.Equal(Green, pixel(2, right));
        Assert.Equal(Green, pixel(right, right));
    }

    [Fact]
    public void ABorderBesideAnEmptySlotIsDrawnAtItsFullWidth()
    {
        var pixel = Render("<style>td{border:10px solid black}</style><table><tr><td><td><tr><td></table>");
        Assert.Equal(Black, pixel(51, 80));
        Assert.Equal(Black, pixel(58, 80));
        Assert.Equal(White, pixel(61, 80));
    }

    [Fact]
    public void ASpanningCellsSideIsDrawnSegmentBySegment()
    {
        // The second column starts at 45; each row brings its own border to that line.
        var pixel = Render("<table><tr><td rowspan=2><td style='border-left:10px solid red'><tr><td style='border-left:10px solid green'></table>");
        Assert.Equal(Red, pixel(42, 20));
        Assert.Equal(Green, pixel(42, 60));
    }

    [Fact]
    public void AnOddWidthOnAHalfPixelLineIsCentredOnIt()
    {
        // The grid line is at 12.5: the 25px border runs from 0 to 25, over the first cell's red background.
        var pixel = Render("<style>table{table-layout:fixed;width:100px}td{width:auto}</style><table><tr><td style='background:red'>"
            + "<td style='width:50%;background:green;border-left:25px solid green;border-right:25px solid green'><td style='background:red'></table>");
        for (int x = 0; x < 100; x++)
        {
            Assert.Equal(Green, pixel(x, 20));
        }
    }

    [Fact]
    public void AnAbsolutelyPositionedVerticalTableKeepsItsOuterBorder()
    {
        var pixel = Render("<table style='position:absolute;left:0;top:0;writing-mode:vertical-rl'><tr><td style='border:16px solid;"
            + "border-color:red yellow green blue'></table>");
        Assert.Equal(Red, pixel(36, 2));
        Assert.Equal(Blue, pixel(2, 36));
    }

    [Theory]
    [InlineData("b", true)]
    [InlineData("d", true)]
    [InlineData("b", false)]
    [InlineData("c", false)]
    public void AnEditRepaintsTheBordersAsAFreshPageDoes(string id, bool remove)
    {
        const string Body = "<style>td{border:4px solid black}</style><table><tr><td id=a></td><td id=b></td></tr><tr><td id=c></td><td id=d></td></tr></table>";
        const string Style = "border:10px solid red";
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 };
        MutableDocument document = MutableDocument.Parse(Head + Body);
        InteractivePage live = InteractivePage.Create(document, options);
        var painter = new Painter();
        var lists = new RetainedDisplayList();
        var paint = new PaintOptions(200, 200);
        live.Repaint(painter, lists, in paint);

        MutableNode cell = Find(document.Root, id);
        if (remove)
        {
            cell.Remove();
        }
        else
        {
            cell.SetAttribute("style", Style);
        }

        live.Flush();
        live.Repaint(painter, lists, in paint);

        string edited = remove ? Body.Replace("<td id=" + id + "></td>", string.Empty) : Body.Replace("id=" + id + ">", "id=" + id + " style='" + Style + "'>");
        var fresh = new DisplayList();
        HtmlPage.Create(Head + edited, options).Paint(fresh);
        Assert.NotEqual(Body, edited);
        Assert.Equal(Pixels(fresh), Pixels(lists.Current));
    }

    [Theory]
    [InlineData("1px")]
    [InlineData("3px")]
    public void ATableSideDrawnByItsCellsEndsAtTheTablesCorner(string width)
    {
        // A cell without borders and a missing cell leave the same picture, and nothing sticks out past the table's corners (CSS2 §17.6.2).
        string head = "<style>td{border:" + width + " solid black;width:80px;height:80px}#t{border-style:none}</style><table><tr><td><td><tr><td>";
        var none = Render(head + "<td id=t></table>");
        var missing = Render(head + "</table>");
        for (int y = 0; y < 200; y++)
        {
            for (int x = 0; x < 200; x++)
            {
                Assert.True(none(x, y) == missing(x, y), $"pixel {x},{y}");
            }
        }
    }

    [Fact]
    public void ALineInsideOneOfTwoOverlappingCellsIsNoBorder()
    {
        // The second row's cell overlaps the two that span rows, which keep their columns taken for the third.
        var pixel = Render("<style>table{background:green;border:30px solid green}tr,col{border:10px solid red}td{width:20px;height:20px;border:10px solid green}"
            + "td[rowspan],td[colspan]{border:none}</style><table><col><col><col><col><tr><td><td rowspan=3><td><td rowspan=3>"
            + "<tr><td colspan=4><tr><td><td></table>");
        for (int y = 0; y < 100; y++)
        {
            for (int x = 0; x < 120; x++)
            {
                Assert.True(pixel(x, y) != Red, $"pixel {x},{y}");
            }
        }
    }

    [Fact]
    public void ASliceOfACellPaintsNoFurtherThanTheSlice()
    {
        // Columns 80 high cut the second cell, 100 high; its borders end where its column does.
        var pixel = Render("<style>td{border:10px solid black}#a{border-color:lime}</style><div style='columns:2;column-fill:auto;height:80px;width:190px'>"
            + "<table style='width:100%'><tr style='height:30px'><td id=a><tr style='height:100px'><td></table></div>");
        for (int y = 81; y < 200; y++)
        {
            for (int x = 0; x < 95; x++)
            {
                Assert.True(pixel(x, y) == White, $"pixel {x},{y}");
            }
        }
    }

    private static byte[] Pixels(DisplayList list) => DisplayListRasterizer.Render(list, 200, 200, new RasterOptions { Background = PaintColor.White }).Pixels;

    private static MutableNode Find(MutableNode node, string id)
    {
        for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element && c.GetAttribute("id") == id)
            {
                return c;
            }

            MutableNode found = Find(c, id);
            if (!found.IsNull)
            {
                return found;
            }
        }

        return default;
    }
}
