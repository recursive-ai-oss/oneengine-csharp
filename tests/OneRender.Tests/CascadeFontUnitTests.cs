using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Font-relative units where the cascade answers without a box (CSS Values 4 section 6.1.1): font-size and container queries measure the
/// fonts layout does.
/// </summary>
public class CascadeFontUnitTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create("<!DOCTYPE html>" + body,
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });

    private static double FontSize(string body, string id)
    {
        HtmlPage page = HtmlPage.CreateWithStyles("<!DOCTYPE html>" + body, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 },
            out var styles, default);
        return styles.GetStyle(page.Document.GetElementById(id)).FontSizePx;
    }

    [Theory]
    [InlineData("10ch")]
    [InlineData("10ex")]
    [InlineData("10cap")]
    public void AFontSizeInAUnitOfTheParentFontIsWhatLayoutGives(string value)
    {
        string body = $"<style>#a{{font:20px monospace}}#b,#c{{font-size:{value}}}#c{{display:none}}</style><div id=a><div id=b></div><div id=c></div></div>";
        InteractivePage p = Page(body);
        string boxed = p.GetResolvedValue(p.Page.Document.GetElementById("b"), "font-size")!;
        Assert.Equal(double.Parse(boxed[..^2], System.Globalization.CultureInfo.InvariantCulture), FontSize(body, "c"), 3);
    }

    [Fact]
    public void AContainerQueryInChMeasuresTheContainerFont()
    {
        // A monospace zero is 0.6em: 11ch of 20px is 132px, where the 0.5em fallback would give 110px.
        InteractivePage p = Page("<style>#c{container-type:inline-size;width:120px;font:20px monospace}@container (width < 11ch){#t{color:rgb(0, 128, 0)}}</style>"
            + "<div id=c><div id=t></div></div>");
        Assert.Equal("rgb(0, 128, 0)", p.GetResolvedValue(p.Page.Document.GetElementById("t"), "color"));
    }
}
