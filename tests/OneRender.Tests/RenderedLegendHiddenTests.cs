using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>HTML section 15.3.13: a legend without a box is not the rendered one, so the next takes its place.</summary>
public class RenderedLegendHiddenTests
{
    private const string Css = "<style>fieldset{width:200px;container-type:inline-size}.wide{width:400px}@container (min-width:300px){#first{display:none}}</style>";
    private const string Body = "<fieldset id=fs><legend id=first>first</legend><legend id=second>second</legend></fieldset>";

    [Fact]
    public void HidingAndShowingTheRenderedLegendMovesItsPlace()
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse(Css + Body);
        InteractivePage page = InteractivePage.Create(md, options);
        double Top(string id) => page.GetBoundingClientRect(md.GetElementById(id)).Y;
        double rendered = Top("first");
        Assert.True(Top("second") > rendered);

        md.GetElementById("fs").SetAttribute("class", "wide");
        Assert.Equal(rendered, Top("second"));
        StructuralEditEqualityTests.AssertSameAsFresh(page, md, "hidden", options);

        md.GetElementById("fs").RemoveAttribute("class");
        Assert.Equal(rendered, Top("first"));
        StructuralEditEqualityTests.AssertSameAsFresh(page, md, "shown", options);
    }
}
