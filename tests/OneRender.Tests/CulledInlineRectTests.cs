using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The client rectangles of an inline box that draws nothing of its own (CSSOM View section 7).</summary>
public sealed class CulledInlineRectTests
{
    [Fact]
    public void TextMovedOffTheBaselineIsNotARectangleOfTheOuterInline()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div><span id=o> <span> <sub>subscript</sub> </span> </span></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Rect sub = p.Layout.GetBoundingClientRect(md.Root.QuerySelector("sub"));
        var rects = new Rect[8];
        int n = p.Layout.GetClientRects(md.Root.QuerySelector("#o"), rects);
        Assert.InRange(n, 1, 8);
        Assert.DoesNotContain(sub, rects[..n]);
    }
}
