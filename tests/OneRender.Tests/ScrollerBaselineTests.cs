using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Box Alignment 3 section 9.1: a scroll container's baseline is kept within its border box.</summary>
public class ScrollerBaselineTests
{
    [Theory]
    [InlineData("inline-flex", "hidden")]
    [InlineData("inline-flex", "scroll")]
    [InlineData("inline-grid", "auto")]
    public void AnInlineScrollContainerSitsNoLowerThanItsBottomEdge(string display, string overflow)
    {
        InteractivePage p = Ix.Page("<div id=t style='font:10px/1 sans-serif'>" +
            $"<div style='display:{display};overflow:{overflow};height:40px;align-items:center'><div style='width:10px;height:100px'></div></div></div>" +
            "<div id=r style='font:10px/1 sans-serif'><div style='display:inline-block;overflow:hidden;height:40px'><div style='width:10px;height:100px'></div></div></div>", 600, 600);
        Assert.Equal(p.Layout.GetBoundingClientRect(Ix.Id(p, "r")).Height, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Height);
    }
}
