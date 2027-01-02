using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>The canonical computed text of values that have many spellings.</summary>
public class ComputedCanonicalValueTests
{
    private static string Value(string property, string written, string extra = "")
    {
        InteractivePage p = Ix.Page("<div id=t style='font-size:40px;" + extra + property + ":" + written + "'></div>", 400, 300);
        return p.GetResolvedValue(Ix.Id(p, "t"), property)!;
    }

    [Theory]
    [InlineData("rect(0px 3em 2% 1px)", "inset(0px calc(100% - 120px) 98% 1px)")]
    [InlineData("rect(0px calc(100% - 20px) 2% 3em)", "inset(0px calc(0% + 20px) 98% 120px)")]
    [InlineData("xywh(0px 1px 2% 3em)", "inset(1px 98% calc(100% - 121px) 0px)")]
    [InlineData("circle(closest-side at right 80px bottom 70%)", "circle(at calc(100% - 80px) 30%)")]
    [InlineData("circle() margin-box", "circle()")]
    [InlineData("polygon(evenodd round 6pt, 1px 2px, 3em 4em)", "polygon(evenodd round 8px, 1px 2px, 120px 160px)")]
    [InlineData("path(&quot;M10,10h80v80h-80z&quot;)", "path(\"M 10 10 H 90 V 90 H 10 Z\")")]
    [InlineData("shape(from 10px 10px, arc to 50px 4px of 10px small ccw rotate 0deg)", "shape(from 10px 10px, arc to 50px 4px of 10px)")]
    public void ShapeOutside(string written, string expected) => Assert.Equal(expected, Value("shape-outside", written));

    // CSS Values 4 section 10.12: a calculation in an integer's place is clamped to what the function takes.
    [Theory]
    [InlineData("steps(calc(2 * sign(1em - 1000px)), jump-none)", "steps(2, jump-none)")]
    [InlineData("steps(calc(2 * sign(1em - 1000px)), start)", "steps(1, start)")]
    public void CalculatedStepCounts(string written, string expected) => Assert.Equal(expected, Value("transition-timing-function", written));

    // CSS Borders 4 section 7: default reference boxes are left out and two alike shapes are one.
    [Theory]
    [InlineData("circle() half-border-box", "circle()")]
    [InlineData("circle(closest-corner) border-box", "circle(closest-corner) border-box")]
    [InlineData("circle() border-box circle() border-box", "circle() border-box")]
    [InlineData("circle() border-box inset(1px) padding-box", "circle() inset(1px)")]
    public void BorderShape(string written, string expected) => Assert.Equal(expected, Value("border-shape", written));

    [Theory]
    [InlineData("radial-gradient(at center, red, blue)", "radial-gradient(rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("radial-gradient(ellipse farthest-corner at 10%, red, blue)", "radial-gradient(at 10% 50%, rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("linear-gradient(to bottom, red, blue)", "linear-gradient(rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("linear-gradient(to bottom left, red, blue)", "linear-gradient(to left bottom, rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("conic-gradient(from 0.5turn at center, red, blue)", "conic-gradient(from 180deg, rgb(255, 0, 0), rgb(0, 0, 255))")]
    // CSS Images 4 section 3.3: math on percentages alone computes to a percentage, as a plain one does.
    [InlineData("conic-gradient(red calc(100% / 2), blue calc(90deg + 25%))", "conic-gradient(rgb(255, 0, 0) 50%, rgb(0, 0, 255) 180deg)")]
    public void Gradients(string written, string expected) => Assert.Equal(expected, Value("background-image", written));

    [Theory]
    [InlineData("rotate", "400grad x", "x 360deg")]
    [InlineData("rotate", "0 0 -1 90deg", "-90deg")]
    [InlineData("will-change", "scroll-position, contents", "scroll-position, contents")]
    // CSS Values 4 section 6.1.1: a font-relative length in a font property is of the parent's font, here the initial 16px.
    [InlineData("font-variation-settings", "\"wght\" 100, \"wdth\" 200, \"wght\" calc(1em / 1px)", "\"wdth\" 200, \"wght\" 16")]
    [InlineData("animation-timing-function", "linear(0% 0, 100% 1)", "linear(0 0%, 1 100%)")]
    [InlineData("animation-timing-function", "steps(calc(5 / 2), start)", "steps(3, start)")]
    [InlineData("grid-template-rows", "1px [a] repeat(1, 2px 3px) [b] 4px", "1px [a] repeat(1, 2px 3px) [b] 4px")]
    public void Other(string property, string written, string expected) => Assert.Equal(expected, Value(property, written));
}
