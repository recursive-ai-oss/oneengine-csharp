using System.Collections.Generic;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

public class BoxSourceTests
{
    [Fact]
    public void ABoxNamesTheDocumentNodeItComesFromAndTheNodeNamesItsBox()
    {
        HtmlPage page = HtmlPage.Create(
            "<!DOCTYPE html><style>p::before{content:'x';display:block}</style><body><div id=a>text<div id=b></div></div><p id=p></p><i id=none style=display:none></i>",
            new HtmlPageOptions(OneRender.Image.FontProviders.CreateDefault()));
        Node Id(string id) => page.Document.GetElementById(id);

        Box a = page.Boxes.PrincipalBoxOf(Id("a").Index);
        Assert.Equal(Id("a").Index, a.Source);

        // The anonymous block around the text answers with its element, the text box with the text node.
        Box anonymous = a.FirstChild;
        Assert.True(anonymous.Node.IsNull);
        Assert.Equal(Id("a").Index, anonymous.Source);
        int text = Id("a").FirstChild.Index;
        Assert.Equal(text, anonymous.FirstChild.Source);
        Assert.Equal(anonymous.FirstChild, page.Boxes.PrincipalBoxOf(text));

        // The ::before box and its text answer with the originating element.
        Box before = page.Boxes.PrincipalBoxOf(Id("p").Index).FirstChild;
        Assert.Equal(Id("p").Index, before.Source);
        Assert.Equal(Id("p").Index, before.FirstChild.Source);

        Assert.True(page.Boxes.PrincipalBoxOf(Id("none").Index).IsNull);
    }
}
