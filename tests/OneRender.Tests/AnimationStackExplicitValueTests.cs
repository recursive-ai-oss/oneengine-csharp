using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>A value written in a keyframe of a higher animation stays that value, though the element's own is the same (CSS Animations 1 §4.2).</summary>
public class AnimationStackExplicitValueTests
{
    [Fact]
    public void FromNoneReplacesTheLowerAnimation()
    {
        const string html = "<!DOCTYPE html><style>#box{width:50px;height:50px;animation:100s linear -50s below, 100s linear -50s above}"
            + "@keyframes below{to{transform:translateX(40px)}}@keyframes above{from{transform:none}to{transform:translateX(100px)}}</style><body><div id=box></div>";
        var page = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200 });
        Assert.Equal("matrix(1, 0, 0, 1, 50, 0)", page.GetResolvedValue(Ix.Id(page, "box"), "transform"));
    }
}
