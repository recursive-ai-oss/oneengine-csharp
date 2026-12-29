using System;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace OneRender.Tests;

/// <summary>The canonical text of <c>calc-size()</c> (CSS Sizing 4 section 7.2) and of calculations over tree-counting functions.</summary>
public class CalcSizeSerializationTests
{
    private static string Specified(string property, string css) => SpecifiedValueText.Serialize(property, CssTree.ParseComponentValueList(css).Values);

    [Theory]
    [InlineData("calc-size(min-content, size * 2)", "calc-size(min-content, 2 * size)")]
    [InlineData("calc-size(max-content, size / 2)", "calc-size(max-content, 0.5 * size)")]
    [InlineData("calc-size(fit-content, 30px + size / 2)", "calc-size(fit-content, 30px + (0.5 * size))")]
    [InlineData("calc-size(any, 50px + 30%)", "calc-size(any, 30% + 50px)")]
    [InlineData("calc-size(calc-size(2in, 30px), 25em)", "calc-size(calc-size(192px, 30px), 25em)")]
    [InlineData("calc(1px * sibling-index( ))", "calc(1px * sibling-index())")]
    [InlineData("calc(sibling-count() * 1px + 2px)", "calc(2px + (1px * sibling-count()))")]
    public void SpecifiedValuesAreSimplified(string css, string expected) => Assert.Equal(expected, Specified("width", css));

    [Theory]
    [InlineData("max-height", "calc-size(auto, size)", false)]
    [InlineData("width", "calc-size(any, size)", false)]
    [InlineData("width", "calc-size(none, size)", false)]
    [InlineData("width", "calc-size(content, size)", false)]
    [InlineData("width", "calc-size(0, 0px)", false)]
    [InlineData("flex-basis", "calc-size(content, size)", true)]
    [InlineData("min-width", "calc-size(auto, size)", true)]
    [InlineData("width", "calc-size(0px, 0px)", true)]
    [InlineData("width", "calc-size(calc-size(2in, 30px), 25em)", true)]
    [InlineData("width", "calc-size(50px + 30%, size)", true)]
    public void SupportsKnowsWhatIsValid(string property, string value, bool valid) =>
        Assert.Equal(valid, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));

    private static InteractivePage Page(string css) => InteractivePage.Create(
        Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + "<div id=box></div></body></html>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });

    [Theory]
    [InlineData("max-width", "calc-size(auto, size)")]
    [InlineData("width", "calc-size(any, size)")]
    [InlineData("width", "calc-size(0px, 0)")]
    [InlineData("width", "calc-size(auto, sibling)")]
    [InlineData("width", "calc-size(auto, 5)")]
    [InlineData("width", "calc-size(5, size)")]
    public void InvalidValuesDrop(string property, string value)
    {
        InteractivePage p = Page($"#box{{{property}:123px;{property}:{value}}}");
        Assert.Equal("123px", p.GetResolvedValue(Ix.Id(p, "box"), property));
    }

    [Theory]
    [InlineData("calc-size(auto, size / 0)")]
    [InlineData("calc-size(auto, -1px / 0)")]
    [InlineData("calc-size(any, 1% / 0)")]
    public void ANonFiniteCalculationIsWrittenAsValidCss(string value)
    {
        InteractivePage p = Page($"#box{{width:{value}}}");
        string text = p.GetResolvedValue(Ix.Id(p, "box"), "width")!;
        Assert.DoesNotContain("infinitypx", text, StringComparison.Ordinal);
        Assert.DoesNotContain("infinity%", text, StringComparison.Ordinal);
        Assert.True(DeclarationSupport.IsSupported("width", CssTree.ParseComponentValueList(text).Values), text);
    }

    [Theory]
    [InlineData("calc-size(auto, 5)")]
    [InlineData("calc-size(5, size)")]
    [InlineData("calc-size(auto, sibling-index())")]
    public void ANumberSubstitutedByVarIsNotALength(string value)
    {
        InteractivePage p = Page($"#box{{--v:{value};width:123px;width:var(--v)}}");
        Assert.Equal("400px", p.GetResolvedValue(Ix.Id(p, "box"), "width"));
    }

    [Fact]
    public void DeeplyNestedBasesAreRejected()
    {
        string value = "10px";
        for (int i = 0; i < 5000; i++)
        {
            value = "calc-size(" + value + ", size)";
        }

        InteractivePage p = Page("#box{width:123px;width:" + value + "}");
        Assert.Equal("123px", p.GetResolvedValue(Ix.Id(p, "box"), "width"));
    }

    [Fact]
    public void DeeplyNestedBasesStayAsWrittenInSpecifiedText()
    {
        string value = "10px";
        for (int i = 0; i < 250; i++)
        {
            value = "calc-size(" + value + ", size)";
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(value, Specified("width", value));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4L << 20);
    }

    [Fact]
    public void ABasisWithSomethingAfterItsFunctionIsInvalid() =>
        Assert.False(DeclarationSupport.IsSupported("width", CssTree.ParseComponentValueList("calc-size(calc-size(auto, size) x, size)").Values));

    // Each case is a pair of keyframes and the calc-size() three quarters of the way between them.
    [Theory]
    [InlineData("height", "auto", "calc-size(any, 0px)", "calc-size(auto, 0px + (0.25 * size))")]
    [InlineData("height", "calc-size(min-content, size * 4)", "calc-size(calc-size(min-content, size + 20px), 2 * size)", "calc-size(min-content, size + (1.5 * (20px + size)))")]
    [InlineData("width", "calc-size(any, 20px)", "calc-size(calc-size(fit-content, 40px), size)", "calc-size(fit-content, 35px)")]
    [InlineData("width", "calc-size(50%, size)", "calc-size(calc-size(45%, (2 * size)), size + 20px)", "calc-size(100%, (0.125 * size) + (0.75 * (20px + (0.9 * size))))")]
    [InlineData("width", "calc-size(40%, size)", "calc-size(calc-size(10px, (2 * size)), size + 20px)", "calc-size(100%, 30px + (0.1 * size))")]
    [InlineData("width", "calc-size(80px, size)", "calc-size(calc-size(10px, (2 * size)), size + 20px)", "calc-size(any, 50px)")]
    public void InterpolationExpandsTheBasis(string property, string from, string to, string expected)
    {
        InteractivePage p = Page("#box{display:none}");
        PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set(property, from), new AnimationKeyframe().Set(property, to)],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = 750;
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "box"), property));
    }
}
