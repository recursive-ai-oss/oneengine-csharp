using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Icons kept as symbols in one svg, or in a file of their own, and shown by use elements elsewhere (SVG 2 section 5.6).</summary>
public class SvgSpriteTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0;background:#fff}svg{display:block}</style>";
    private const string Box = "<symbol id=box viewBox='0 0 10 10'><rect width=10 height=10></rect></symbol>";
    private const string Icon = "<svg id=icon width=40 height=40 style='color:#00f;fill:currentColor'><use id=u href='#box'></use></svg>";

    private static string Pixel(string html, int x, int y, Func<string, byte[]?>? files = null, string? baseUrl = null)
    {
        RgbaImage img = HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 100, Height = 100, Resources = files, BaseUrl = baseUrl });
        int o = ((y * img.Width) + x) * 4;
        return img.Pixels[o] + "," + img.Pixels[o + 1] + "," + img.Pixels[o + 2];
    }

    private static ElementBox UseBox(string body, string path)
    {
        foreach (ElementBox b in GeometryProbe.LayOut(Head + body, null, null, 800, 600, FontProviders.ForCurrentThread()))
        {
            if (b.Path == path)
            {
                return b;
            }
        }

        throw new Xunit.Sdk.XunitException("no box at " + path);
    }

    [Theory]
    [InlineData("<svg style='display:none'>" + Box + "</svg>")]
    [InlineData("<div style='display:none'><svg>" + Box + "</svg></div>")]
    [InlineData("<div hidden><svg><defs>" + Box + "</defs></svg></div>")]
    [InlineData("<svg width=0 height=0 style='position:absolute'>" + Box + "</svg>")]
    [InlineData("<svg style='position:absolute;left:-9999px;fill:red'>" + Box + "</svg>")]
    public void ASymbolOfAHiddenSpriteIsDrawnInTheColourOfTheIcon(string sprite)
    {
        // Before and after the icon: the sprite is often the last thing in the body.
        Assert.Equal("0,0,255", Pixel(Head + Icon + sprite, 20, 20));
        Assert.Equal("0,0,255", Pixel(Head + sprite + Icon, 20, 20));
        ElementBox use = UseBox(Icon + sprite, "0/1/0/0");
        Assert.Equal((40d, 40d), (use.Width, use.Height));
    }

    [Theory]
    [InlineData("<g id=box><rect x=10 y=10 width=20 height=20></rect></g>")]
    [InlineData("<path id=box d='M10 10h20v20h-20z'></path>")]
    [InlineData("<symbol id=box><use href='#part'></use></symbol><path id=part d='M10 10h20v20h-20z'></path>")]
    public void AShapeOfAnotherSvgIsDrawnAndHasItsBox(string target)
    {
        string body = "<svg width=0 height=0 style='position:absolute'>" + target + "</svg>" + Icon.Replace("href", "xlink:href");
        Assert.Equal("0,0,255", Pixel(Head + body, 20, 20));
        Assert.Equal("255,255,255", Pixel(Head + body, 5, 5));
        ElementBox use = UseBox(body, "0/1/1/0");
        Assert.Equal((10d, 10d, 20d, 20d), (use.X, use.Y, use.Width, use.Height));
    }

    // SVG 2 section 5.6: the instance is a tree of its own, so `use rect`, `.container rect` and `rect:root` say nothing of it, `rect` does, and
    // what it declares nothing about comes from the use. The sprite is in the same svg or in another.
    [Theory]
    [InlineData("use rect", ".container rect", false)]
    [InlineData(":nth-child(1 of use rect)", ":nth-last-child(1 of .container rect)", false)]
    [InlineData("use rect", ".container rect", true)]
    public void AnInstanceIsStyledAsATreeOfItsOwn(string ofUse, string ofContainer, bool apart)
    {
        string sheet = "<style>" + ofUse + "{stroke:red} " + ofContainer + "{fill:red;stroke:red} rect{stroke-width:20px;stroke:green} rect:root{opacity:0}</style>";
        const string defs = "<defs><g class=container><rect id=r x=20 y=20 width=60 height=60 style='fill-opacity:1'/></g></defs>";
        const string use = "<use href='#r' style='fill:green;fill-opacity:0'/>";
        string body = apart
            ? "<svg width=0 height=0 style='position:absolute'>" + defs + "</svg><svg width=100 height=100>" + use + "</svg>"
            : "<svg width=100 height=100>" + defs + "<g>" + use + "</g></svg>";
        Assert.Equal("0,128,0", Pixel(Head + sheet + body, 50, 50));
        Assert.Equal("0,128,0", Pixel(Head + sheet + body, 15, 50));
    }

    [Fact]
    public void ADescendantRuleWithinTheInstanceStillApplies()
    {
        const string body = "<style>#test rect{stroke:red;stroke-width:10px} .inside rect{fill:green} defs .inside rect{fill:red}</style>"
            + "<svg width=100 height=100><defs><g id=square><g class=inside><rect width=100 height=100></rect></g></g></defs><g id=test><use href='#square'></use></g></svg>";
        Assert.Equal("0,128,0", Pixel(Head + body, 50, 50));
        Assert.Equal("0,128,0", Pixel(Head + body, 2, 50));
    }

    // SVG 2 section 5.6: :hover and :active match the instance the pointer is on, not the element it was made from nor the other instances.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheInstanceUnderThePointerAloneIsHoveredAndActive(bool apart)
    {
        const string defs = "<defs><g id=r><rect width=40 height=40></rect></g></defs>";
        const string uses = "<use href='#r'/><use href='#r' x=60 />";
        string html = Head + "<style>rect{fill:#f00} rect:hover{fill:#008000} rect:active{fill:#00f}</style>"
            + (apart ? "<svg width=0 height=0 style='position:absolute'>" + defs + "</svg><svg width=100 height=40>" + uses : "<svg width=100 height=40>" + defs + uses) + "</svg>";
        InteractivePage p = Ix.Page(html, 100, 100);
        var list = new OneRender.Painting.RetainedDisplayList();
        string At(int x)
        {
            p.Repaint(new OneRender.Painting.Painter(), list, new OneRender.Painting.PaintOptions(100, 100) { Fonts = FontProviders.ForCurrentThread(), Scroll = p.Page.Scroll });
            RgbaImage img = OneRender.Image.DisplayListRasterizer.Render(list.Current, 100, 100, new OneRender.Image.RasterOptions());
            int o = ((20 * img.Width) + x) * 4;
            return img.Pixels[o] + "," + img.Pixels[o + 1] + "," + img.Pixels[o + 2];
        }

        Assert.Equal(("255,0,0", "255,0,0"), (At(20), At(80)));
        p.HandlePointer(Ix.Move(20, 20));
        Assert.Equal(("0,128,0", "255,0,0"), (At(20), At(80)));
        p.HandlePointer(Ix.Down(20, 20));
        Assert.Equal(("0,0,255", "255,0,0"), (At(20), At(80)));
        p.HandlePointer(Ix.Up(20, 20));
        p.HandlePointer(Ix.Move(80, 20));
        Assert.Equal(("255,0,0", "0,128,0"), (At(20), At(80)));
        p.HandlePointer(Ix.Move(50, 60));
        Assert.Equal(("255,0,0", "255,0,0"), (At(20), At(80)));
    }

    [Fact]
    public void AnInstanceStyledForItselfStillShowsTheAnimationOfItsElement()
    {
        const string html = Head + "<style>@keyframes go{from,to{fill:#00f}} #r{animation:go 100s linear} g rect{stroke:#f00}</style>"
            + "<svg width=100 height=40><defs><g><rect id=r width=40 height=40></rect></g></defs><use href='#r' x=60 /></svg>";
        InteractivePage p = Ix.Page(html, 100, 100);
        p.Advance(0);
        p.Advance(1000);
        var list = new OneRender.Painting.RetainedDisplayList();
        p.Repaint(new OneRender.Painting.Painter(), list, new OneRender.Painting.PaintOptions(100, 100) { Fonts = FontProviders.ForCurrentThread(), Scroll = p.Page.Scroll });
        RgbaImage img = OneRender.Image.DisplayListRasterizer.Render(list.Current, 100, 100, new OneRender.Image.RasterOptions());
        int o = ((20 * img.Width) + 80) * 4;
        Assert.Equal("0,0,255", img.Pixels[o] + "," + img.Pixels[o + 1] + "," + img.Pixels[o + 2]);
    }

    // The element keeps its style, held by a rule its instance is out of reach of; only the instance's changes.
    [Fact]
    public void ARuleThatChangesOnlyAnInstanceRedrawsIt()
    {
        MutableDocument document = MutableDocument.Parse(Head + "<style id=s>.in rect{fill:#f00} defs .in rect{fill:#f00}</style>"
            + "<svg width=100 height=40><defs><g id=g><g class=in><rect width=40 height=40></rect></g></g></defs><use href='#g'></use></svg>");
        InteractivePage p = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.ForCurrentThread()) { ViewportWidth = 100, ViewportHeight = 100 });
        var list = new OneRender.Painting.RetainedDisplayList();
        string At()
        {
            p.Repaint(new OneRender.Painting.Painter(), list, new OneRender.Painting.PaintOptions(100, 100) { Fonts = FontProviders.ForCurrentThread(), Scroll = p.Page.Scroll });
            RgbaImage img = OneRender.Image.DisplayListRasterizer.Render(list.Current, 100, 100, new OneRender.Image.RasterOptions());
            int o = ((20 * img.Width) + 20) * 4;
            return img.Pixels[o] + "," + img.Pixels[o + 1] + "," + img.Pixels[o + 2];
        }

        Assert.Equal("255,0,0", At());
        MutableNode style = document.GetElementById("s");
        style.SetTextContent(".in rect{fill:#008000} defs .in rect{fill:#f00}");
        p.Flush();
        Assert.Equal("0,128,0", At());
    }

    [Fact]
    public void ReferencesThatFormACycleEnd()
    {
        string body = "<svg style='display:none'><symbol id=box><use href='#b'></use><rect width=40 height=40></rect></symbol><symbol id=b><use href='#box'></use></symbol></svg>";
        Assert.Equal("0,0,255", Pixel(Head + body + Icon, 20, 20));
        Assert.Equal(40d, UseBox(body + Icon, "0/1/1/0").Width);
    }

    [Theory]
    [InlineData("/icons.svg#box", "https://example.test/a/page.html", true)]
    [InlineData("icons.svg#box", null, true)]
    [InlineData("https://example.test/icons.svg#box", "https://example.test/a/page.html", true)]
    [InlineData("https://other.test/icons.svg#box", "https://example.test/a/page.html", false)]
    public void ASymbolOfASpriteFileIsDrawnWhenTheFileIsOfTheSameOrigin(string href, string? baseUrl, bool drawn)
    {
        byte[] file = Encoding.UTF8.GetBytes("<?xml version='1.0'?><svg xmlns='http://www.w3.org/2000/svg'><defs><linearGradient id='g'><stop stop-color='#00f'/></linearGradient></defs>"
            + "<symbol id='box' viewBox='0 0 10 10'><rect width='10' height='10' fill='url(#g)'/></symbol></svg>");
        Func<string, byte[]?> files = address => address.EndsWith("icons.svg", StringComparison.Ordinal) ? file : null;
        Assert.Equal(drawn ? "0,0,255" : "255,255,255", Pixel(Head + Icon.Replace("#box", href), 20, 20, files, baseUrl));
    }

    private const string Sprites = "<div style='display:none'><svg><symbol id=box class=s viewBox='0 0 10 10'><rect id=r width=10 height=10></rect></symbol>"
        + "<symbol id=half viewBox='0 0 10 10'><rect width=5 height=10></rect></symbol></svg></div>";

    private static InteractionOptions? NoInteraction => null;

    private static InteractivePage Page(string html) =>
        InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 }, NoInteraction);

    private static string Markup(InteractivePage p) => p.Page.Styled.FindBySource(p.Page.Document.GetElementById("icon").Index).ReplacedSource!;

    [Theory]
    [InlineData("u", "href", "#half")]
    [InlineData("r", "width", "3")]
    [InlineData("r", "style", "fill:red")]
    [InlineData("box", "viewBox", "0 0 20 20")]
    [InlineData("box", "id", "gone")]
    public void AnEditToTheSpriteOrTheHrefEqualsAPageBuiltFromTheEditedMarkup(string id, string name, string value)
    {
        string html = Head + Sprites + Icon + Icon.Replace("id=icon", "id=second").Replace("id=u ", "");
        MutableDocument doc = MutableDocument.Parse(html);
        InteractivePage edited = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        string Current() => edited.Page.Styled.FindBySource(edited.NodeOf(doc.GetElementById("icon")).Index).ReplacedSource!;
        string before = Current();
        doc.GetElementById(id).SetAttribute(name, value);
        edited.Flush();
        string after = id switch
        {
            "u" => html.Replace("id=u href='#box'", "id=u href='#half'"),
            "r" when name == "width" => html.Replace("id=r width=10", "id=r width=3"),
            "r" => html.Replace("id=r ", "id=r style=fill:red "),
            _ when name == "viewBox" => html.Replace("class=s viewBox='0 0 10 10'", "class=s viewBox='0 0 20 20'"),
            _ => html.Replace("id=box ", "id=gone "),
        };
        Assert.Equal(Markup(Page(after)), Current());
        Assert.NotEqual(before, Current());
    }

    [Fact]
    public void ASpriteAddedByAScriptDrawsTheIconsThatNameIt()
    {
        MutableDocument doc = MutableDocument.Parse(Head + Icon + "<div id=host></div>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        string Current() => page.Page.Styled.FindBySource(page.NodeOf(doc.GetElementById("icon")).Index).ReplacedSource!;
        Assert.DoesNotContain("<symbol", Current());
        doc.GetElementById("host").SetInnerHtml("<div style='display:none'><svg>" + Box + "</svg></div>");
        page.Flush();
        Assert.Contains("<symbol", Current());
        doc.GetElementById("host").SetInnerHtml(string.Empty);
        page.Flush();
        Assert.DoesNotContain("<symbol", Current());
    }

    [Fact]
    public void AGradientOfAnotherSvgKeepsInheritingFromWhereItStands()
    {
        string body = "<svg style='display:none;color:#00f'><linearGradient id=g><stop stop-color=currentColor></stop></linearGradient></svg>"
            + "<svg width=40 height=40 style='color:red'><rect width=40 height=40 fill='url(#g)'></rect></svg>";
        Assert.Equal("0,0,255", Pixel(Head + body, 20, 20));
    }

    private static readonly byte[] IconFile = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><symbol id='box' viewBox='0 0 10 10'><rect width='10' height='10'/></symbol></svg>");

    // HTML's parser gives xlink:href a namespace of its own; a file is named through it as through href.
    [Fact]
    public void AFileNamedByXlinkHrefIsDrawn() =>
        Assert.Equal("0,0,255", Pixel(Head + Icon.Replace("href='#box'", "xlink:href='icons.svg#box'"), 20, 20, _ => IconFile));

    [Theory]
    [InlineData(null)]
    [InlineData("not an svg file")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><symbol id='other'><rect width='10' height='10'/></symbol></svg>")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><symbol id='box'><use href='#b'/></symbol><symbol id='b'><use href='#box'/><use href='icons.svg#box'/></symbol></svg>")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><symbol id='box'><g><g><g>")]
    public void AFileThatCannotBeDrawnLeavesTheRestAsItWas(string? file)
    {
        byte[]? bytes = file is null ? null : Encoding.UTF8.GetBytes(file);
        string html = Head + Icon.Replace("#box", "icons.svg#box") + "<div style='height:10px;background:#f00'></div>";
        Assert.Equal("255,255,255", Pixel(html, 20, 20, _ => bytes));
        Assert.Equal("255,0,0", Pixel(html, 20, 45, _ => bytes));
    }

    [Theory]
    [InlineData("href")]
    [InlineData("xlink:href")]
    public void AFileThatArrivesLaterShowsUp(string attribute)
    {
        byte[]? file = null;
        var store = new ImageStore(address => address.EndsWith("icons.svg", StringComparison.Ordinal) ? file : null);
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200, Images = store, Replaced = store };
        InteractivePage page = InteractivePage.Create(Head + Icon.Replace("href='#box'", attribute + "='icons.svg#box'"), options);
        string before = Markup(page);
        page.ImageAvailable();
        Assert.Equal(before, Markup(page));

        file = IconFile;
        page.ImageAvailable();
        Assert.Contains("<symbol", Markup(page));
        Assert.Equal(Markup(InteractivePage.Create(Head + Icon.Replace("href='#box'", attribute + "='icons.svg#box'"), options)), Markup(page));
    }

    [Fact]
    public void AFileIsDrawnIntoThePdf()
    {
        string html = Head + Icon.Replace("#box", "icons.svg#box");
        var options = new OneRender.Pdf.HtmlPdfOptions { Resources = _ => IconFile };
        Assert.NotEqual(OneRender.Pdf.HtmlPdf.ToPdf(html, options).Length, OneRender.Pdf.HtmlPdf.ToPdf(html).Length);
    }

    // A page that names no end of files asks the host for only so many.
    [Fact]
    public void OnlySoManyFilesAreAskedFor()
    {
        var asked = new HashSet<string>(StringComparer.Ordinal);
        var html = new StringBuilder(Head);
        for (int i = 0; i < 200; i++)
        {
            html.Append("<svg><use href='f").Append(i).Append(".svg#a'></use></svg>");
        }

        Pixel(html.ToString(), 1, 1, address =>
        {
            asked.Add(address);
            return null;
        });
        Assert.InRange(asked.Count, 1, 64);
    }

    // Each symbol uses the one below it ten times over: ten thousand million rectangles if every instance were expanded.
    [Fact]
    public void ASpriteThatExpandsWithoutEndIsBounded()
    {
        var sprite = new StringBuilder("<svg style='display:none'><rect id=s0 width=1 height=1></rect>");
        for (int level = 1; level <= 10; level++)
        {
            sprite.Append("<g id=s").Append(level).Append('>');
            for (int i = 0; i < 10; i++)
            {
                sprite.Append("<use href='#s").Append(level - 1).Append("'></use>");
            }

            sprite.Append("</g>");
        }

        string body = sprite + "</svg>" + Icon.Replace("#box", "#s10");
        Pixel(Head + body, 20, 20);
        Assert.True(UseBox(body, "0/1/1/0").Width <= 40);
    }

    [Theory]
    [InlineData("<rect width=40 height=40 fill='url(paints.svg#g) red'/>")]
    [InlineData("<rect width=40 height=40 style='fill:url(\"paints.svg#g\") red'/>")]
    public void APaintServerOfAnotherFileIsUsed(string shape)
    {
        byte[] file = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><linearGradient id='g'><stop stop-color='#00f'/></linearGradient></svg>");
        Func<string, byte[]?> files = address => address.EndsWith("paints.svg", StringComparison.Ordinal) ? file : null;
        Assert.Equal("0,0,255", Pixel(Head + "<svg width=40 height=40>" + shape + "</svg>", 20, 20, files, "https://example.test/page.html"));
    }
}
