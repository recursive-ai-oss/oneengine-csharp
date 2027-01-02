using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>justify-items: legacy</c> takes the parent's value when that names a side beside the keyword (CSS Box Alignment 3).</summary>
public class LegacyJustificationTests
{
    private static string Justify(DocumentStyles styles, string id) => styles.GetStyle(styles.Document.GetElementById(id)).GetPropertyValue("justify-items");

    [Fact]
    public void Descendants_take_it_until_one_says_otherwise()
    {
        Document doc = Document.Parse("<style>#a{justify-items:center legacy}#d{justify-items:legacy}#e{justify-items:normal}</style>"
            + "<div id=a><div id=b><span id=c></span></div><div id=d></div><div id=e><i id=f></i></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("legacy center", Justify(styles, "a"));
        Assert.Equal("legacy center", Justify(styles, "b"));
        Assert.Equal("legacy center", Justify(styles, "c"));
        Assert.Equal("legacy center", Justify(styles, "d"));
        Assert.Equal("normal", Justify(styles, "e"));
        Assert.Equal("legacy", Justify(styles, "f"));
    }
}
