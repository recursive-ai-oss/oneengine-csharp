using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Only the properties that apply to ::marker animate there (CSS Pseudo-Elements 4 section 4.1).</summary>
public class MarkerAnimationTests
{
    [Fact]
    public void AnOpacityAnimationLeavesTheMarkerOpaqueAndItsColorStillAnimates()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes a{from,to{opacity:.5;color:rgb(0, 128, 0)}}li::marker{animation:a 2000s -1000s linear}</style><ul><li id=t>Item</li></ul>");
        var page = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        page.Flush();
        page.Advance(0);
        MutableNode item = md.GetElementById("t");
        Assert.Equal("rgb(0, 128, 0)", page.GetResolvedValue(item, "color", PseudoElementTarget.Marker));
        Assert.Equal("1", page.GetResolvedValue(item, "opacity", PseudoElementTarget.Marker));
    }
}
