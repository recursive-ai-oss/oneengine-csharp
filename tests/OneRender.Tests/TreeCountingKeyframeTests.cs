using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>sibling-index() in keyframes (CSS Values 5, tree-counting functions) counts the animated element's siblings.</summary>
public class TreeCountingKeyframeTests
{
    [Fact]
    public void ARegisteredPropertyCountsItsElementAndFollowsSiblingsThatGo()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>@property --n{syntax:'<number>';initial-value:0;inherits:false}"
            + "@keyframes k{from{--n:sibling-index()}to{--n:13}}#t{animation:k 1000s step-end}</style><body><div><div id=first></div><div></div><div id=t></div></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        MutableNode t = StructuralEditEqualityTests.Find(md, "t");
        Assert.Equal("3", p.GetResolvedValue(t, "--n"));
        StructuralEditEqualityTests.Find(md, "first").Remove();
        Assert.Equal("2", p.GetResolvedValue(t, "--n"));
    }

    [Fact]
    public void APropertyWithoutABoxSlotCountsItsElementToo()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{from{text-size-adjust:calc(50% * sibling-index())}to{text-size-adjust:90%}}#t{animation:k 1000s step-end}</style>"
            + "<body><div><div id=first></div><div></div><div id=t></div></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        MutableNode t = StructuralEditEqualityTests.Find(md, "t");
        Assert.Equal("150%", p.GetAnimatedValue(t, "text-size-adjust"));
        StructuralEditEqualityTests.Find(md, "first").Remove();
        Assert.Equal("100%", p.GetAnimatedValue(t, "text-size-adjust"));
    }

    [Fact]
    public void APaletteMixWorksOutItsPercentageAndFollowsSiblingsThatGo()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{from{font-palette:palette-mix(in lch, --A calc(5% * sibling-index()), --B 80%)}"
            + "to{font-palette:palette-mix(in lch, --A 90%, --B 10%)}}#t{animation:k 1000s step-end}#s{font-palette:palette-mix(in lch, --A calc(5% * sibling-index()), --B 80%)}</style>"
            + "<body><div><div id=first></div><div></div><div id=s></div><div id=t></div></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        MutableNode t = StructuralEditEqualityTests.Find(md, "t");
        Assert.Equal("palette-mix(in lch, --A 20%, --B 80%)", p.GetResolvedValue(t, "font-palette"));
        Assert.Equal("palette-mix(in lch, --A 15%, --B 80%)", p.GetResolvedValue(StructuralEditEqualityTests.Find(md, "s"), "font-palette"));
        StructuralEditEqualityTests.Find(md, "first").Remove();
        Assert.Equal("palette-mix(in lch, --A 15%, --B 80%)", p.GetResolvedValue(t, "font-palette"));
        Assert.Equal("palette-mix(in lch, --A 10%, --B 80%)", p.GetResolvedValue(StructuralEditEqualityTests.Find(md, "s"), "font-palette"));
    }
}
