using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Rotations about different axes, and the computed value of a small perspective (CSS Transforms 2).</summary>
public class RotationInterpolationTests
{
    [Theory]
    [InlineData("rotate:1 2 3 360deg", "rotate", "0 1 0 100deg", "y 25deg")]
    [InlineData("perspective:0px", "perspective", "10px", "2.5px")]
    public void AQuarterOfTheWay(string from, string property, string to, string expected)
    {
        InteractivePage p = Ix.Page("<style>#a{" + from + ";animation:k 100s -25s linear paused}@keyframes k{to{" + property + ":" + to + "}}</style><div id=a></div>", 800, 600, "");
        p.Advance(0);
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "a"), property));
    }
}
