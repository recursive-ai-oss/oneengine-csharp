using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>HTML rendering section 15.5: a list box keeps the width of its options as a block-level box too.</summary>
public class ListBoxWidthTests
{
    [Theory]
    [InlineData("block")]
    [InlineData("grid")]
    [InlineData("flex")]
    public void ABlockLevelListBoxDoesNotFillTheLine(string display)
    {
        InteractivePage p = Ix.Page("<select multiple id=c style='padding:0;contain:size;contain-intrinsic-size:55px 66px;display:" + display + "'></select>", 600, 600);
        Assert.Equal(57, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}
