using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>text-overflow in a block that has scrolled its content: the ellipsis stays at the end of the scrollport (CSS Overflow 3 §3.1).</summary>
public class ScrolledEllipsisTests
{
    [Theory]
    [InlineData("<div id=t style='width:100px;overflow:hidden;white-space:nowrap;text-overflow:ellipsis'>abcdefghijklmnopqrstuvwxyz</div>")]
    [InlineData("<textarea id=t style='width:100px;white-space:nowrap;text-overflow:ellipsis'>abcdefghijklmnopqrstuvwxyz</textarea>")]
    public void ScrollingMovesTheCutAndTheEndHasNoEllipsis(string body)
    {
        string clipped = body.Replace("text-overflow:ellipsis", "text-overflow:clip");
        double end = 1000;

        // Part of the way there is still content past the end, so the two differ; at the end there is none.
        Assert.NotEqual(Render(clipped, 20), Render(body, 20));
        Assert.Equal(Render(clipped, end), Render(body, end));
        Assert.NotEqual(Render(body, 0), Render(body, end));
    }

    private static byte[] Render(string body, double scroll)
    {
        var fonts = FontProviders.CreateDefault();
        var options = new HtmlPageOptions(fonts) { ViewportWidth = 200, ViewportHeight = 100 };
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0;font:16px Liberation Sans'>" + body);
        InteractivePage live = InteractivePage.Create(document, options);
        var painter = new Painter();
        var lists = new RetainedDisplayList();
        var paint = new PaintOptions(200, 100) { Scroll = live.Page.Scroll, Fonts = fonts };

        // Painted before the scroll as well, so a repaint that only moved the content would keep the ellipsis where it was.
        live.Repaint(painter, lists, in paint);
        Assert.Equal(scroll > 0, live.ScrollElementTo(live.Page.Document.GetElementById("t"), scroll, 0));
        live.Repaint(painter, lists, in paint);
        return DisplayListRasterizer.Render(lists.Current, 200, 100, new RasterOptions { Background = PaintColor.White }).Pixels;
    }
}
