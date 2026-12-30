using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// A web font that arrives late changes every computed value in a unit of a font (CSS Values 4 section 6.1.1), boxed or not.
public class FontUnitArrivalTests
{
    private const string Face = "@font-face{font-family:w;src:url(w.ttf)}";

    private const string Page = "<!DOCTYPE html><html><head><style>body{margin:0}.f{font:20px w, monospace}" +
        "#ex{width:10ex}#ch{width:10ch}#cap{width:10cap}#ic{width:10ic}#lh{height:10lh}#none{display:none;width:10ch}" +
        "#size{display:none;font-size:2ch}#child{display:none}#empty::before{font:20px w, monospace;background-size:1ch 1ch}" +
        "#pseudo::before{content:'x';font:1ch monospace}#first::first-line{font:1ch monospace}#plain{display:none;width:3px}#inner{width:10ch}</style></head><body>" +
        "<div class=f><div id=ex></div><div id=ch></div><div id=cap></div><div id=ic></div><div id=lh></div><div id=none></div>" +
        "<div id=size><div id=child></div></div><div id=pseudo></div><div id=first>text</div></div><div id=empty></div><div id=plain></div><div class=f style=display:none><div id=inner></div></div></body></html>";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ComputedValuesInFontUnitsFollowAFontThatArrives(bool addedByScript)
    {
        bool here = false;
        byte[] ahem = Text.TestFonts.Data("Ahem.ttf");
        var options = new HtmlPageOptions(FontProviders.CreateDefault())
        {
            ViewportWidth = 600,
            ViewportHeight = 400,
            BaseUrl = "https://example.test/",
            StylesheetBytes = _ => here ? ahem : null,
            FontPending = _ => !here,
        };
        MutableDocument md = MutableDocument.Parse(addedByScript ? Page : Page.Replace("<style>", "<style>" + Face));
        using InteractivePage page = InteractivePage.Create(md, options);
        if (addedByScript)
        {
            page.FlushStyles();
            MutableNode root = md.Root;
            root.AdoptedStyleSheets = [ConstructedStyleSheet.Create(Face)];
        }

        string Value(string id, string property, PseudoElementTarget pseudo = PseudoElementTarget.None)
        {
            page.FlushStyles();
            return page.GetResolvedValue(md.GetElementById(id), property, pseudo)!;
        }

        double Cascaded(string id)
        {
            DocumentStyles styles = page.FlushStyles();
            return styles.GetStyle(md.Snapshot().ToNode(md.GetElementById(id))).FontSizePx;
        }

        // Read before the font is there, so that there is something to be out of date.
        Assert.NotEqual("200px", Value("ch", "width"));
        Assert.NotEqual("200px", Value("none", "width"));
        Assert.NotEqual("200px", Value("inner", "width"));
        Assert.EndsWith("px", Value("inner", "width"));
        Assert.NotEqual(40, Cascaded("size"));
        Assert.NotEqual("40px", Value("child", "font-size"));
        Assert.NotEqual("20px 20px", Value("empty", "background-size", PseudoElementTarget.Before));
        Assert.NotEqual("20px", Value("pseudo", "font-size", PseudoElementTarget.Before));

        here = true;
        page.FontArrived();

        // Ahem: x-height and cap height 0.8em, the zero and the ideograph 1em, line height 1em.
        Assert.Equal("160px", Value("ex", "width"));
        Assert.Equal("200px", Value("ch", "width"));
        Assert.Equal("160px", Value("cap", "width"));
        Assert.Equal("200px", Value("ic", "width"));
        Assert.Equal("200px", Value("lh", "height"));
        Assert.Equal("200px", Value("none", "width"));
        Assert.Equal("200px", Value("inner", "width"));
        Assert.Equal(40, Cascaded("size"));
        Assert.Equal("40px", Value("child", "font-size"));
        Assert.Equal("20px 20px", Value("empty", "background-size", PseudoElementTarget.Before));
        Assert.Equal("20px", Value("pseudo", "font-size", PseudoElementTarget.Before));
    }

    [Fact]
    public void APageWithNoFontUnitKeepsItsComputedStyles()
    {
        bool here = false;
        byte[] ahem = Text.TestFonts.Data("Ahem.ttf");
        var options = new HtmlPageOptions(FontProviders.CreateDefault())
        {
            BaseUrl = "https://example.test/",
            StylesheetBytes = _ => here ? ahem : null,
            FontPending = _ => !here,
        };
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>" + Face + "p{font:20px w, monospace;width:5em}</style><p id=p>text</p><b id=b style=display:none></b>");
        using InteractivePage page = InteractivePage.Create(md, options);
        DocumentStyles before = page.FlushStyles();
        ComputedStyle hidden = before.GetStyle(md.Snapshot().ToNode(md.GetElementById("b")));

        here = true;
        page.FontArrived();

        Assert.Same(hidden, page.FlushStyles().GetStyle(md.Snapshot().ToNode(md.GetElementById("b"))));
    }
}
