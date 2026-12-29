using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A change of state starts transitions for the properties that changed and keeps nothing for the others (CSS Transitions 1 section 3).</summary>
public class TransitionUnchangedTests
{
    [Theory]
    [InlineData("transition:opacity 1s", "color:red", false)]
    [InlineData("transition:margin 1s, opacity 1s", "color:red", false)]
    [InlineData("transition:all 1s", "--x:2", false)]
    [InlineData("transition:--y 1s", "--x:2", false)]
    [InlineData("transition:opacity 1s", "opacity:0.5", true)]
    [InlineData("transition:margin 1s", "margin-left:8px", true)]
    [InlineData("transition:all 1s", "color:red", true)]
    [InlineData("transition:border-top-width 1s;border-top-style:solid", "border-top-width:9px", true)]
    public void OnlyAChangeOfATransitionedPropertyStartsOne(string transition, string hover, bool starts)
    {
        InteractivePage p = Ix.Page("<div id=a>a</div>", 400, 300, "div{height:20px;" + transition + "}div:hover{" + hover + "}");

        p.HandlePointer(Ix.Move(5, 12, 0));

        Assert.Equal(starts, p.Page.Motion?.HasLiveEffects ?? false);
    }
}
