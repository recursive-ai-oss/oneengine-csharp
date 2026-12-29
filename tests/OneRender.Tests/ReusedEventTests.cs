using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A host may keep an object of its own on an event; the engine's next dispatch of the same instance starts without it.</summary>
public class ReusedEventTests
{
    [Fact]
    public void ANonComposedEventInAShadowTreeComesBackAsTheEnginesOwn()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body><div id=host></div>");
        MutableNode root = StructuralEditEqualityTests.Find(md, "host").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerHtml("<div id=s style='overflow:scroll;height:100px'><div style='height:900px'></div></div>");
        OneRender.Interaction.InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        MutableNode scroller = root.FirstChild;
        var seen = new List<bool>();
        scroller.AddEventListener("scroll", e =>
        {
            seen.Add(e.HostData is OneRender.Interaction.DomEvent);
            e.HostData = "kept by the host";
        });

        p.ScrollTo(scroller, new OneRender.Interaction.ScrollToOptions { Top = 100 });
        p.Advance(16);
        p.ScrollTo(scroller, new OneRender.Interaction.ScrollToOptions { Top = 200 });
        p.Advance(32);

        Assert.Equal([true, true], seen);
    }
}
