using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Script animations of elements inside an inline svg that no declared animation or transition moves (Web Animations 1 section 4.5: any
/// element can be a target).
/// </summary>
public class ScriptedDrawingElementTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnElementOfAStillDrawingAnimates(bool readFirst)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><svg width=20 height=20><g><rect id=a width=10 height=10 /><rect id=b width=5 height=5 /></g></svg>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.Flush();
        page.Advance(0);
        MutableNode a = md.GetElementById("a"), b = md.GetElementById("b");
        var timing = new AnimationTiming { Duration = 1000, Fill = AnimationFill.Forwards };
        foreach (MutableNode rect in new[] { a, b })
        {
            page.Animate(rect, [new AnimationKeyframe().Set("fill", "rgb(0, 0, 0)"), new AnimationKeyframe().Set("fill", "rgb(200, 0, 0)")], timing);
            if (readFirst)
            {
                page.Flush();
            }
        }

        page.Advance(0);
        page.Advance(500);
        Assert.Equal("rgb(100, 0, 0)", page.GetAnimatedValue(a, "fill"));
        Assert.Equal("rgb(100, 0, 0)", page.GetAnimatedValue(b, "fill"));
    }

    [Theory]
    [InlineData("<rect id=r />", "fill")]
    [InlineData("<filter><feFlood id=r /></filter>", "flood-color")]
    public void ACurrentColorKeyframeMixesAsTheElementsColour(string drawing, string property)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><svg>" + drawing + "</svg>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.Flush();
        page.Advance(0);
        MutableNode r = md.GetElementById("r");
        r.SetAttribute("style", "color:rgb(204,0,0)");
        PageAnimation a = page.Animate(r, [new AnimationKeyframe().Set(property, "currentColor"), new AnimationKeyframe().Set(property, "rgb(0,68,0)")], new AnimationTiming { Duration = 10 });
        a.Pause();
        a.CurrentTime = 5;
        Assert.Equal("rgb(102, 34, 0)", page.GetAnimatedValue(r, property));
        r.SetAttribute("style", "color:rgb(0,0,204)");
        Assert.Equal("rgb(0, 34, 102)", page.GetAnimatedValue(r, property));
    }
}
