using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

// CSS Values 4 section 6.1.2: rem is the root element's computed font size, which is the running one while the root animates.
public class RootFontMotionTests
{
    [Theory]
    [InlineData(":root{font-size:1px;animation:k steps(2,end) 1000s -500s}#a{width:1rem}", "", "15px")]
    [InlineData(":root{font-size:1px;animation:k 1000s -500s linear paused}#a{width:2rem}", "", "30px")]
    [InlineData(":root{font-size:20px}:root.go{transition:font-size steps(2,start) 10s;font-size:30px}#a{width:1rem}", "go", "25px")]
    public void RemFollowsTheRunningRootFontSize(string css, string then, string expected)
    {
        InteractivePage p = Ix.Page("<style>@keyframes k{from{font-size:10px}to{font-size:20px}}" + css + "</style><div id=a></div>");
        if (then.Length > 0)
        {
            Assert.Equal("20px", p.GetResolvedValue(Ix.Id(p, "a"), "width"));
            p.SetAttribute(p.Page.Document.DocumentElement, "class", then);
        }

        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "a"), "width"));
        p.Advance(0);
        Assert.Equal(expected, p.GetAnimatedValue(Ix.Id(p, "a"), "width"));
    }
}
