using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Animations of background positions from opposite edges, of sizes with keywords and of an automatic duration's text.</summary>
public class BackgroundListAnimationTests
{
    [Theory]
    [InlineData("background-position", "center center", "right 20px top 20px", "replace", "calc(62.5% - 5px) calc(37.5% + 5px)")]
    [InlineData("background-position", "initial", "20px 20px", "replace", "calc(0% + 5px) calc(0% + 5px)")]
    [InlineData("background-position", "left 60% top 80%", "right 80% bottom 40%", "add", "90% 95%")]
    [InlineData("background-size", "0px auto, contain", "40px auto, contain", "replace", "10px auto, contain")]
    public void AQuarterOfTheWay(string property, string from, string to, string composite, string expected)
    {
        InteractivePage p = Page(
            "@keyframes k{from{" + property + ":" + from + "}to{" + property + ":" + to + "}}"
            + "#a{background-position:40% 20%;animation:k 100s linear -25s paused;animation-composition:" + composite + "}");
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "a"), property));
    }

    [Theory]
    [InlineData("auto", "0s")]
    [InlineData("auto, auto", "auto")]
    [InlineData("none", "auto")]
    public void AnAutoDurationReadsZeroOnlyOnTheDocumentTimeline(string timeline, string expected)
    {
        InteractivePage p = Page("#a{animation-timeline:" + timeline + ";animation-duration:auto}");
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "a"), "animation-duration"));
    }

    private static InteractivePage Page(string css)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><div id=a></div>"), new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        return p;
    }
}
