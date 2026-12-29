using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>The resolved style of <c>::marker</c>: the user agent's part of it and the size of its box.</summary>
public sealed class MarkerResolvedStyleTests
{
    [Theory]
    [InlineData("outside", "inline-block")]
    [InlineData("inside", "inline")]
    public void TheUserAgentStylesOfAMarkerAreReported(string position, string display)
    {
        InteractivePage p = Ix.Page($"<ul><li id=a style='list-style:decimal {position}'>x</li></ul>", 400, 300, "li{text-transform:lowercase;text-indent:1px}");

        Assert.Equal(display, Marker("display"));
        Assert.Equal("isolate", Marker("unicode-bidi"));
        Assert.Equal("tabular-nums", Marker("font-variant-numeric"));
        Assert.Equal("none", Marker("text-transform"));
        Assert.Equal("0px", Marker("text-indent"));

        string Marker(string property) => p.GetResolvedValue(Ix.Id(p, "a"), property, PseudoElementTarget.Marker)!;
    }

    [Fact]
    public void AMarkerRevertedToTheUserAgentKeepsItsStyles()
    {
        // CSS Cascade 4 section 7.3.4: revert rolls back to the user agent origin, where these rules are.
        InteractivePage p = Ix.Page("<ul><li id=a>x</li></ul>", 400, 300, "li::marker{all:revert}");

        Assert.Equal("isolate", p.GetResolvedValue(Ix.Id(p, "a"), "unicode-bidi", PseudoElementTarget.Marker));
        Assert.Equal("tabular-nums", p.GetResolvedValue(Ix.Id(p, "a"), "font-variant-numeric", PseudoElementTarget.Marker));
    }

    [Fact]
    public void AMarkerOfTextReportsTheSizeOfItsBox()
    {
        InteractivePage p = Ix.Page("<ul><li id=a style='font:10px/1 monospace;list-style:decimal'></li><li id=b style='list-style:none'></li></ul>", 400, 300);

        // Three glyphs of a monospace face, "1. ", each 0.6em wide.
        string width = p.GetResolvedValue(Ix.Id(p, "a"), "width", PseudoElementTarget.Marker)!;
        Assert.Equal(18, double.Parse(width[..^2], System.Globalization.CultureInfo.InvariantCulture), 0.1);
        Assert.Equal("auto", p.GetResolvedValue(Ix.Id(p, "b"), "width", PseudoElementTarget.Marker));
    }
}
