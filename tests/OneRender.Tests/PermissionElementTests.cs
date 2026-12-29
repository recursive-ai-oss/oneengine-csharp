using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The limits on a permission element's computed values (WICG Page Embedded Permission Control section 3.2.3).</summary>
public class PermissionElementTests
{
    private static (InteractivePage Page, MutableNode Element) Make(string tag, string style)
    {
        MutableDocument md = MutableDocument.Parse($"<!DOCTYPE html><style>body{{margin:0}}{tag}{{display:inline-block;font:100px/1 'Liberation Sans';{style}}}{tag}::before{{content:'Use it'}}</style><{tag} id=e></{tag}>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 1200, ViewportHeight = 600, Scrollbars = ScrollbarMode.Hidden });
        return (p, md.GetElementById("e"));
    }

    [Fact]
    public void TextAndSizePropertiesAreBounded()
    {
        (InteractivePage p, MutableNode e) = Make("usermedia", "font-weight:100;font-style:oblique 30deg;word-spacing:1em;letter-spacing:-9px;box-shadow:1px 1px inset;min-height:1px;max-height:900px;padding:120px 600px 900px 900px");
        string? Of(string name) => p.GetResolvedValue(e, name);
        Assert.Equal("200", Of("font-weight"));
        Assert.Equal("normal", Of("font-style"));
        Assert.Equal("50px", Of("word-spacing"));
        Assert.Equal("-5px", Of("letter-spacing"));
        Assert.Equal("none", Of("box-shadow"));
        Assert.Equal("calc(100px)", Of("min-height"));
        Assert.Equal("calc(300px)", Of("max-height"));
        Assert.Equal("100px", Of("padding-top"));
        Assert.Equal("100px", Of("padding-bottom"));
        Assert.Equal("500px", Of("padding-left"));
        Assert.Equal("500px", Of("padding-right"));
    }

    // A percentage or calculation is taken against the font size (100px here) and held to the same limits as a length.
    [Theory]
    [InlineData("word-spacing:calc(100% + 40px)", "word-spacing", "50px")]
    [InlineData("word-spacing:10%", "word-spacing", "10px")]
    [InlineData("letter-spacing:-50%", "letter-spacing", "-5px")]
    [InlineData("letter-spacing:calc(100% + 1em)", "letter-spacing", "20px")]
    [InlineData("letter-spacing:50%", "letter-spacing", "20px")]
    [InlineData("letter-spacing:10%", "letter-spacing", "10%")]
    public void RelativeSpacingIsBounded(string style, string property, string expected)
    {
        (InteractivePage p, MutableNode e) = Make("usermedia", style);
        Assert.Equal(expected, p.GetResolvedValue(e, property));
    }

    [Theory]
    [InlineData("width:1px", 1)]
    [InlineData("width:5000px", 3)]
    [InlineData("min-width:5000px", 3)]
    [InlineData("width:5000px;max-width:1px", 1)]
    public void TheWidthStaysWithinThreeTimesTheLabel(string style, int labels)
    {
        (InteractivePage label, MutableNode a) = Make("geolocation", "");
        double fit = label.GetBoundingClientRect(a).Width;
        (InteractivePage p, MutableNode e) = Make("geolocation", style);
        Assert.Equal(labels * fit, p.GetBoundingClientRect(e).Width, 1.0);
    }

    [Fact]
    public void AContrastingBorderFreesTheWidthAndOtherElementsAreNotBounded()
    {
        (InteractivePage p, MutableNode e) = Make("camera", "width:1000px;border:1px solid black");
        Assert.Equal(1002, p.GetBoundingClientRect(e).Width, 1.0);
        (InteractivePage other, MutableNode span) = Make("span", "width:1000px;font-weight:100;min-height:1px");
        Assert.Equal("100", other.GetResolvedValue(span, "font-weight"));
        Assert.Equal(1000, other.GetBoundingClientRect(span).Width, 1.0);
    }
}
