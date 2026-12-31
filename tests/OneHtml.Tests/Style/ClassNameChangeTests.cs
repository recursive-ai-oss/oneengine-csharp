using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A change of the class attribute restyles for the names that came and went, in a short list and in a long one.</summary>
public class ClassNameChangeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void TheNamesThatCameAndWentAreSeen(int others)
    {
        string filler = string.Join(' ', System.Linq.Enumerable.Range(0, others).Select(i => "filler" + i));
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>.was ~ p{color:red}.came ~ p{background-color:lime}.stayed ~ p{width:1px}"
            + $".wa ~ p{{height:2px}}</style><div id=d class='was\tstayed {filler}'></div><p id=p>t</p>");
        DocumentStyles styles = DocumentStyles.Create(md.Snapshot().Document);
        string Read(string property) => styles.GetStyle(md.Snapshot().ToNode(md.GetElementById("p"))).GetPropertyValue(property);
        Assert.Equal(("red", "transparent", "1px", "auto"), (Read("color"), Read("background-color"), Read("width"), Read("height")));

        md.GetElementById("d").SetAttribute("class", $"came  {filler}\nstayed wa");
        styles = styles.Restyle(md.Commit()).Styles;
        Assert.Equal(("CanvasText", "lime", "1px", "2px"), (Read("color"), Read("background-color"), Read("width"), Read("height")));
    }
}
