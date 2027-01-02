using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// HTML rendering, the fieldset and legend elements: the rendered legend may lie inside display: contents elements (CSS Display 3 §2.5).
public class FieldsetContentsLegendTests
{
    [Fact]
    public void ALegendLeavingThroughContentsElementsLetsTheNextOneBeRendered()
    {
        const string Head = "<!DOCTYPE html><fieldset><div style=display:contents><div style=display:contents id=c>";
        const string Tail = "</div></div><legend id=l>LEGEND</legend></fieldset>";
        HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse(Head + "<legend>FIRST</legend>" + Tail);
        InteractivePage p = InteractivePage.Create(md, Options());
        p.Layout.GetBoundingClientRect(Ix.Id(p, "l"));
        md.GetElementById("c").SetTextContent(string.Empty);
        InteractivePage fresh = InteractivePage.Create(Head + Tail, Options());
        var expected = fresh.Layout.GetBoundingClientRect(Ix.Id(fresh, "l"));
        var actual = p.Layout.GetBoundingClientRect(Ix.Id(p, "l"));
        Assert.Equal((expected.X, expected.Y, expected.Width, expected.Height), (actual.X, actual.Y, actual.Width, actual.Height));
    }
}
