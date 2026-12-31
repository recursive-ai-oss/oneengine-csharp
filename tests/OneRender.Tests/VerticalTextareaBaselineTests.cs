using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Under <c>baseline-source: last</c> a textarea among vertical text is centred on the line's central baseline, whatever it holds: it is
/// a scroll container, whose last line is not a baseline to take (CSS Inline 3 section 5; values from the reference browser).
/// </summary>
public class VerticalTextareaBaselineTests
{
    [Theory]
    [InlineData("vertical-lr")]
    [InlineData("vertical-rl")]
    public void TheFilledTextareaSitsWhereTheEmptyOneDoes(string mode)
    {
        static double Offset(string mode, string content)
        {
            InteractivePage p = InteractivePage.Create(
                "<!DOCTYPE html><style>body{margin:0}div{line-height:0;font-size:20px;writing-mode:" + mode + "}span{display:inline-block;width:20px;height:20px}"
                + "textarea{baseline-source:last;font:30px/1 'Liberation Mono';width:60px;height:60px;border:5px solid;padding:10px;margin:0;vertical-align:baseline}</style>"
                + "<div><span id=s></span><textarea id=t>" + content + "</textarea></div>",
                new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
            return p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("s")).X - p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("t")).X;
        }

        Assert.Equal(35, Offset(mode, ""), 0.5);
        Assert.Equal(35, Offset(mode, "X X X X X"), 0.5);
    }
}
