using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What a highlight covers and what stays on top of it (CSS Pseudo-Elements 4 section 3).</summary>
public class HighlightPaintingTests
{
    private const int Width = 300, Height = 240;
    private const string Head = "<!doctype html><style>body { font: 20px/1.5 monospace; margin: 8px }</style>";

    private static (MutableDocument Doc, InteractivePage Page) Open(string html)
    {
        MutableDocument md = MutableDocument.Parse(Head + html);
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = Width, ViewportHeight = Height, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        return (md, page);
    }

    private static byte[] Draw(InteractivePage page)
    {
        var list = new RetainedDisplayList();
        page.Repaint(new Painter(), list, new PaintOptions(Width, Height) { Fonts = FontProviders.CreateDefault(), Scroll = page.Page.Scroll });
        return DisplayListRasterizer.Render(list.Current, Width, Height, new RasterOptions { Background = PaintColor.White }).Pixels;
    }

    private static byte[] Draw(string html) => Draw(Open(html).Page);

    // The page with custom highlight "a" over [from, to) of the text of the element with id "t".
    private static byte[] DrawHighlighted(string html, int from, int to)
    {
        (MutableDocument md, InteractivePage page) = Open(html);
        Node text = page.NodeOf(md.Root.QuerySelector("#t").FirstChild);
        page.SetCustomHighlights([new CustomHighlight("a", [new HighlightRange(text, from, text, to)])]);
        return Draw(page);
    }

    [Theory]
    [InlineData("background: blue; color: transparent")]
    [InlineData("background: blue")]
    public void ASelectionsBackgroundCoversTheUnselectedGlyphsReachingIntoIt(string selection)
    {
        // The letters are drawn over each other, so each reaches into its neighbours' places.
        (MutableDocument md, InteractivePage page) = Open($"<style>::selection {{ {selection} }} p {{ color: #ff8000; letter-spacing: -8px; font-size: 40px }}</style><body><p id=t>WWWWWW</p>");
        MutableNode text = md.Root.QuerySelector("#t").FirstChild;
        Assert.True(page.SetBaseAndExtent(text, 0, text, 3));
        byte[] pixels = Draw(page);
        var blue = new List<int>();
        int right = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] == 0 && pixels[i + 1] == 0 && pixels[i + 2] == 255)
            {
                blue.Add(i / 4 % Width);
                right = Math.Max(right, i / 4 % Width);
            }
        }

        Assert.NotEmpty(blue);
        if (!selection.Contains("transparent", StringComparison.Ordinal))
        {
            return; // the selected glyphs are orange themselves
        }

        // No orange is left unblended inside the background, right up to its far edge.
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] == 255 && pixels[i + 1] == 128 && pixels[i + 2] == 0)
            {
                Assert.True(i / 4 % Width > right);
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("writing-mode: vertical-rl")]
    [InlineData("writing-mode: vertical-lr; text-orientation: upright")]
    [InlineData("writing-mode: sideways-lr")]
    public void AHighlightOverTheStartOfTextLooksLikeASpan(string mode)
    {
        string style = $"<style>p {{ margin: 0; {mode} }} ::highlight(a), span {{ background: yellow; color: blue }}</style><body>";
        Assert.Equal(Draw(style + "<p><span>abcd</span> efg</p>"), DrawHighlighted(style + "<p id=t>abcd efg</p>", 0, 4));
    }

    [Fact]
    public void HighlightedTextHasNoStrokeOfItsOwnAndTheRestKeepsIt()
    {
        const string style = "<style>p { -webkit-text-stroke-width: 3px } ::highlight(a) { background: green } span { background: green; -webkit-text-stroke-width: 0 }</style><body>";
        Assert.Equal(Draw(style + "<p>This<span> thick text </span>is not</p>"), DrawHighlighted(style + "<p id=t>This thick text is not</p>", 4, 16));
    }

    [Fact]
    public void AWaveStartsAtTheContentOfItsBox()
    {
        const string style = "<style>div { text-decoration: underline wavy green 3px; text-underline-offset: 6px }</style><body>";
        Assert.Equal(Draw(style + "<div style='margin-left: 57px'>aaaaaaaa</div>"), Draw(style + "<div style='padding-left: 57px'>aaaaaaaa</div>"));
    }

    [Fact]
    public void TheCaretTakesACaretColorSetAfterTheFieldIsFocused()
    {
        const string html = "<body><input id=t value=abc style='font-size: 40px'>";
        (MutableDocument late, InteractivePage changed) = Open(html);
        changed.Focus(late.Root.QuerySelector("#t"));
        Draw(changed);
        late.Root.QuerySelector("#t").SetAttribute("style", "font-size: 40px; caret-color: red");
        (MutableDocument early, InteractivePage fresh) = Open(html.Replace("40px", "40px; caret-color: red", StringComparison.Ordinal));
        fresh.Focus(early.Root.QuerySelector("#t"));
        Assert.Equal(Draw(fresh), Draw(changed));
    }
}
