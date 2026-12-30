using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An edit that only replaces text reaches the <c>:has()</c> rules whose argument reads text (Selectors 4 sections 4.5 and 14):
/// emptiness, a direction taken from the text and the validity of a control whose value is its text.
/// </summary>
public class HasTextRestyleTests
{
    [Theory]
    [InlineData("div:has(textarea:invalid)", "<div id=t><textarea id=x required></textarea></div>", "typed")]
    [InlineData("div:has(textarea:valid)", "<div id=t><textarea id=x required>a</textarea></div>", "")]
    [InlineData("div:has(textarea:placeholder-shown)", "<div id=t><textarea id=x placeholder=p></textarea></div>", "typed")]
    [InlineData("div:has(select:invalid)", "<div id=t><select required><option id=x></option></select></div>", "one")]
    [InlineData("div:has(span:empty)", "<div id=t><span id=x></span></div>", "typed")]
    [InlineData("div:has(p:dir(rtl))", "<div id=t><p id=x dir=auto>a</p></div>", "\u05d0")]
    [InlineData("div:has(span:empty)", "<div id=t><p><span id=x>a</span></p><input disabled></div>", "")]
    [InlineData("div:has(input:disabled)", "<div id=t><span id=x>a</span><input disabled></div>", "b")]
    public void Text_put_in_the_place_of_text_restyles_like_a_fresh_cascade(string selector, string body, string text)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><style>" + selector + "{color:red}</style><body>" + body + "</body>");
        WorkingSnapshot from = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(from.Document);
        styles.ComputeAll();

        d.GetElementById("x").SetTextContent(text);
        styles = styles.Restyle(d.Commit()).Styles;

        DocumentStyles fresh = DocumentStyles.Create(styles.Document);
        var target = styles.Document.GetElementById("t");
        Assert.Null(styles.GetStyle(target).FirstComputedDifference(fresh.GetStyle(target)));
    }
}
