using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Values 5 §8.7.2: text that an <c>attr()</c> produced stays tainted when an animation or a transition carries it, so it
/// can't name a URL. The same URL written by the sheet is fine.
/// </summary>
public class AnimatedAttrTaintTests
{
    private const string Url = "url(https://example.test/a.png)";

    private static InteractivePage Page(string css)
    {
        string registrations = "@property --n{syntax:'<number>';inherits:false;initial-value:0}"
            + "@property --s{syntax:'<string>';inherits:false;initial-value:'x'}"
            + "@property --p{syntax:'<length>';inherits:false;initial-value:0px}";
        string html = Ix.Head.Replace("</style>", registrations + css + "</style>", StringComparison.Ordinal)
            + "<div id=box data-n=42 data-p=42px href=https://example.test/a.png></div></body></html>";
        return InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
    }

    [Theory]
    [InlineData("#box{--n:attr(data-n type(<number>));animation:k 1000s linear paused}@keyframes k{to{--n:0}}", "42")]
    [InlineData("#box{--n:attr(data-n type(<number>));animation:k 1000s linear paused}@keyframes k{from{--n:0}}", "0")]
    [InlineData("#box{animation:k 1000s linear paused}@keyframes k{from{--n:attr(data-n type(<number>))}to{--n:100}}", "42")]
    [InlineData("#box{--n:attr(data-n type(<number>));animation:k 1000s linear paused;animation-composition:add}@keyframes k{from{--n:0}to{--n:0}}", "42")]
    public void AnAnimatedNumberKeepsTheTaint(string css, string value)
    {
        InteractivePage p = Page(css + "#box{background-image:if(style(--n >= 40):" + Url + ";else:none)}");
        p.Advance(0);
        Assert.Equal(value, p.GetResolvedValue(Ix.Id(p, "box"), "--n"));
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
    }

    [Fact]
    public void AnAnimatedLengthKeepsTheTaint()
    {
        InteractivePage p = Page("#box{--p:attr(data-p type(<length>));animation:k 1000s linear paused}@keyframes k{to{--p:0px}}"
            + "#box{background-image:if(style(--p >= 40px):" + Url + ";else:none)}");
        p.Advance(0);
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
    }

    [Fact]
    public void ADiscreteStringAnimationKeepsTheTaint()
    {
        InteractivePage p = Page("#box{--s:attr(href);animation:k 1s linear;background-image:image-set(var(--s))}@keyframes k{from{--s:'x'}to{--s:attr(href)}}");
        p.Advance(0);
        p.Advance(600);
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
        p.Advance(3000);
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
    }

    [Theory]
    [InlineData("--s:attr(href)", "background-image:image-set(var(--s))")]
    [InlineData("--s:attr(href)", "background:image-set(var(--s))")]
    public void AKeyframeCannotPutTaintedTextInAUrl(string declared, string keyframe)
    {
        InteractivePage p = Page("#box{" + declared + ";animation:k 1000s linear paused}@keyframes k{from,to{" + keyframe + "}}");
        p.Advance(0);
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
    }

    [Fact]
    public void AnInheritedAnimatedValueKeepsTheTaint()
    {
        InteractivePage p = Page("#box{animation:k 1000s linear paused}@keyframes k{from,to{--u:attr(href)}}#box::after{content:'';display:block;background-image:image-set(var(--u))}"
            + "#box{background-image:image-set(var(--u))}");
        p.Advance(0);
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"));
    }

