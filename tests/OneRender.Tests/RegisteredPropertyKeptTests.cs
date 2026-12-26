using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Registering a property from script is taken in place, and the page is then as a fresh one.</summary>
public class RegisteredPropertyKeptTests
{
    private const string Css = "body{margin:0;font:14px/16px Liberation Sans}.a{--w:40px;width:var(--w);height:10px;background:green}"
        + ".a::before{content:'b'}ul{margin:0}";

    private const string Body = "<div class=a id=a>one</div><div id=b class=b>two <span>three</span></div><ul><li>four</li></ul><input placeholder=five>";

    private static readonly OneRender.Text.TextFontProvider Fonts = FontProviders.CreateDefault();

    private static HtmlPageOptions Options() => new(Fonts) { ViewportWidth = 300, ViewportHeight = 200 };

    private static InteractivePage Open(string rules, out MutableDocument md)
    {
        md = MutableDocument.Parse("<!DOCTYPE html><html lang=en><head><style>" + Css + rules + "</style></head><body>" + Body + "</body></html>");
        InteractivePage page = InteractivePage.Create(md, Options());
        page.Flush();
        return page;
    }

    private static readonly IReadOnlyList<RegisteredProperty> Width = [RegisteredProperty.Create("--w", "<length>", false, "90px")];

    // The second value says whether the page is kept: it is built again only where something holds or reads what no restyle renews.
    [Theory]
    [InlineData("", true)]
    [InlineData(".b{color:var(--w,red)}", true)]
    [InlineData(".b{width:var(--w,20px)}", true)]
    [InlineData(".b{margin-inline-start:var(--w,2px)}", true)]
    [InlineData(".b{inline-size:var(--w,20px)}", true)]
    [InlineData(".b{border-left:var(--w,1px) solid}", true)]
    [InlineData(".b{display:var(--w,flex)}", true)]
    [InlineData(".b::after{content:'x';padding-left:var(--w,3px)}", true)]
    [InlineData(".b::before{content:'x';display:var(--w,block)}", true)]
    [InlineData(".b span::before{content:'x';display:var(--w,none)}", true)]
    [InlineData(".b::before{content:'x';width:var(--w,9px);display:block;border:1px solid}", true)]
    [InlineData("body{counter-reset:n}.b::before{counter-increment:n var(--w,2);content:counter(n)}", true)]
    [InlineData("li::marker{color:var(--w,blue)}", true)]
    [InlineData("li{list-style-type:var(--w,square)}", true)]
    [InlineData("input::placeholder{color:var(--w,blue)}", true)]
    [InlineData(".b{overflow:scroll;height:20px}.b::-webkit-scrollbar{width:var(--w,4px)}", true)]
    [InlineData("@container style(--w: 90px){.b span{color:red}}", true)]
    [InlineData(".b{container-name:c}@container c style(--w){span{margin-left:7px}}", true)]
    [InlineData("@keyframes k{from{margin-left:var(--w)}to{margin-left:var(--w)}} .b{animation:k 9s}", false)]
    [InlineData("@keyframes k{from{--w:0px}to{--w:100px}} .b{width:var(--w,20px);animation:k 100s linear -50s paused}", false)]
    [InlineData("@keyframes k{from{margin-left:0}to{margin-left:10px}} .b{width:var(--w,20px);animation:k 100s linear -50s paused}", true)]
    [InlineData(".b{transition:all 1s}", true)]
    [InlineData(".b{width:var(--w,20px);transition:width 1s}", true)]
    [InlineData(".b{width:var(--w,20px);transition:--w 1s}", true)]
    [InlineData(".b::first-letter{margin-left:var(--w,2px)}", false)]
    [InlineData(".b{--w:12px;width:var(--w)} span{width:var(--w,30px);display:block}", true)]
    [InlineData(".b{--w:red;width:var(--w,30px)} span{color:var(--w,blue)}", true)]
    public void ThePageIsAsAFreshOne(string rules, bool kept)
    {
        InteractivePage page = Open(rules, out MutableDocument md);
        HtmlPage before = page.Page;
        page.SetRegisteredProperties(Width);
        Assert.Equal(kept, ReferenceEquals(before, page.Page));

        AssertFresh(rules, page, md, Width);

        // What a later change computes starts from the styles the kept page took.
        md.GetElementById("b").SetAttribute("class", "a");
        page.Flush();
        AssertFresh(rules, page, md, Width, change: true);
    }

    private const string Parts = "<fieldset><legend>l</legend>in</fieldset><details open><summary>s</summary>d</details><table><tbody><tr><td>c</td></tr></tbody></table>"
        + "<input type=range><input type=checkbox checked><input type=color><select><option>o</option></select><a href=x>link</a>"
        + "<svg width=40 height=20 viewBox='0 0 40 20'><rect class=r width=10 height=10 /></svg><dialog id=d>q</dialog>";

