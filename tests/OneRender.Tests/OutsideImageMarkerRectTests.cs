using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// The rectangle of a <c>::marker</c> with an image in its content: an outside marker is a box of its own, as high as its line (CSS Lists 3
/// section 3), and an inside marker is an inline box, as high as its font.
/// </summary>
public class OutsideImageMarkerRectTests
{
    [Theory]
    [InlineData("outside", true)]
    [InlineData("inside", false)]
    public void TheMarkerRectHoldsItsImageWhenItIsOutside(string position, bool holds)
    {
        // An image that cannot be read is 300 by 150.
        InteractivePage p = Ix.Page("<style>li{font:10px/1 'Liberation Sans';list-style-position:" + position + "}li::marker{content:url(missing.png)}</style><ul><li id=t>x</li></ul>", 800, 600);
        Assert.True(p.Layout.TryGetPseudoElementRect(Ix.Id(p, "t"), PseudoElementTarget.Marker, out var r));
        Assert.Equal(holds, r.Height > 150);
        Assert.True(r.Width >= 300);
        // getComputedStyle(li, "::marker") reports the same box.
        Assert.Equal(holds, double.Parse(p.GetResolvedValue(Ix.Id(p, "t"), "height", PseudoElementTarget.Marker)![..^2], System.Globalization.CultureInfo.InvariantCulture) > 150);
    }
}
