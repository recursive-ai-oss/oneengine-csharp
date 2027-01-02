using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Logical 1 section 4: a logical property in a keyframe stands for the physical one the element's writing mode and direction give it, as they are now.</summary>
public class LogicalKeyframeRemapTests
{
    [Theory]
    [InlineData("animation:a 10s -5s paused linear")]
    [InlineData("animation:a 10s -20s linear forwards")]
    public void ChangingTheWritingModeMovesTheAnimationToTheOtherAxis(string animation)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<style>@keyframes a{from{block-size:0px}to{block-size:100px}}</style><div id=d style='width:0px;height:0px;" + animation + "'></div>"), new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        MutableNode d = p.MutableDocument!.GetElementById("d");
        string moved = p.GetResolvedValue(d, "height")!;
        Assert.NotEqual("0px", moved);
        d.SetAttribute("style", "writing-mode:vertical-rl;width:0px;height:0px;" + animation);
        Assert.Equal(moved, p.GetResolvedValue(d, "width"));
        Assert.Equal("0px", p.GetResolvedValue(d, "height"));
    }
}
