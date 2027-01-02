using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Keyframes at one offset with the same easing written differently are one keyframe.</summary>
public class KeyframeEasingGroupTests
{
    [Fact]
    public void EquivalentEasingsMerge()
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{from{margin-top:0;animation-timing-function:steps(1,end)}from{margin-left:0;animation-timing-function:step-end}"
                + "from{margin-right:0;animation-timing-function:steps(1)}to{margin-top:20px;margin-left:20px;margin-right:20px}}#a{animation:k 100s}</style><div id=a></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        Assert.Equal(2, p.GetAnimations()[0].GetKeyframes().Count);
    }
}
