using System;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Masking 1: a clip-path whose clipPath holds nothing usable, or refers to itself, clips everything away. Each document
/// draws once the reference is taken off, so its empty rendering is the clip's doing.</summary>
public class SvgEmptyClipTests
{
    private const string Shape = "<rect width='200' height='200' fill='green' clip-path='url(#c)'/>";

    [Theory]
    [InlineData("<clipPath id='c'><rect width='100' height='100' style='visibility:hidden'/></clipPath>")]
    [InlineData("<clipPath id='c'><g><rect width='100' height='100'/></g></clipPath>")]
    [InlineData("<clipPath id='c'></clipPath>")]
    [InlineData("<clipPath id='c'><circle cx='400' cy='400' r='100'/></clipPath>")]
    [InlineData("<clipPath id='d'><circle cx='400' cy='400' r='100'/></clipPath><clipPath id='c' clip-path='url(#d)'><rect width='200' height='200'/></clipPath>")]
    [InlineData("<clipPath id='c'><rect width='0' height='0'/></clipPath>")]
    public void TheClippedShapeDisappears(string definitions)
    {
        Assert.True(IsWhite(definitions + Shape));
        Assert.False(IsWhite(definitions + Shape.Replace(" clip-path='url(#c)'", string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public void AMaskWhoseContentIsClippedByItselfLeavesNothing()
    {
        const string Definitions = "<clipPath id='a'><rect width='1' height='1' clip-path='url(#c)'/></clipPath>"
            + "<clipPath id='b'><rect width='100' height='100' clip-path='url(#a)'/></clipPath>"
            + "<clipPath id='c'><rect width='1' height='1' clip-path='url(#b)'/></clipPath>"
            + "<mask id='m' x='0' y='0' width='1' height='1' maskContentUnits='objectBoundingBox'><rect width='1' height='1' clip-path='url(#c)'/></mask>";
        Assert.True(IsWhite(Definitions + "<circle r='500' mask='url(#m)'/>"));
        Assert.False(IsWhite(Definitions + "<circle r='500'/>"));
    }

    private static bool IsWhite(string content)
    {
        var document = MutableDocument.ParseXml($"<svg xmlns='http://www.w3.org/2000/svg'>{content}</svg>", "image/svg+xml");
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        var list = new DisplayList();
        page.Page.Paint(list, null);
        var images = new ImageStore(static _ => null);
        return DisplayListRasterizer.Render(list, 200, 200, new RasterOptions { Background = PaintColor.White, Images = images }).Pixels.AsSpan().IndexOfAnyExcept((byte)255) < 0;
    }
}
