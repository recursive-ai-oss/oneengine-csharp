using System.Collections.Generic;
using System.Linq;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tree;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An address with a line break or tab and a "&lt;" in it is not asked of the host, wherever it is written.</summary>
public class DanglingAddressTests
{
    // \9 and \a are a tab and a line feed inside a CSS string.
    private const string Box = "<div id=t style='width:10px;height:10px'>x</div>";

    private const string Drawing = "<svg width=20 height=20><rect width=10 height=10 /></svg>";

    private static List<string> Asked(string html, Dictionary<string, string>? sheets = null, string? baseUrl = "http://a.test/page")
    {
        var asked = new List<string>();
        HtmlRender.ToImage("<!DOCTYPE html>" + html, new HtmlRenderOptions
        {
            Width = 100,
            Height = 100,
            BaseUrl = baseUrl,
            Resources = url =>
            {
                asked.Add(url);
                return sheets is not null && sheets.TryGetValue(url, out string? css) ? Encoding.UTF8.GetBytes(css) : null;
            },
        });
        return asked.Where(u => !u.StartsWith("data:", System.StringComparison.Ordinal) && sheets?.ContainsKey(u) != true).ToList();
    }

    public static TheoryData<string> Styles => new()
    {
        "#t{background-image:url('/x?\\9 <y')}",
        "#t{background:url(\"/x?\\a <y\")}",
        "#t{background-image:image-set('/x?\\9 <y' 1x)}",
        "#t{border-image:url('/x?\\9 <y') 1;border-style:solid}",
        "#t{mask-image:url('/x?\\9 <y')}",
        "#t{display:list-item;list-style-image:url('/x?\\9 <y')}",
        "#t::before{content:url('/x?\\9 <y')}",
        "@font-face{font-family:F;src:url('/f?\\9 <y')}#t{font-family:F}",
        "@font-face{font-family:F;src:url('http://b.test/f?\\a <y')}#t{font-family:F}",
        "@import url('/s?\\9 <y');",
        "@property --u{syntax:'<url>';inherits:false;initial-value:url(data:,)}#t{--u:url('/x?\\9 <y');background-image:var(--u)}",
    };

    [Theory]
    [MemberData(nameof(Styles))]
    public void AStyleElementLoadsNone(string css) => Assert.Empty(Asked("<style>" + css + "</style>" + Box));

    [Theory]
    [MemberData(nameof(Styles))]
    public void ALinkedSheetLoadsNone(string css) =>
        Assert.Empty(Asked("<link rel=stylesheet href=/s.css>" + Box, new() { ["http://a.test/s.css"] = css }));

