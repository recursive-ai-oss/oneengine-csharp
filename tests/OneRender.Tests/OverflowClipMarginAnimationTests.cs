using OneRender.Animation;
using OneRender.Style;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>overflow-clip-margin</c> animates discretely, as browsers do.</summary>
public class OverflowClipMarginAnimationTests
{
    [Fact]
    public void IsNotInterpolated() => Assert.False(PropertyAnimator.IsInterpolable(PropertyId.OverflowClipMargin));
}
