using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

public sealed class StickySnapTests
{
    // At a device pixel ratio that puts a stuck box on a half pixel, it stays on one row wherever the page is scrolled.
    [Fact]
    public void AStuckBoxDoesNotJumpBetweenRows()
    {
        var fonts = FontProviders.CreateDefault();
        InteractivePage page = InteractivePage.Create("<style>body{margin:0}h2{position:sticky;top:50px;height:28px;margin:0;background:#123456}</style>"
            + "<div style='height:50px'></div><h2></h2><div style='height:4000px'></div>", new HtmlPageOptions(fonts) { ViewportWidth = 400, ViewportHeight = 300 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Fonts = fonts, Scroll = page.Page.Scroll, DevicePixelRatio = 1.25f };
        page.Repaint(painter, list, in options);
        float at = Top(list.Current);
        foreach (double y in new[] { 36.8, 300, 1111.2, 2500 })
        {
            page.Page.Scroll.SetViewportOffset(0, y);
            painter.PatchScroll(list);
            Assert.Equal(at, Top(list.Current), 0.01f);
        }
    }

    private static float Top(DisplayList list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Kind == ItemKind.FillRect && list[i].Rect.Height < 40)
            {
                return list[i].RootBounds.Y;
            }
        }

        return float.NaN;
    }
}
