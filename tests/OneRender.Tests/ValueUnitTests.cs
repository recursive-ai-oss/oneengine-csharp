using System.Linq;
using OneRender.Image;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Font-relative units in <c>font-size</c> and math functions where an integer is wanted (CSS Values 4).</summary>
public sealed class ValueUnitTests
{
    private static string Dump(string html)
    {
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}</style>" + html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        return page.Fragments.Dump();
    }

    [Fact]
    public void LhInFontSizeIsTheParentsLineHeight() =>
        Assert.Contains("box aside [0, 0, 100 x 100]", Dump("<div style='width:100px;line-height:50px'><aside style='height:1em;line-height:42px;font-size:2lh'></aside></div>"), StringComparison.Ordinal);

    [Fact]
    public void AMathFunctionInACounterIsRoundedToAnInteger()
    {
        const string Counted = "<style>#a{counter-reset:a calc(3 + 5)}#a::before{content:counter(a)}#b{counter-reset:b 0;counter-increment:b calc(5 / 2 + 7)}#b::before{content:counter(b)}</style><div id=a></div><div id=b></div>";
        Assert.Equal(Dump("<div>8</div><div>10</div>").Split('\n').Where(l => l.Contains('"')), Dump(Counted).Split('\n').Where(l => l.Contains('"')));
    }

    [Fact]
    public void ChIsMeasuredInTheFamilyAUnicodeRangeSendsTheZeroTo() =>
        Assert.Contains(
            "box div [0, 0, 120",
            Dump("<style>@font-face{font-family:caps;src:local('Liberation Sans');unicode-range:U+41-5A,U+20}</style><div style=\"font:20px caps,'Liberation Mono';width:10ch;height:5px\"></div>"),
            StringComparison.Ordinal);
}
