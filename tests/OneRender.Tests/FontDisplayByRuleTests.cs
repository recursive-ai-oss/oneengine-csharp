using OneRender.Interaction;
using OneRender.Image;
using OneRender.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Rules with another font-display may name one file; each has its own failure period (CSS Fonts 4 section 4.9).
public class FontDisplayByRuleTests
{
    private static readonly byte[] Face = Tests.Text.TestFonts.Data("variable/schibsted-grotesk/schibsted-grotesk-latin-arrows-wght.woff2");

    [Fact]
    public void AFileThatCameTooLateForOneRuleStillServesAnother()
    {
        bool here = false;
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>span{font:20px Liberation Sans}.o{font-family:o,Liberation Sans}.s{font-family:s,Liberation Sans}" +
            "@font-face{font-family:o;src:url(x.woff2);font-display:optional}@font-face{font-family:s;src:url(x.woff2);font-display:swap}" +
            "</style><span id=o class=o>Waiting words</span><br><span id=s class=s>Waiting words</span>" +
            "<br><span id=plain>Waiting words</span>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault())
        {
            BaseUrl = "https://example.test/",
            StylesheetBytes = _ => here ? Face : null,
            FontPending = _ => !here,
        });
        page.FontTooLate = (_, display) => display == FontDisplay.Optional;
        double Width(string id) => page.GetBoundingClientRect(document.GetElementById(id)).Width;
        double fallback = Width("plain");
        Assert.Equal(fallback, Width("s"));

        here = true;
        page.FontArrived();

        Assert.Equal(fallback, Width("o"));
        Assert.NotEqual(fallback, Width("s"));
    }
}
