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
}
