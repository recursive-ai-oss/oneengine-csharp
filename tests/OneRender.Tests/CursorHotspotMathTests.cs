using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS UI 4 section 6.1: a cursor hotspot is a pair of numbers, which may be written as math functions.</summary>
public class CursorHotspotMathTests
{
    [Theory]
    [InlineData("calc(7 * sign(1em - 18px)) 0", "7 0")]
    [InlineData("calc(4 * sibling-index()) 0", "8 0")]
    [InlineData("calc(9) max(1, 2)", "9 2")]
    public void TheComputedValueHoldsTheResolvedNumbers(string written, string computed)
    {
        InteractivePage p = Ix.Page("<div></div><div id=t style='font-size:20px;cursor:url(data:image/x-icon,) " + written + ", auto'></div>");
        Assert.Equal("url(\"data:image/x-icon,\") " + computed + ", auto", p.GetResolvedValue(Ix.Id(p, "t"), "cursor"));
    }
}
