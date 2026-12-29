using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Animations and transitions on the parts of a select with its base appearance: its picker, picker icon and check marks.</summary>
public class SelectPartAnimationTests
{
    private const string Base = "body{font:16px/20px sans-serif}select,::picker(select){appearance:base-select}";

    private static InteractivePage Page(string style) => Ix.Page("<select id=s><option id=a selected>One</option></select>", 600, 400, Base + style);

    private static void Open(InteractivePage p)
    {
        p.Focus(Ix.Id(p, "s"));
        p.HandleKey(Ix.Key("ArrowDown"));
    }

    private static AnimationKeyframe[] Colors() =>
    [
        new AnimationKeyframe().Set("color", "rgb(0, 100, 200)"),
        new AnimationKeyframe().Set("color", "rgb(200, 0, 100)"),
    ];

    [Theory]
    [InlineData(PseudoElementTarget.PickerIcon, "s", false)]
    [InlineData(PseudoElementTarget.Picker, "s", true)]
    [InlineData(PseudoElementTarget.Checkmark, "a", true)]
    public void AScriptAnimatesAPart(PseudoElementTarget part, string id, bool open)
    {
        InteractivePage p = Page(string.Empty);
        if (open)
        {
            Open(p);
        }

        p.Animate(Ix.Id(p, id), part, Colors(), new AnimationTiming { Duration = 2, Delay = -1 });
        Assert.Equal("rgb(100, 50, 150)", p.GetResolvedValue(Ix.Id(p, id), "color", part));
    }

    [Theory]
    [InlineData("::picker(select)", PseudoElementTarget.Picker, "s")]
    [InlineData("select::picker-icon", PseudoElementTarget.PickerIcon, "s")]
    [InlineData("option::checkmark", PseudoElementTarget.Checkmark, "a")]
    public void AStyleSheetAnimatesAPart(string selector, PseudoElementTarget part, string id)
    {
        InteractivePage p = Page("@keyframes c{from{color:rgb(0,100,200)}to{color:rgb(200,0,100)}}" + selector + "{animation:c 2s -1s linear paused}");
        Open(p);
        Assert.Equal("rgb(100, 50, 150)", p.GetResolvedValue(Ix.Id(p, id), "color", part));
    }

    // CSS 2 section 6.2: an option inherits from the picker it is in, while the picker's color moves too.
    [Fact]
    public void AnOptionFollowsThePickersAnimation()
    {
        InteractivePage p = Page("@keyframes c{from{color:rgb(0,100,200)}to{color:rgb(200,0,100)}}::picker(select){animation:c 2s -1s linear paused}");
        Open(p);
        Assert.Equal("rgb(100, 50, 150)", p.GetResolvedValue(Ix.Id(p, "a"), "color"));
    }
}
