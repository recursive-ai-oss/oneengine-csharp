using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Grid 2 §7.2.3.2: a shrink-to-fit grid repeats auto-fill tracks until its definite minimum inline size is covered, also when that
/// minimum is a percentage, or comes from a percentage minimum block size through the preferred aspect ratio, and again when the basis changes.
/// </summary>
public class GridAutoRepeatPercentBoundTests
{
    [Theory]
    [InlineData("grid", "min-width:60%;height:100px", "width:0;height:100px", "width:100px;height:100px")]
    [InlineData("grid-lanes", "min-width:60%;height:100px", "width:0;height:100px", "width:100px;height:100px")]
    [InlineData("grid", "min-height:60%;grid-template-rows:100px;aspect-ratio:1/1", "width:100px;height:0", "width:100px;height:100px")]
    public void TheRepeatCountFollowsThePercentageBasis(string display, string style, string before, string after)
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><div id=t style='" + before + "'><span id=g style='display:inline-" + display
            + ";grid-template-columns:repeat(auto-fill,50px);" + style + "'></span></div>", 800, 600);
        p.SetAttribute(Ix.Id(p, "t"), "style", after);
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "g")).Width, 2);
        p.SetAttribute(Ix.Id(p, "t"), "style", before);
        p.SetAttribute(Ix.Id(p, "t"), "style", after);
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "g")).Width, 2);
    }
}