    [Fact]
    public void AnAnimationOfAValueTheSheetWroteMayNameAUrl()
    {
        InteractivePage p = Page("#box{--u:'https://example.test/a.png';animation:k 1000s linear paused;background-image:image-set(var(--u))}@keyframes k{to{--u:'b.png'}}");
        p.Advance(0);
        Assert.Contains("https://example.test/a.png", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"), StringComparison.Ordinal);
    }

    // Script keyframes that bring the tainted text along without naming it: an escaped var(), keywords that take the parent's value,
    // and a grandparent's value.
    [Theory]
    [InlineData("var(\\2d\\2d t)")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("revert-layer")]
    [InlineData("inherit")]
    [InlineData("inh\\65rit")]
    public void AScriptKeyframeCannotBringTaintedTextToAUrl(string keyframe)
    {
        foreach (string nesting in new[] { "<div id=top>{0}</div>", "<div id=top><div><div>{0}</div></div></div>" })
        {
            foreach (string registration in new[] { "", "@property --s{syntax:'<string>';inherits:true;initial-value:'x'}" })
            {
                string box = "<div id=box style=\"--s:'own'\"></div>";
                InteractivePage p = InteractivePage.Create(
                    Ix.Head.Replace("</style>", registration + "#top{--s:attr(data-u);--t:attr(data-u)}#box{background-image:image-set(var(--s))}</style>", StringComparison.Ordinal)
                        + string.Format(System.Globalization.CultureInfo.InvariantCulture, nesting, box).Replace("<div id=top>", "<div id=top data-u=https://example.test/a.png>", StringComparison.Ordinal),
                    new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
                p.Advance(0);
                PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set("--s", keyframe), new AnimationKeyframe().Set("--s", keyframe)],
                    new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
                a.Pause();
                a.CurrentTime = 500;
                Assert.DoesNotContain("example.test", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"), StringComparison.Ordinal);
                a.Cancel();
            }
        }
    }

    // The values a script writes for standard properties are substituted like a rule's, and refused a URL like one.
    [Theory]
    [InlineData("background-image", "image-set(var(--s))")]
    [InlineData("background-image", "image-set(var(\\2d\\2d s))")]
    [InlineData("background-image", "image-set(attr(href))")]
    [InlineData("background", "image-set(var(--s))")]
    [InlineData("list-style-image", "image-set(var(--s))")]
    [InlineData("border-image-source", "image-set(var(--s))")]
    [InlineData("cursor", "image-set(var(--s)), auto")]
    [InlineData("content", "image-set(var(--s))")]
    [InlineData("background-image", "image-set(var(--none, attr(href)))")]
    [InlineData("background-image", "image-set(var(--none, var(--s)))")]
    [InlineData("background-image", "image-set(var(--none, 'a.png') 1x, attr(href) 2x)")]
    [InlineData("background-image", "VAR(--s-in-url)")]
    public void AScriptKeyframeOfAStandardPropertyCannotPutTaintedTextInAUrl(string property, string keyframe)
    {
        InteractivePage p = Page("#box{--s:attr(href);--s-in-url:image-set(var(--s))}");
        p.Advance(0);
        PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set(property, keyframe), new AnimationKeyframe().Set(property, keyframe)],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = 500;
        string longhand = property == "background" ? "background-image" : property;
        Assert.DoesNotContain("example.test", p.GetResolvedValue(Ix.Id(p, "box"), longhand) ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("example.test", p.GetAnimatedValue(Ix.Id(p, "box"), longhand) ?? "", StringComparison.Ordinal);
    }

    // What is refused above is the taint, not var(): text that did not come from attr() is substituted (CSS Variables 1 section 3).
    [Fact]
    public void AScriptKeyframeOfAStandardPropertySubstitutesUntaintedVar()
    {
        InteractivePage p = Page("#box{--s:'https://example.test/a.png'}");
        p.Advance(0);
        PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set("background-image", "image-set(var(--s))"), new AnimationKeyframe().Set("background-image", "image-set(var(--s))")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = 500;
        Assert.Contains("https://example.test/a.png", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"), StringComparison.Ordinal);
    }

    // An animated custom property may hold tainted text; a standard keyframe reads the cascaded value, not that one.
    [Fact]
    public void AScriptKeyframeOfAStandardPropertyDoesNotReadAnAnimatedTaintedValue()
    {
        InteractivePage p = Page("#box{--from:attr(href)}");
        p.Advance(0);
        var custom = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set("--a", "var(--from)"), new AnimationKeyframe().Set("--a", "var(--from)")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        custom.Pause();
        custom.CurrentTime = 500;
        PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set("background-image", "image-set(var(--a))"), new AnimationKeyframe().Set("background-image", "image-set(var(--a))")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = 500;
        Assert.DoesNotContain("example.test", p.GetResolvedValue(Ix.Id(p, "box"), "background-image"), StringComparison.Ordinal);
        Assert.DoesNotContain("example.test", p.GetAnimatedValue(Ix.Id(p, "box"), "background-image") ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void ATransitionFromATaintedValueKeepsTheTaint()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@property --src{syntax:'<number>';inherits:true;initial-value:0}"
            + "@property --n{syntax:'<number>';inherits:false;initial-value:0}@keyframes k{from{--src:0}to{--src:0}}"
            + "#t{transition:--n 1000s steps(1,end)}#t.a{--src:attr(data-n type(<number>));--n:var(--src);animation:k 1000s linear}"
            + "#t.b{--n:-1;background-image:if(style(--n:42):" + Url + ";else:none)}</style><div id=t class=a data-n=42></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        page.GetResolvedValue(t, "--n");
        t.SetAttribute("class", "b");
        page.Advance(16);
        Assert.Equal("42", page.GetResolvedValue(t, "--n"));
        Assert.Equal("none", page.GetResolvedValue(t, "background-image"));
    }
}
