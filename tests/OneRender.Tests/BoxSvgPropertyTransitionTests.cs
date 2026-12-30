using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Properties no box draws transition on an element outside a drawing for <c>getComputedStyle()</c> (CSS Transitions 1 §3, where the
/// list names them).
/// </summary>
public class BoxSvgPropertyTransitionTests
{
    // The new value and a half-elapsed transition arrive in one change (negative delay), so the value at the change is the 50% value.
    private static string? AtHalf(string property, string from, string to)
    {
        string css = "#a{width:50px;height:50px;" + property + ":" + from + "}#a:hover{" + property + ":" + to + ";transition:" + property + " 1s -500ms linear}";
        string html = Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + "<div id=a></div></body></html>";
        var p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        p.Advance(0);
        p.HandlePointer(Ix.Move(10, 10, 100));
        p.Advance(100);
        return p.GetAnimatedValue(Ix.Id(p, "a"), property);
    }

    [Theory]
    [InlineData("fill", "rgb(255, 255, 0)", "rgb(0, 128, 0)", "rgb(128, 192, 0)")]
    [InlineData("stroke-width", "2px", "6px", "4px")]
    [InlineData("dynamic-range-limit", "no-limit", "standard", "dynamic-range-limit-mix(standard 50%, no-limit 50%)")]
    public void ANamedPropertyIsHalfWay(string property, string from, string to, string expected) =>
        Assert.Equal(expected, AtHalf(property, from, to));
}
