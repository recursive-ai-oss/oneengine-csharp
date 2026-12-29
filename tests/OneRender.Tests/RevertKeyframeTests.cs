using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The revert keywords in keyframes (CSS Cascade 5 section 7.3).</summary>
public class RevertKeyframeTests
{
    private static (MutableDocument, InteractivePage) Page(string keyframes)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{" + keyframes
            + "}#t{margin-top:4px;animation:k 10s linear -5s paused}</style><body><h1 id=t>x</h1>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        return (md, page);
    }

    [Fact]
    public void RevertIsTheValueWithoutAuthorStyles()
    {
        (MutableDocument md, InteractivePage p) = Page("0%,100%{margin-top:0px}50%{margin-top:revert}");

        // The user-agent sheet gives h1 0.67em of its 32px font.
        Assert.Equal("21.44px", p.GetResolvedValue(StructuralEditEqualityTests.Find(md, "t"), "margin-top"));
    }

    [Fact]
    public void RevertLayerIsTheElementsOwnValue()
    {
        (MutableDocument md, InteractivePage p) = Page("from{margin-top:revert-layer}to{margin-top:14px}");
        Assert.Equal("9px", p.GetResolvedValue(StructuralEditEqualityTests.Find(md, "t"), "margin-top"));
    }
}
