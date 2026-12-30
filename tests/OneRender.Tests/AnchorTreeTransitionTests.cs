using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Anchor names are tree-scoped, so one text declared in two trees gives two values (CSS Scoping 1 §3.1).</summary>
public class AnchorTreeTransitionTests
{
    [Fact]
    public void TheSameFunctionDeclaredInAnOuterTreeStartsAnotherTransition()
    {
        MutableDocument md = MutableDocument.Parse("<!doctype html><style>body{margin:0}#a{width:100px;height:100px;anchor-name:--a}" +
            "#host.after::part(t){left:anchor(--a left)}</style><div id=a></div><div id=host></div>");
        MutableNode host = md.Root.GetElementById("host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerHtml("<style>#b{margin-left:200px;width:100px;height:100px;anchor-name:--a}#t{position:fixed;top:300px;width:10px;height:10px;" +
            "left:400px;transition:left 10s -5s linear}#t.after{left:anchor(--a left)}</style><div id=b></div><div id=t part=t></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        p.Advance(0);
        MutableNode t = root.FirstChild.NextSibling.NextSibling;
        Assert.Equal(400, p.Layout.OffsetLeft(t));

        t.SetAttribute("class", "after");
        Assert.Equal(300, p.Layout.OffsetLeft(t));

        host.SetAttribute("class", "after");
        Assert.Equal(150, p.Layout.OffsetLeft(t));
    }

    // The option is settled again against the value the new transition holds; nothing has shown that transition, so the correction
    // starts from where the first one did.
    [Fact]
    public void ACorrectedTargetWithinOneFlushStartsFromTheSameValue()
    {
        MutableDocument md = MutableDocument.Parse("<!doctype html><style>body{margin:0}#cb{position:relative;width:400px;height:250px}#cb.shrink{width:325px}"
            + "#a{position:absolute;width:50px;height:50px;left:250px;top:50px;anchor-name:--a}"
            + "#t{position-anchor:--a;position:absolute;left:anchor(right);top:anchor(top);width:50px;height:50px}"
            + "#t.fallback{position-try-fallbacks:flip-start}#t.anim{transition:left 1000s steps(2,start)}</style><div id=cb><div id=a></div><div id=t></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        p.Advance(0);
        MutableNode t = md.Root.GetElementById("t");
        Assert.Equal(300, p.Layout.OffsetLeft(t));

        md.Root.GetElementById("cb").SetAttribute("class", "shrink");
        t.SetAttribute("class", "fallback anim");
        Assert.Equal(275, p.Layout.OffsetLeft(t));
    }
}
