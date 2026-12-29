using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A fieldset's overflow and columns apply to its anonymous content box (HTML rendering section, the fieldset element), so that box is the
/// scroll container whose markers the fieldset's <c>scroll-marker-group</c> holds (CSS Overflow 5 section 3).
/// </summary>
public class FieldsetScrollMarkerTests
{
    private static InteractivePage Open(string style, string content) =>
        InteractivePage.Create(
            $"<style>#f {{ overflow: hidden; scroll-marker-group: before; padding: 0; width: 400px; height: 100px; {style} }}"
            + "#f::scroll-marker-group { display: flex; height: 40px; }"
            + "#f > div::scroll-marker { display: block; width: 25px; height: 20px; content: ''; }"
            + $"#f::column::scroll-marker {{ width: 25px; height: 20px; content: ''; }}</style><fieldset id=f>{content}</fieldset>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 700, ViewportHeight = 500 });

    private static int Markers(InteractivePage p) => p.GetScrollControls(Ix.Id(p, "f")).Count(c => c.Kind == ScrollControlKind.Marker);

    [Fact]
    public void AFieldsetHasMarkersForTheElementsItsContentBoxScrolls()
    {
        InteractivePage p = Open(string.Empty, "<legend>L</legend><div style='height:100px'></div><div style='height:100px'></div>");
        Assert.Equal(2, Markers(p));
    }

    [Fact]
    public void AMulticolFieldsetHasMarkersForItsColumns()
    {
        InteractivePage p = Open("columns: 2; column-fill: auto; column-gap: 0;", "<div style='height:300px'></div>");
        Assert.True(Markers(p) > 1);
    }
}
