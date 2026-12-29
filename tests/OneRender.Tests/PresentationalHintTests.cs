using OneRender.Layout;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Presentational hints and default sizes of legacy elements (HTML rendering §15.3.3 hr, §15.5 embedded content).</summary>
public class PresentationalHintTests
{
    [Fact]
    public void ARuleTakesItsWidthSizeAndAlignmentFromItsAttributes()
    {
        FlexLayoutTests.Lay l = FlexLayoutTests.Run("<div id=c style='width:400px'><hr id=h size=10 width=50% align=right></div>");
        Rect r = l["h"];
        Assert.Equal(202, r.Width, 6); // 50% content width plus the two 1px borders (content-box)
        Assert.Equal(10, r.Height, 6);
        Assert.Equal(l["c"].X + 198, r.X, 6); // flush with the right edge of the 400px container (margin-right 0)
    }

    [Fact]
    public void AnObjectWithNoResourceAndNoFallbackIsAnEmptyReplacedBox()
    {
        FlexLayoutTests.Lay l = FlexLayoutTests.Run("<object id=a></object><object id=b width=70 height=30></object>", "object{display:block}");
        Assert.Equal("300x150 70x30", $"{l["a"].Width}x{l["a"].Height} {l["b"].Width}x{l["b"].Height}");
    }

    [Fact]
    public void ARuleWithANoshadeAttributeTakesItsSizeAsItsBorder()
    {
        // HTML §15.3.11: half the size on every side.
        FlexLayoutTests.Lay l = FlexLayoutTests.Run("<hr id=h noshade size=20 width='100.5 px'><hr id=o size=1>");
        Assert.Equal((120.5, 20d), (l["h"].Width, l["h"].Height));
        Assert.Equal(1, l["o"].Height, 6);
    }

    [Theory]
    [InlineData("0foo")]
    [InlineData("+0%")]
    [InlineData("-0")]
    public void ATableBorderThatParsesAsZeroDrawsNone(string border)
    {
        // HTML §15.3.8 reads the attribute with the rules for parsing non-negative integers.
        FlexLayoutTests.Lay l = FlexLayoutTests.Run("<table id=t cellspacing=0 cellpadding=0 border=" + border + "><td><div style='width:10px;height:10px'></div></table>");
        Assert.Equal((10d, 10d), (l["t"].Width, l["t"].Height));
    }

    [Fact]
    public void AButtonInputKeepsTheLineBreaksOfItsValueAlsoAsAGrid()
    {
        // HTML §15.5.3 button layout.
        var p = Interaction.InteractivePage.Create("<input type=button id=a value='1'><input type=button id=b value='1&#10;2'><input type=button id=c value='1' style='display:grid'>",
            new HtmlPageOptions(Image.FontProviders.CreateDefault()));
        double Height(string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Height;
        Assert.True(Height("b") > Height("a") + 10);
        Assert.Equal(Height("a"), Height("c"), 6);
    }

    [Fact]
    public void TheBorderAttributeOfAnObjectDrawsASolidBorder()
    {
        // HTML §15.4.3: read as a non-negative integer, so a percent sign is ignored.
        FlexLayoutTests.Lay l = FlexLayoutTests.Run("<object id=a width=10 height=10 border=50%></object>", "object{display:block}");
        Assert.Equal((110d, 110d), (l["a"].Width, l["a"].Height));
    }
}
