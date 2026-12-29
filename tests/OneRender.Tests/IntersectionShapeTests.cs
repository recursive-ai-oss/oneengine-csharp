using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Intersection of elements without a box of their own, and of roots that do not scroll.</summary>
public class IntersectionShapeTests
{
    private static (bool Hit, IntersectionResult Result) Of(string body, string? root = null)
    {
        InteractivePage p = Ix.Page("<body style=margin:0>" + body, 800, 600, "");
        bool hit = p.Layout.ComputeIntersection(Ix.Id(p, "t"), root is null ? default : Ix.Id(p, root), default, default, out IntersectionResult r);
        return (hit, r);
    }

    [Theory]
    [InlineData("", true, 100)]
    [InlineData("transform='translate(0 80)'", true, 40)]
    [InlineData("transform='translate(0 300)'", false, 0)]
    public void AnSvgShapeIsCutByItsSvg(string transform, bool hit, double height)
    {
        (bool actual, IntersectionResult r) = Of("<svg width=200 height=100 style='display:block'><g id=t " + transform + "><rect x=10 y=0 width=100 height=100 transform='translate(0 -20)'/></g></svg>");
        Assert.Equal(hit, actual);
        if (hit)
        {
            Assert.Equal(height == 100 ? 80 : height, r.IntersectionRect.Height);
        }
    }

    [Fact]
    public void ATableRootWithOverflowScrollKeepsItsBorderBox()
    {
        (bool hit, IntersectionResult r) = Of("<table id=root style='overflow:scroll;border:50px solid;box-sizing:border-box;will-change:transform'><tr><td><span id=t style='position:absolute;width:10px;height:10px;display:block;left:0;top:0'></span></table>", "root");
        Assert.True(hit);
        Assert.Equal(0, r.RootBounds.X);
    }

    [Fact]
    public void AnAncestorClipPathCutsTheTarget()
    {
        Assert.False(Of("<div style='padding:8px;width:0;height:0;clip-path:inset(1000px)'><div id=t style='width:100px;height:100px'></div></div>").Hit);
    }

    [Fact]
    public void WhatASkippedSubtreeHoldsIntersectsNothing()
    {
        var (hit, _) = Of("<div style='content-visibility:hidden;width:100px;height:100px'><div id=t style='width:50px;height:50px'></div></div>");
        Assert.False(hit);
    }

    [Fact]
    public void TheTargetsOwnClipPathCutsIt()
    {
        (bool hit, IntersectionResult r) = Of("<div id=t style='width:100px;height:100px;clip-path:inset(30%)'></div>");
        Assert.True(hit);
        Assert.Equal(40, r.IntersectionRect.Width);
        Assert.Equal(100, r.TargetRect.Width);
    }

    [Fact]
    public void AStrokeWidensTheObservedShape()
    {
        (bool hit, IntersectionResult r) = Of("<svg width=400 height=300 style='display:block'><rect id=t x=50 y=50 width=100 height=100 stroke=green stroke-width=30 /></svg>");
        Assert.True(hit);
        Assert.Equal(35, r.TargetRect.X);
        Assert.Equal(130, r.TargetRect.Width);
    }

    [Fact]
    public void AClipPathAroundADrawnElementCutsWhatIsSeenOfIt()
    {
        (bool hit, IntersectionResult r) = Of("<svg viewBox='0 0 200 100' width=400 style='display:block'><clipPath id=c><circle cx=75 cy=50 r=20 /></clipPath>"
            + "<g clip-path='url(#c)'><rect id=t x=50 y=25 width=100 height=50 /></g></svg>");
        Assert.True(hit);
        Assert.Equal(100, r.TargetRect.X);
        Assert.Equal(200, r.TargetRect.Width);
        Assert.Equal(110, r.IntersectionRect.X);
        Assert.Equal(80, r.IntersectionRect.Width);
    }

    [Fact]
    public void AShapeItsClipPathLeavesNothingOfIsNotIntersecting()
    {
        Assert.False(Of("<svg width=200 height=100><clipPath id=c></clipPath><rect id=t width=50 height=50 clip-path='url(#c)' /></svg>").Hit);
    }
}
