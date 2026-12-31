using System.Linq;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>The column markers of a multicol inside a scroll container are in that container's group and scroll it (CSS Overflow 5 section 3).</summary>
public class NestedColumnMarkerTests
{
    private const string Css = "#s{overflow:hidden;height:100px;border:15px solid;scroll-marker-group:before;line-height:20px}"
        + "#m{columns:3;column-fill:auto;column-gap:0;width:420px;height:100px;margin:50px 0 0 100px}"
        + "#s::scroll-marker-group{display:flex;justify-content:space-between;height:50px}"
        + "#m::column::scroll-marker{content:'*';display:block;width:50px;height:50px}";

    [Fact]
    public void AMarkerScrollsTheContainerToItsColumn()
    {
        string lines = string.Concat(Enumerable.Range(0, 21).Select(i => "line<br>"));
        InteractivePage p = Ix.Page("<div style=width:450px><div id=s><div id=m>" + lines + "</div></div></div>", 800, 600, Css);
        var s = Ix.Id(p, "s");
        foreach ((double click, double left) in new[] { (110.0, 240.0), (210, 380), (10, 100), (410, 380) })
        {
            p.HandlePointer(Ix.Down(click, 10));
            p.HandlePointer(Ix.Up(click, 10));
            Assert.Equal((left, 50d), (p.Layout.ScrollLeft(s), p.Layout.ScrollTop(s)));
        }
    }
}
