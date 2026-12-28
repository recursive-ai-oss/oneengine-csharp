using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests;

public class SelectionTextTests
{
    [Fact]
    public void TheSelectionsTextLeavesOutWhatCannotBeSeenOrSelected()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=d>a<span style=display:none>B</span><span style=user-select:none>C<span style=user-select:text>D</span></span>"
            + "<span style=content-visibility:hidden;display:inline-block>E</span><span style=visibility:hidden>F</span><span style=opacity:0>G</span><script>var x</script>h</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()));
        RecursiveAI.OneHtml.Node d = p.Page.Document.GetElementById("d");
        p.SelectAllChildren(d);
        Assert.Equal("aDGh", p.GetDocumentSelectionText());
    }
}
