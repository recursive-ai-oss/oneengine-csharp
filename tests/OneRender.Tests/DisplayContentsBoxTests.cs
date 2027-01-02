using OneRender.Image;
using OneRender.Layout;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>display: contents on fieldsets, legends and form fields (CSS Display 3 §2.5 and appendix B; HTML §15.3.13).</summary>
public class DisplayContentsBoxTests
{
    private static HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 };

    private static Rect Of(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Theory]
    [InlineData("<fieldset id=f><fieldset style='display:contents'><legend id=l>a</legend></fieldset></fieldset>")]
    [InlineData("<fieldset id=f><div style='display:contents'><fieldset style='display:contents'><legend id=l>a</legend></fieldset></div></fieldset>")]
    public void TheRenderedLegendIsFoundThroughAContentsFieldset(string body)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html>" + body, Options());
        InteractivePage plain = InteractivePage.Create("<!DOCTYPE html><fieldset id=f><legend id=l>a</legend></fieldset>", Options());
        Assert.Equal(Of(plain, "l"), Of(p, "l"));
        Assert.Equal(Of(plain, "f"), Of(p, "f"));
    }

    [Fact]
    public void ALegendAddedUnderAContentsElementBecomesTheRenderedOne()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><fieldset id=f><div id=c style='display:contents'></div></fieldset>");
        InteractivePage p = InteractivePage.Create(md, Options());
        _ = Of(p, "f");
        MutableNode legend = md.CreateElement("legend");
        legend.SetAttribute("id", "l");
        legend.AppendChild(md.CreateTextNode("a"));
        md.GetElementById("c").AppendChild(legend);
        InteractivePage fresh = InteractivePage.Create("<!DOCTYPE html><fieldset id=f><legend id=l>a</legend></fieldset>", Options());
        Assert.Equal(Of(fresh, "f"), Of(p, "f"));
        Assert.Equal(Of(fresh, "l"), Of(p, "l"));
    }

    [Fact]
    public void TheRenderedLegendIsTheFirstOneSlottedIntoAFieldset()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div><template shadowrootmode=open><fieldset><slot></slot></fieldset></template><legend id=a>a</legend><legend id=b>b</legend></div>");
        InteractivePage p = InteractivePage.Create(md, Options());
        InteractivePage plain = InteractivePage.Create("<!DOCTYPE html><div><fieldset><legend id=b>b</legend></fieldset></div>", Options());
        Assert.NotEqual(Of(plain, "b"), Of(p, "b"));
        md.GetElementById("a").Remove();
        Assert.Equal(Of(plain, "b"), Of(p, "b"));
    }

    [Theory]
    [InlineData("<textarea id=t style='display:contents'>a</textarea>")]
    [InlineData("<select id=t style='display:contents'></select>")]
    public void AFieldWithDisplayContentsShowsNothingAddedToItLater(string body)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html>" + body);
        InteractivePage p = InteractivePage.Create(md, Options());
        var list = new DisplayList();
        p.Page.Paint(list);
        int before = list.Count;
        md.GetElementById("t").AppendChild(md.CreateTextNode("b"));
        p.Page.Paint(list);
        Assert.Equal(before, list.Count);
        Assert.Equal(0, Of(p, "t").Height);
    }
}

/// <summary>Computed values of elements that have no box.</summary>
public class BoxlessComputedValueTests
{
    [Fact]
    public void AnAbsolutelyPositionedElementWithoutABoxDoesNotFloat()
    {
        var p = Ix.Page("<div style='display:none'><div id=a style='position:absolute;float:left'></div><div id=b style='float:left'></div></div>");
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "a"), "float"));
        Assert.Equal("left", p.GetResolvedValue(Ix.Id(p, "b"), "float"));
    }
}

/// <summary>Dimension attributes as computed values (HTML §15.2).</summary>
public class DimensionAttributeHintTests
{
    [Theory]
    [InlineData("hr", "width", "width")]
    [InlineData("marquee", "height", "height")]
    [InlineData("marquee", "hspace", "margin-left")]
    [InlineData("col", "width", "width")]
    [InlineData("tr", "height", "height")]
    public void ADimensionAttributeComputesToItsNumber(string tag, string attribute, string property)
    {
        var p = Ix.Page("<div style='display:none'><" + tag + " id=a " + attribute + "=' 00523 '></" + tag + "></div>");
        if (tag is "col" or "tr")
        {
            p = Ix.Page("<table style='display:none'><" + tag + " id=a " + attribute + "=' 00523 '></table>");
        }

        Assert.Equal("523px", p.GetResolvedValue(Ix.Id(p, "a"), property));
    }
}
