using System.Diagnostics;
using System.Linq;
using System.Text;
using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A drawing that cannot be decoded is decoded once, not for every frame, and one that nests SVG pictures has a smaller instance budget.
/// </summary>
public class SvgImageBudgetTests
{
    private const string Open = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'>";
    private const string Rect = "<rect width='100' height='100' fill='#008000'/>";

    private static string Data(string type, string text) => "data:" + type + ";base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static string Repeat(string part, int times) => string.Concat(Enumerable.Repeat(part, times));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedDrawingIsDecodedOnce(bool inline)
    {
        // A filter with more primitives than a drawing may have.
        string content = "<filter id='f'>" + Repeat("<feOffset/>", 40) + "</filter><rect width='50' height='50' filter='url(#f)'/>";
        string html = inline ? "<svg width='100' height='100'>" + content + "</svg>" : "<img src=a.svg>";
        var store = new ImageStore(a => a.EndsWith("a.svg", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes(Open + content + "</svg>") : null);
        HtmlPage page = HtmlPage.Create(RecursiveAI.OneHtml.Document.Parse("<!DOCTYPE html>" + html),
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200, Images = store, Replaced = store });
        var list = new DisplayList();
        page.Paint(list, null);
        var options = new RasterOptions { Images = store };

        int before = SvgFailures.Decodes;
        DisplayListRasterizer.Render(list, 200, 200, options);
        Assert.Equal(1, SvgFailures.Decodes - before);
        DisplayListRasterizer.Render(list, 200, 200, options);
        DisplayListRasterizer.Render(list, 200, 200, options);
        Assert.Equal(1, SvgFailures.Decodes - before);
    }

    [Fact]
    public void ADeeplyNestedPictureIsRefusedWithinABound()
    {
        string svg = Open + Rect + "</svg>";
        for (int i = 0; i < 12; i++)
        {
            svg = Open + "<image width='100' height='100' href='" + Data("image/svg+xml", svg) + "'/></svg>";
        }

        var watch = Stopwatch.StartNew();
        Assert.False(Draws(svg));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }

    [Theory]
    [InlineData("image/svg+xml", false)]
    [InlineData("image/png", false)] // the bytes decide what a picture is, not its stated type
    [InlineData(null, true)]
    public void OnlyADrawingThatNestsSvgPicturesHasTheSmallerBudget(string? type, bool drawn)
    {
        string picture = type is null ? "" : "<image width='1' height='1' href='" + Data(type, Open + "</svg>") + "'/>";
        string many = "<defs><rect id='r' width='100' height='100' fill='#008000'/></defs>" + Repeat("<use href='#r' x='200'/>", 3000) + Rect;
        Assert.Equal(drawn, Draws(Open + picture + many + "</svg>"));
    }

    [Theory]
    [InlineData("<image href='data:image/png;base64,iVBORw0KGgoAAAA'/>", false)]
    [InlineData("<s:image xlink:href='DATA:image/jpeg;BASE64,/9j/4AAQ'/>", false)]
    [InlineData("<rect data-note='data:,x'/>", false)] // nothing shows a picture
    [InlineData("<image href='a.png'/>", false)]
    [InlineData("<image href='data:image/svg+xml,<svg/>'/>", true)]
    [InlineData("<image data-a='>' href='data:,x'/>", true)]
    [InlineData("<!-- <image a=' --><image a='>' href='data:image/svg+xml;base64,PHN2Zy8+'/>", true)]
    [InlineData("<g title='<image a=\"'><image a='>' href='data:image/svg+xml;base64,PHN2Zy8+'/></g>", true)]
    [InlineData("<feImage href='data:image/png;base64,PHN2Zy8+'/>", true)]
    [InlineData("<image href='&#100;ata:,x'/>", true)]
    public void PicturesThatMayBeSvgAreRecognised(string markup, bool nests) => Assert.Equal(nests, SvgNesting.MayNest(Encoding.UTF8.GetBytes(Open + markup)));

    private static bool Draws(string svg)
    {
        var store = new ImageStore(a => a == "a.svg" ? Encoding.UTF8.GetBytes(svg) : null);
        return store.TryGetImageAlpha("a.svg", out int w, out _, out ReadOnlyMemory<byte> alpha) && alpha.Span[(50 * w) + 50] == 255;
    }
}
