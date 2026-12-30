using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Display 3 section 2.7: block-level children of ruby boxes compute to their inline-level equivalents.</summary>
public class RubyInlinifiedDisplayTests
{
    [Theory]
    [InlineData("<ruby><div id=t></div></ruby>", "inline-block")]
    [InlineData("<ruby><rt><div id=t style='display:flex'></div></rt></ruby>", "inline-flex")]
    [InlineData("<ruby><rt><div id=t style='display:block ruby'></div></rt></ruby>", "ruby")]
    [InlineData("<ruby><div id=t style='display:table'></div></ruby>", "inline-table")]
    [InlineData("<ruby><div id=t style='float:left'></div></ruby>", "block")]
    [InlineData("<ruby style='display:block ruby'><div id=t style='display:grid'></div></ruby>", "inline-grid")]
    [InlineData("<div><div id=t></div></div>", "block")]
    public void TheComputedDisplayIsInlinified(string body, string expected)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html>" + body, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "t"), "display"));
    }
}
