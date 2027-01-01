using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Important declarations beat animations, also when they arrive or leave while the animation runs (CSS Cascade 4 section 6.4).</summary>
public class AnimationImportantTests
{
    [Theory]
    [InlineData("opacity", "1", "0.5")]
    [InlineData("transform", "none", "matrix(1, 0, 0, 1, 150, 0)")]
    [InlineData("width", "100px", "150px")]
    public void AnImportantDeclarationAddedWhileRunningWins(string property, string important, string animated)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes a { from { opacity: 0; transform: translateX(100px); width: 100px } to { opacity: 1; transform: translateX(200px); width: 200px } }"
            + " #t { width: 100px; height: 100px; animation: a 2000s -1000s linear } .u { " + property + ": " + important + " !important }</style><div id=t></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        Assert.Equal(animated, page.GetResolvedValue(t, property));
        t.SetAttribute("class", "u");
        page.Flush();
        page.Advance(16);
        Assert.Equal(important, page.GetResolvedValue(t, property)?.Split(".00")[0]);
        t.SetAttribute("class", "");
        page.Flush();
        page.Advance(16);
        Assert.StartsWith(animated[..3], page.GetResolvedValue(t, property));
    }

    // CSS Animations 1 section 3: !important declarations in a keyframe are ignored.
    [Fact]
    public void AnImportantDeclarationInAKeyframeIsIgnored()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes a { from, to { opacity: 0 !important; width: 150px; height: 9px !important } }"
            + " #t { width: 100px; height: 100px; animation: a 2000s linear }</style><div id=t></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        page.Advance(16);
        MutableNode t = md.GetElementById("t");
        Assert.Equal("1", page.GetResolvedValue(t, "opacity"));
        Assert.Equal("150px", page.GetResolvedValue(t, "width"));
        Assert.Equal("100px", page.GetResolvedValue(t, "height"));
    }

    [Fact]
    public void AnImportantDeclarationAlsoBeatsAScriptAnimation()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>#t { width: 100px; height: 100px } .u { opacity: 1 !important }</style><div id=t></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        AnimationKeyframe half = new AnimationKeyframe().Set("opacity", "0.5");
        page.Animate(t, [half, half], new AnimationTiming { Duration = 100000 }, AnimationComposite.Replace);
        page.Advance(16);
        Assert.Equal("0.5", page.GetResolvedValue(t, "opacity"));
        t.SetAttribute("class", "u");
        page.Flush();
        page.Advance(32);
        Assert.Equal("1", page.GetResolvedValue(t, "opacity"));
    }

    // A visited link paints its :visited colors, and an important one there holds against the animation (Selectors 4 section 8.3).
    [Theory]
    [InlineData("!important", 255)]
    [InlineData("", 100)]
    public void AnImportantVisitedColorBeatsTheAnimation(string importance, int red)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}@keyframes a { from, to { color: rgb(100, 0, 0) } }"
            + " a { animation: a 1000s linear; font-size: 60px; display: block; width: 100px; height: 100px } a:visited { color: rgb(255, 255, 0) " + importance + " }"
            + " a span { display: block; width: 100px; height: 100px; background: currentColor }</style><a href=/seen><span></span></a>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.SetVisitedLinks(_ => true);
        page.Flush();
        page.Advance(0);
        page.Advance(16);
        var list = new RetainedDisplayList();
        page.Repaint(new Painter(), list, new PaintOptions(100, 100) { Fonts = page.Page.Options.Fonts });
        RgbaImage image = DisplayListRasterizer.Render(list.Current, 100, 100, new RasterOptions());
        Assert.Equal(red, image.Pixels[(50 * 100 + 50) * 4]);
    }
}
