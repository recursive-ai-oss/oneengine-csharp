using System.Collections.Generic;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

// ValueEquals reads only what can differ; FirstDifference reads every property.
public class ValueEqualsTests
{
    [Fact]
    public void AgreesWithFirstDifference()
    {
        string[] styles =
        [
            "", "color:red", "color:canvastext", "display:block", "display:inline", "width:auto", "width:1px", "margin-left:0", "margin-inline-start:2px",
            "--a:1", "--a:2", "font-size:medium", "direction:rtl;margin-inline-start:2px", "writing-mode:vertical-rl;inline-size:4px", "word-wrap:break-word",
        ];
        var computed = new ComputedStyle[styles.Length];
        for (int i = 0; i < styles.Length; i++)
        {
            DocumentStyles document = CascadeTests.Styles("<!doctype html><div id=x style=\"" + styles[i] + "\">x</div>");
            computed[i] = document.GetStyle(document.Document.GetElementById("x"));
        }

        foreach (ComputedStyle a in computed)
        {
            foreach (ComputedStyle b in computed)
            {
                Assert.Equal(a.FirstDifference(b) is null, a.ValueEquals(b));
            }
        }
    }
}
