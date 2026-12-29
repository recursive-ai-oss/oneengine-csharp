using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>@scope with :hover in the scoping root or limit (CSS Cascade 6 section 3.5), restyled as the pointer moves.</summary>
public class ScopeHoverTests
{
    [Theory]
    [InlineData("@scope (.a:hover) { :scope { z-index: 1 } }", "a", "auto", "1")]
    [InlineData("@scope (.a:hover) { :scope .b { z-index: 1 } }", "b", "auto", "1")]
    [InlineData("@scope (.a) to (:scope:hover) { :scope { z-index: 1 } }", "a", "1", "auto")]
    [InlineData("@scope (.a) to (.b:hover) { .b { z-index: 1 } }", "b", "1", "auto")]
    public void ThePointerMovingRestylesWhatTheScopeHolds(string css, string id, string before, string after)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>.a,.b{display:block;width:100px;height:40px}" + css
            + "</style><body style=margin:0><div class=a id=a><div class=b id=b></div></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode target = StructuralEditEqualityTests.Find(md, id);
        Assert.Equal(before, page.GetResolvedValue(target, "z-index"));
        page.HandlePointer(Ix.Move(20, 20, 1));
        Assert.Equal(after, page.GetResolvedValue(target, "z-index"));
        page.HandlePointer(Ix.Move(300, 200, 2));
        Assert.Equal(before, page.GetResolvedValue(target, "z-index"));
    }
}
