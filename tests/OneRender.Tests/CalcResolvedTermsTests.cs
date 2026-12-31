using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Lengths in different units are one term of a computed calculation, being one unit once absolute (CSS Values 4 section 10.10).</summary>
public class CalcResolvedTermsTests
{
    [Theory]
    [InlineData("<div id=a style='max-width:calc(100% - 6px - 2em)'></div>")]
    [InlineData("<style>#a{max-width:calc(100% - 6px - 2em)}</style><div id=a></div>")]
    [InlineData("<dialog id=a open></dialog>")]
    public void TheResolvedValueCombinesAbsoluteLengths(string html)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html>" + html);
        using InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        if (html.StartsWith("<dialog", System.StringComparison.Ordinal))
        {
            md.GetElementById("a").SetAttribute("style", "max-width:calc(100% - 6px - 2em)");
        }

        Assert.Equal("calc(100% - 38px)", page.GetResolvedValue(md.GetElementById("a"), "max-width"));
    }
}
