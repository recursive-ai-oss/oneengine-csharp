using Xunit;

namespace OneRender.Tests;

/// <summary>Ruby in vertical text: the column sits on its base like in horizontal text (CSS Ruby 1 section 3.6).</summary>
public class VerticalRubyTests
{
    [Theory]
    [InlineData("vertical-rl")]
    [InlineData("vertical-lr")]
    public void TheBaseStaysInTheLineAndTheAnnotationLiesToItsRight(string mode)
    {
        // Lines of vertical-lr have their over side on the right too (CSS Writing Modes 4 section 6.4).
        TableLayoutTests.Lay lay = TableLayoutTests.Run(
            "<div style='writing-mode:" + mode + ";font:20px/3 serif;height:400px;width:200px'>"
            + "<span id=plain>a</span><ruby><span id=base>b</span><rt><span id=note>c</span></rt></ruby></div>");
        Assert.Equal(lay["plain"].X, lay["base"].X, 1.0);
        Assert.True(lay["note"].X > lay["base"].X);
    }

    [Fact]
    public void TheMarginsOfAnAnnotationHoldItApartFromItsBase()
    {
        const string Body = "<div style='font:20px/1 serif;padding-top:40px'><ruby><span id=base>base</span><rt style='margin:{0}'><span id=note>note</span></rt></ruby></div>";
        TableLayoutTests.Lay plain = TableLayoutTests.Run(Body.Replace("{0}", "0"));
        TableLayoutTests.Lay spaced = TableLayoutTests.Run(Body.Replace("{0}", "10px 0"));
        Assert.Equal(plain["base"].Y - plain["note"].Y + 10, spaced["base"].Y - spaced["note"].Y, 1.0);
    }
}
