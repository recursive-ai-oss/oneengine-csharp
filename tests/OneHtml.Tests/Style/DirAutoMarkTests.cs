using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Directional marks decide <c>dir=auto</c> (HTML: the first character of bidirectional type L, R or AL).</summary>
public class DirAutoMarkTests
{
    private static ComputedStyle Style(string html)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    [Theory]
    [InlineData("&lrm;", "ltr")]
    [InlineData("&rlm;", "rtl")]
    [InlineData("&#x61C;", "rtl")]
    public void A_directional_mark_decides_dir_auto(string mark, string direction) =>
        Assert.Equal(direction, Style($"<div id=t dir=auto>{mark}{(direction == "ltr" ? "\u05d0" : "abc")}</div>").GetComputedValue("direction"));

    [Theory]
    [InlineData("<textarea id=t dir=auto>&rlm;</textarea>", "@1", "ltr")]
    [InlineData("<textarea id=t dir=auto></textarea>", "\u05d0", "rtl")]
    [InlineData("<input id=t dir=auto value=abc>", "\u05d0", "rtl")]
    public void A_value_set_later_decides_dir_auto(string control, string value, string direction)
    {
        MutableDocument live = MutableDocument.Parse("<!doctype html><body>" + control);
        live.Root.QuerySelector("#t").Value = value;
        Assert.Equal(direction, live.Root.QuerySelector("#t").Matches(":dir(rtl)") ? "rtl" : "ltr");
    }
}
