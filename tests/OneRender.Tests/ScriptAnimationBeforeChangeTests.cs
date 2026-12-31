using OneRender.Animation;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// An animation made before a pending change of the document takes its place ahead of that change (CSS Transitions 1 section 3); the
/// text that inherits its values is laid out with them all the same.
/// </summary>
public class ScriptAnimationBeforeChangeTests
{
    [Theory]
    [InlineData("text appended")]
    [InlineData("attribute set")]
    public void InheritedValuesReachTheTextBelowTheAnimatedElement(string edit)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=t>ABCD</div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        double Width()
        {
            Node text = p.Page.Document.GetElementById("t").FirstChild;
            return p.Layout.GetRangeBoundingClientRect(text, 0, text, 4).Width;
        }

        double plain = Width();
        PageAnimation a = p.Animate(md.Root.QuerySelector("#t")!, [new AnimationKeyframe().Set("letter-spacing", "0px"), new AnimationKeyframe().Set("letter-spacing", "40px")], new AnimationTiming { Duration = 40 });
        a.Pause();
        a.CurrentTime = 20;
        MutableNode body = md.Root.QuerySelector("body")!;
        if (edit == "text appended")
        {
            body.AppendChild(md.CreateTextNode("\n"));
        }
        else
        {
            body.SetAttribute("class", "x");
        }

        p.Flush();
        Assert.Equal(plain + 4 * 20, Width(), 0.01);
    }
}