    // Boxes and styles that have no element of their own, controls, and states set on the page before the registration.
    [Theory]
    [InlineData("fieldset{width:var(--w,120px)} legend{margin-left:var(--w,2px)}")]
    [InlineData("details::details-content{margin-left:var(--w,2px)} td{width:var(--w,30px)} table{border-spacing:var(--w,1px)}")]
    [InlineData("input[type=range]::-webkit-slider-thumb{-webkit-appearance:none;width:var(--w,8px);height:8px;background:red} input[type=range]{-webkit-appearance:none}")]
    [InlineData("input[type=checkbox]{width:var(--w,12px)} select{width:var(--w,80px)}")]
    [InlineData("input[type=color]::-webkit-color-swatch{border-width:var(--w,1px)}")]
    [InlineData("a:visited{margin-left:var(--w,4px)}")]
    [InlineData(".swatch{color:red} input::-webkit-datetime-edit{color:var(--w,red)}")]
    [InlineData("rect.r{width:var(--w,10px);fill:blue} svg{width:var(--w,40px)}")]
    [InlineData("rect.r{--w:5px;width:var(--w)}")]
    [InlineData("dialog::backdrop{background:var(--w,red)}")]
    [InlineData("#b:hover{width:var(--w,20px);background:red} #b:hover::after{content:'h';margin-left:var(--w,1px)}")]
    public void PartsAndStatesAreAsOnAFreshPage(string rules)
    {
        InteractivePage Make(out MutableDocument md)
        {
            md = MutableDocument.Parse("<!DOCTYPE html><html lang=en><head><style>" + Css + rules + "</style></head><body>" + Body + Parts + "</body></html>");
            InteractivePage made = InteractivePage.Create(md, Options());
            made.SetVisitedLinks(_ => true);
            made.HandlePointer(new PointerInput { Action = PointerAction.Move, X = 20, Y = 20 });
            made.Flush();
            if (rules.StartsWith("dialog", System.StringComparison.Ordinal))
            {
                // The page is built from the modal state, so both pages start the same.
                made.DisableInPlaceRestyle = true;
                made.ShowModal(made.NodeOf(md.GetElementById("d")));
                made.Flush();
                made.DisableInPlaceRestyle = false;
            }

            return made;
        }

        InteractivePage page = Make(out MutableDocument md);
        page.SetRegisteredProperties(Width);
        InteractivePage fresh = Make(out MutableDocument other);
        fresh.DisableInPlaceRestyle = true;
        fresh.SetRegisteredProperties(Width);
        Compare(page, md, fresh, other);
    }

    // Another registration after the first: inheritance switched on and off again, another syntax the declared values do not match, none.
    [Theory]
    [InlineData(".b{width:var(--w,20px)} span{width:var(--w,30px);display:block}")]
    [InlineData(".a span, .b span{width:var(--w);height:5px;display:block;background:red}.b{--w:33px}")]
    [InlineData(".b{--w:12px} span{width:var(--w,30px);display:block}.b::before{content:'x';padding-left:var(--w,3px)}")]
    public void ASecondRegistrationIsAsAFreshOne(string rules)
    {
        InteractivePage page = Open(rules, out MutableDocument md);
        HtmlPage before = page.Page;
        foreach (IReadOnlyList<RegisteredProperty> list in new IReadOnlyList<RegisteredProperty>[]
        {
            Width,
            [RegisteredProperty.Create("--w", "<length>", true, "70px")],
            [RegisteredProperty.Create("--w", "<color>", false, "green")],
            [RegisteredProperty.Create("--w", "<color>", false, "green"), RegisteredProperty.Create("--v", "<length>", false, "3px")],
            [],
        })
        {
            page.SetRegisteredProperties(list);
            AssertFresh(rules, page, md, list);
        }

        Assert.Same(before, page.Page);
    }

    private static void AssertFresh(string rules, InteractivePage page, MutableDocument md, IReadOnlyList<RegisteredProperty> list, bool change = false)
    {
        InteractivePage fresh = Open(rules, out MutableDocument other);
        fresh.DisableInPlaceRestyle = true;
        fresh.SetRegisteredProperties(list);
        if (change)
        {
            other.GetElementById("b").SetAttribute("class", "a");
            fresh.Flush();
        }

        Compare(page, md, fresh, other);
    }

    private static void Compare(InteractivePage page, MutableDocument md, InteractivePage fresh, MutableDocument other)
    {
        StructuralEditEqualityTests.AssertSameAsFresh(page, md, "registered", Options(), p => p.Advance(60_000), fresh);
        foreach (string id in new[] { "a", "b" })
        {
            foreach (string property in new[] { "--w", "width", "color" })
            {
                Assert.Equal(
                    fresh.GetResolvedValue(fresh.NodeOf(other.GetElementById(id)), property),
                    page.GetResolvedValue(page.NodeOf(md.GetElementById(id)), property));
            }
        }
    }
}
