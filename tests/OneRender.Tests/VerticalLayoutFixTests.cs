using OneRender.Interaction;
using OneRender.Image;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>Sizes, alignment and baselines where writing modes meet.</summary>
public class VerticalLayoutFixTests
{
    private static Rect[] Rects(string html, params string[] ids)
    {
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}</style><body>" + html,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 640, ViewportHeight = 360 });
        var found = new Rect[ids.Length];
        var stack = new Stack<Node>();
        stack.Push(page.Page.Document.DocumentElement);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            int at = Array.IndexOf(ids, node.GetAttribute("id"));
            if (at >= 0)
            {
                found[at] = page.Layout.GetBoundingClientRect(node);
            }

            for (Node child = node.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                stack.Push(child);
            }
        }

        return found;
    }

    // CSS Tables 3 section 3.4: between two insets a table stretches only when asked to, and is never smaller than it needs.
    [Theory]
    [InlineData("vertical-lr", "horizontal-tb")]
    [InlineData("horizontal-tb", "vertical-lr")]
    [InlineData("horizontal-tb", "horizontal-tb")]
    public void APositionedTableKeepsItsContentSizeBetweenInsets(string outer, string table)
    {
        Rect r = Rects(
            $"<div style='position:relative;width:200px;height:200px;writing-mode:{outer}'><table id=t style='position:absolute;inset:0;border-spacing:0;writing-mode:{table}'>"
            + "<tr><td style='padding:0;vertical-align:baseline'><div style='width:20px;height:30px'></div></td></tr></table></div>", "t")[0];
        Assert.Equal((20, 30), (r.Width, r.Height));
    }

    // Flexbox 1 section 4.5: an orthogonal item of a column has its min-content line length as its automatic minimum.
    [Fact]
    public void AnOrthogonalColumnItemShrinksBelowItsSpecifiedHeight()
    {
        Rect r = Rects(
            "<div style='display:flex;flex-direction:column;width:100px'><div id=i style='flex-basis:100px;height:200px;width:100px;writing-mode:vertical-rl'>"
            + "<div style='height:100%'></div></div></div>", "i")[0];
        Assert.Equal(100, r.Height);
    }

    // CSS Position 3 section 5.3: a box of the opposed block flow aligned away from stretch keeps its content size and is aligned by it.
    [Theory]
    [InlineData("center", 10)]
    [InlineData("end", 20)]
    public void APositionedBoxOfTheOpposedFlowIsAlignedByItsContentSize(string justify, double offset)
    {
        Rect[] r = Rects(
            "<div id=c style='writing-mode:vertical-lr;position:relative;width:40px;height:40px'>"
            + $"<div id=i style='writing-mode:vertical-rl;position:absolute;inset:0;justify-self:{justify}'><div style='width:20px;height:20px'></div></div></div>", "c", "i");
        Assert.Equal((offset, 20), (r[1].Y - r[0].Y, r[1].Height));
    }

    // CSS Inline 3 section 5: an inline block sits on its last line, or on its first under baseline-source: first.
    [Theory]
    [InlineData("first", 30)]
    [InlineData("last", 60)]
    [InlineData("auto", 60)]
    public void AVerticalInlineBlockSitsOnTheLineItsBaselineSourceNames(string source, double centre)
    {
        Rect[] r = Rects(
            "<div style='writing-mode:vertical-lr;line-height:0;font-size:20px;height:200px'><span id=s style='display:inline-block;width:20px;height:20px'></span>"
            + $"<div id=b style='display:inline-block;baseline-source:{source};font-size:30px;padding:10px;border:solid 5px'>"
            + "<div><span style='display:inline-block;width:30px;height:30px'></span></div><div><span style='display:inline-block;width:30px;height:30px'></span></div></div></div>", "s", "b");
        Assert.Equal(centre, r[0].X + 10 - r[1].X);
    }

    // CSS Align 3 section 9.1: a box with no line has its central baseline where a line of its size has it, odd em boxes included.
    [Fact]
    public void TheCentralBaselineOfALineAndOfABoxOfItsWidthAgree()
    {
        Rect[] r = Rects(
            "<div style='display:flex;writing-mode:vertical-rl;align-items:baseline'><div id=a style='line-height:100px;height:50px'>text</div>"
            + "<div id=b style='width:100px;height:50px'></div></div>", "a", "b");
        Assert.Equal(r[1].X, r[0].X);
    }

    // Box Alignment 3 section 9.1: a table among vertical lines gives its last row's baseline, as two lines of a block give their last.
    [Theory]
    [InlineData("vertical-lr", "baseline")]
    [InlineData("vertical-lr", "middle")]
    [InlineData("vertical-rl", "baseline")]
    [InlineData("vertical-rl", "middle")]
    public void AVerticalTableAlignsOnItsLastBaselineAsItsLinesDo(string writing, string cells)
    {
        const string line = "<span style='display:inline-block;width:20px;height:20px'></span>";
        Rect[] r = Rects(
            $"<div style='display:flex;width:300px;writing-mode:{writing};align-items:last baseline;line-height:0'>"
            + $"<div id=other style='font-size:40px;padding:10px'>{line}</div>"
            + $"<table id=t style='border-spacing:0'><tr style='vertical-align:{cells}'><td style='padding:0;vertical-align:{cells}'>{line}</td></tr><tr style='vertical-align:{cells}'><td style='padding:0;vertical-align:{cells}'>{line}</td></tr></table>"
            + $"<div id=b>{line}<br>{line}</div></div>", "t", "b");
        Assert.Equal(r[1].X, r[0].X);
    }
}
