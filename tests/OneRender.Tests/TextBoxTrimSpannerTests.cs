using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>text-box-trim</c> on a multi-column container reaches the lines of its spanners (CSS Inline 3 section 6.2).</summary>
public class TextBoxTrimSpannerTests
{
    private const string Span = "<div style='column-span:all'>x</div>";

    [Theory]
    [InlineData("x", 5)]
    [InlineData(Span + "x", 15)]
    [InlineData(Span, 5)]
    [InlineData(Span + Span, 15)]
    [InlineData(Span + "x" + Span, 25)]
    [InlineData("x" + Span + "x" + Span, 35)]
    [InlineData("x" + Span + "x" + Span + "x", 45)]
    public void TheFirstAndLastLinesAreTrimmed(string content, double height)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>#m{columns:3;text-box-trim:trim-both;font:5px/10px 'Liberation Mono';orphans:1;widows:1}</style><div id=m>" + content + "</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 300 });
        Assert.Equal(height, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height, 1.0);
    }
}
