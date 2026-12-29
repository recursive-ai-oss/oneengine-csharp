using System;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

public class TextControlRangeRectTests
{
    private const string Css = "input,textarea{font:16px/20px Liberation Sans;padding:0;border:0;margin:0;width:200px;display:block}textarea{height:40px}body{margin:0}";

    [Fact]
    public void ARangeOfAFieldsValueHasOneRectanglePerLine()
    {
        InteractivePage p = Ix.Page("<input id=i value='hello world'><textarea id=t>one\ntwo\nthree</textarea>", 400, 300, Css);
        Span<Rect> rects = stackalloc Rect[8];
        Node i = Ix.Id(p, "i"), t = Ix.Id(p, "t");

        Assert.Equal(1, p.GetTextControlRangeRects(i, 6, 11, rects));
        Rect world = rects[0];
        Assert.InRange(world.Width, 30, 50);
        Assert.InRange(world.X, 30, 45);
        Assert.Equal(1, p.GetTextControlRangeRects(i, 6, 6, rects));
        Assert.Equal((world.X, 0.0), (rects[0].X, rects[0].Width));

        Assert.Equal(3, p.GetTextControlRangeRects(t, 0, 13, rects));
        Assert.Equal((20.0, 20.0), (rects[1].Y - rects[0].Y, rects[2].Y - rects[1].Y));
        p.ScrollTo(t, new ScrollToOptions { Top = 20 });
        double before = rects[1].Y;
        p.GetTextControlRangeRects(t, 4, 7, rects);
        Assert.Equal(before - 20, rects[0].Y);

        Assert.Equal(0, p.GetTextControlRangeRects(p.Page.Document.Root, 0, 1, rects));
    }
}
