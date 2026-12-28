using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Animation and transition events of an element that was taken out of the document and released.</summary>
public class ReleasedAnimationTargetTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RemovingAndReleasingAnAnimatingElementDoesNotThrow(bool flush, bool started)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{to{opacity:0}}div{width:50px;height:50px;animation:k 1s}</style><body><div id=a></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        MutableNode a = md.GetElementById("a");
        var log = new List<string>();
        foreach (string type in new[] { "animationstart", "animationcancel" })
        {
            p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), type, e => log.Add(e.Type));
        }

        if (started)
        {
            p.Advance(0);
            p.Advance(100);
        }

        a.Remove();
        if (flush)
        {
            p.Flush();
        }

        md.Release(a);
        p.Advance(200);
        p.Advance(300);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AListenerMayReleaseAnElementWhoseEventIsStillToCome(bool flush, bool self)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{to{opacity:0}}@keyframes j{to{opacity:0}}div{width:50px;height:50px;animation:k 1s,j 1s}</style><body><div id=a></div><div id=b></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        MutableNode a = md.GetElementById("a"), b = md.GetElementById("b"), gone = self ? a : b;
        int heard = 0;
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "animationstart", _ =>
        {
            if (heard++ == 0)
            {
                gone.Remove();
                if (flush)
                {
                    p.Flush();
                }

                md.Release(gone);
            }
        });
        p.Advance(0);
        p.Advance(100);
        p.Advance(200);
        Assert.True(heard >= 1);
    }
}
