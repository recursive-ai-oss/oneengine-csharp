using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Styles read after the viewport changed, when every media condition of the sheets still answers as before.</summary>
public class ViewportChangeStyleTests
{
    private static readonly OneRender.Text.TextFontProvider Fonts = FontProviders.CreateDefault();

    private static InteractivePage Page(out MutableDocument document, string html)
    {
        document = MutableDocument.Parse("<!DOCTYPE html>" + html);
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(Fonts) { ViewportWidth = 500, ViewportHeight = 300 });
        page.Flush();
        return page;
    }

    private static string Read(InteractivePage page, string name)
    {
        DocumentStyles styles = page.FlushStyles();
        ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("t"));
        return name.StartsWith('-') ? style.GetPropertyValue(name) : style.GetComputedValue(name);
    }

    [Theory]
    [InlineData("initial-value: 10vw", "")]
    [InlineData("initial-value: 0px", "--w: 10vw;")]
    public void RegisteredViewportLengthsFollowAResize(string initial, string declared)
    {
        InteractivePage page = Page(out _, "<style>@property --w { syntax: '<length>'; inherits: true; " + initial + " } #t { " + declared + " width: var(--w) }</style><div id=t></div>");
        Assert.Equal("50px", Read(page, "--w"));

        page.Resize(100, 300);
        page.Flush();

        Assert.Equal("10px", Read(page, "--w"));
        Assert.Equal("10px", Read(page, "width"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMediaAttributeChangedAfterAResizeIsAskedOfTheNewSize(bool readBetween)
    {
        InteractivePage page = Page(out MutableDocument document, "<style>#t { --got: no }</style><style id=s media=print>#t { --got: yes }</style><div id=t></div>");
        Assert.Equal("no", Read(page, "--got"));

        page.Resize(400, 300);
        if (readBetween)
        {
            Assert.Equal("no", Read(page, "--got"));
        }

        document.GetElementById("s").SetAttribute("media", "(max-width: 450px)");

        Assert.Equal("yes", Read(page, "--got"));
        Assert.Equal(400, page.StyleContext.Media.Width);
    }
}