    [Theory]
    [MemberData(nameof(Styles))]
    public void AConstructedSheetLoadsNone(string css)
    {
        if (css.StartsWith("@import", System.StringComparison.Ordinal))
        {
            return; // a constructed sheet takes no @import
        }

        var asked = new List<string>();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html>" + Box);
        var store = new ImageStore(url => { asked.Add(url); return null; }, "http://a.test/page");
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault())
        {
            BaseUrl = "http://a.test/page",
            Images = store,
            StylesheetBytes = url => { asked.Add(url); return null; },
        });
        page.FlushStyles();
        MutableNode root = document.Root;
        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create(css)];
        page.Flush();
        page.Page.Paint(new Painting.DisplayList());
        Assert.DoesNotContain(asked, u => !u.StartsWith("data:", System.StringComparison.Ordinal));
    }

    // A paint, effect or marker in another file, as inline svg names it. The drawing is written out as markup, where "<" is a reference
    // and the escapes of the style sheet may still stand.
    [Theory]
    [InlineData("<style>rect{fill:url('/x.svg?\\9 <y#f')}</style>")]
    [InlineData("<style>rect{stroke:url('/x.svg?\t<y#f')}</style>")]
    [InlineData("<style>rect{filter:url('/x.svg?\\a \\3c y#f')}</style>")]
    [InlineData("<style>rect{marker-start:url(/x.svg?\\9\\3c y#f)}</style>")]
    [InlineData("<style>rect{fill:url('/x.svg#f?\\9 <y')}</style>")]
    [InlineData("<style>div{width:5px;height:5px;clip-path:url('/x.svg#f?\\9 <y')}</style><div></div>")]
    [InlineData("<svg width=10 height=10><rect width=5 height=5 fill='url(\"/x.svg?&Tab;&lt;y#f\")'/></svg>")]
    [InlineData("<svg width=10 height=10><rect width=5 height=5 style='fill:url(\"/x.svg?&NewLine;&lt;y#f\")'/></svg>")]
    [InlineData("<link rel=stylesheet href=/s.css>")]
    public void ADrawingLoadsNoFileForAPaint(string style) => Assert.Empty(Asked(style + Drawing, new() { ["http://a.test/s.css"] = "rect{fill:url('/x.svg?\t<y#f')}" }));

    [Theory]
    [InlineData("fill")]
    [InlineData("mask")]
    [InlineData("clip-path")]
    public void ADrawingLoadsNoFileForAnAttribute(string name) =>
        Assert.Empty(Asked("<svg width=10 height=10><rect width=5 height=5 " + name + "='url(\"/x.svg?&#9;&lt;y#f\")'/></svg>"));

    [Fact]
    public void ADrawingStillLoadsTheFileOfAPaintWithoutTheMarkup()
    {
        Assert.Contains("http://a.test/x.svg?a<b", Asked("<style>rect{fill:url('/x.svg?a<b#f')}</style>" + Drawing).Select(System.Uri.UnescapeDataString));
        Assert.Contains("http://a.test/x.svg", Asked("<style>rect{fill:url('/x.svg#f')}</style>" + Drawing));
    }

    [Theory]
    [InlineData("<link rel=stylesheet href='/s?\t<y'>")]
    [InlineData("<link rel=stylesheet href='http://b.test/s?\n<y'>")]
    [InlineData("<img src='/i?\n<y'>")]
    [InlineData("<div style='width:10px;height:10px;background-image:url(\"/x?\t<y\")'></div>")]
    [InlineData("<img src='/i?\n<y#f'>")]
    [InlineData("<img src='/i?\ny#<f'>")]
    [InlineData("<iframe src='/h?\ny#<f'></iframe>")]
    [InlineData("<svg width=10 height=10><use href='/u.svg?\ny#<f'/></svg>")]
    [InlineData("<svg width=10 height=10><image width=5 height=5 href='/i?\n<y'/></svg>")]
    public void MarkupLoadsNone(string html) => Assert.Empty(Asked(html));

    // The same places do load an address that lacks one of the two.
    [Fact]
    public void TheSameStylesAreStillAskedWithoutTheMarkup()
    {
        Assert.Contains("http://a.test/x%09y", Asked("<style>#t{background-image:url('/x\\9 y')}</style>" + Box));
        Assert.Contains("http://a.test/x%3Cy", Asked("<style>#t{background-image:url('/x<y')}</style>" + Box));
        Assert.Contains("http://a.test/f%3Cy", Asked("<style>@font-face{font-family:F;src:url('/f<y')}#t{font-family:F}</style>" + Box));
    }

    // Inline pictures often have both line breaks and markup.
    [Theory]
    [InlineData("data:image/svg+xml,\n<svg/>", "http://a.test/", false)]
    [InlineData("da\tta:text/plain,<", null, false)]
    [InlineData("#a\n<", "http://a.test/", false)]
    [InlineData("a\n<", "file:///d/page.html", false)]
    [InlineData("a\n<", "http://a.test/", true)]
    [InlineData("a\r<", null, true)]
    [InlineData(" \nht\ntps://a.test/<", "file:///d", true)]
    [InlineData("wss://a.test/\t<", null, true)]
    public void WhichAddressesAreDangling(string written, string? baseUrl, bool dangling)
    {
        Assert.Equal(dangling, ResourceAddress.IsDangling(written, baseUrl));
    }
}
