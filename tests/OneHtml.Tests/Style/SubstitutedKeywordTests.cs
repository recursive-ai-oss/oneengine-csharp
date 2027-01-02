using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>CSS-wide keywords that come out of a substitution function act in the cascade as written ones (CSS Cascade 5 section 7.3).</summary>
public class SubstitutedKeywordTests
{
    private static string Read(string html, string property)
    {
        Document doc = Document.Parse("<!doctype html>" + html);
        ComputedStyle style = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t"));
        return style.GetComputedValue(property);
    }

    [Theory]
    [InlineData("@layer{#t{--x:PASS; margin-left:1px}} @layer{#t{--x:var(--u, revert-layer); margin-left:var(--u, revert-layer)}}", "--x", "PASS")]
    [InlineData("@layer{#t{margin-left:1px}} @layer{#t{margin:var(--u, revert-layer)}}", "margin-left", "1px")]
    [InlineData("#t{margin-left:2px} #t{margin-left:var(--u, revert-rule)}", "margin-left", "2px")]
    [InlineData("#t{margin-left:2px} #t{margin-left:env(u, revert-rule)}", "margin-left", "2px")]
    [InlineData("#t{--x:no} #t{--x:var(--u, revert)}", "--x", "")]
    [InlineData("#t{display:grid} #t{display:var(--u, revert)}", "display", "block")]
    [InlineData("#p{--x:a} #t{--e:; --x:var(--e) initial}", "--x", "")]
    [InlineData("#p{--x:a} #t{--x:var(--u, inherit)}", "--x", "a")]
    [InlineData("#t{--u:3px; margin-left:1px} #t{margin-left:var(--u, revert)}", "margin-left", "3px")]
    [InlineData("#t{--a:1;--b:1;--c:1;--d:1;--e:1;--f:1;--g:1;--u:3px; margin-left:var(--u, revert)}", "margin-left", "3px")]
    public void Keyword_from_a_fallback_takes_part_in_the_cascade(string css, string property, string expected) =>
        Assert.Equal(expected, Read("<style>" + css + "</style><div id=p><div id=q></div><div id=t></div></div>", property));

    // revert-layer falls back to the !important revert-rule of an earlier layer, which rolled back to it: a cycle, so unset.
    [Theory]
    [InlineData("--x", "green")]
    [InlineData("margin-left", "0px")]
    [InlineData("color", "rgb(0, 128, 0)")]
    public void Revert_rule_and_revert_layer_that_meet_again_are_unset(string property, string expected) =>
        Assert.Equal(expected, Read("<style>#p{color:green;margin-left:100px;--x:green} @layer base{#t{color:red;margin-left:50px;--x:red}}"
            + "@layer a{#t{color:revert-rule !important;margin-left:revert-rule !important;--x:revert-rule !important}}"
            + "@layer b{#t{color:revert-layer;margin-left:revert-layer;--x:revert-layer}}"
            + "@layer c{#t{color:revert-layer;margin-left:revert-layer;--x:revert-layer}}</style><div id=p><div id=t></div></div>", property));

    [Theory]
    [InlineData("background-color: red; background-color: revert-layer")]
    [InlineData("background-color: red !important; background-color: revert-layer !important")]
    public void Revert_layer_in_a_style_attribute_falls_back_to_the_sheets(string style) =>
        Assert.Equal("rgb(0, 128, 0)", Read("<style>#t{background-color:green !important}</style><div id=t style=\"" + style + "\"></div>", "background-color"));
}
