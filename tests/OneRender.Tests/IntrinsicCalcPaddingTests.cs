using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Sizing 3 section 5.2.1: a percentage padding is against zero in an intrinsic contribution, and the fixed terms of a calculation with one stay.</summary>
public class IntrinsicCalcPaddingTests
{
    [Fact]
    public void ABlockContributesTheFixedTermsOfItsCalculatedPadding()
    {
        InteractivePage p = Ix.Page("<div id=w style='width:min-content'><div style='width:100px;box-sizing:content-box;padding:0 calc(10% + 20px)'></div></div>");
        Assert.Equal(140, p.Layout.GetBoundingClientRect(Ix.Id(p, "w")).Width, 3);
    }

    [Fact]
    public void AnAutoRepeatingGridContributesThemToo()
    {
        InteractivePage p = Ix.Page("<div id=w style='width:min-content'><div style='display:grid;grid:repeat(auto-fill,50px)/repeat(auto-fill,100px);max-width:300px;max-height:200px;box-sizing:border-box;padding:calc(10% + 20px)'></div></div>");
        Assert.Equal(240, p.Layout.GetBoundingClientRect(Ix.Id(p, "w")).Width, 3);
    }
}
