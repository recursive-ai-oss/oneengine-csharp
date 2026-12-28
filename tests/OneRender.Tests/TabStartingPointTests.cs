using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// HTML 6.6.5: Tab goes on from where the focus was lost.
public class TabStartingPointTests
{
    [Theory]
    [InlineData("blur", false, "c")]
    [InlineData("blur", true, "a")]
    [InlineData("disable", false, "c")]
    [InlineData("disable", true, "a")]
    [InlineData("remove", false, "c")]
    [InlineData("remove", true, "a")]
    public void TabGoesOnFromTheElementThatLostTheFocus(string how, bool back, string expected)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html><button id=a>a</button><p>x</p><div id=w><button id=b>b</button></div><button id=c>c</button>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableDocument doc = p.MutableDocument!;
        p.Focus(doc.GetElementById("b"));
        if (how == "blur")
        {
            p.Blur();
        }
        else if (how == "disable")
        {
            doc.GetElementById("b").SetAttribute("disabled", "");
        }
        else
        {
            doc.GetElementById("w").Remove();
        }

        p.HandleKey(Ix.Key("Tab", m: back ? KeyModifiers.Shift : KeyModifiers.None));
        Assert.Equal(expected, p.FocusedElement.GetAttribute("id"));
    }
}
