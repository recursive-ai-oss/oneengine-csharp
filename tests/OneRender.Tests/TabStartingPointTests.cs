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

    // Chrome: from inside a dialog closed at the end of the page Tab goes to the first stop; from the blurred last button it leaves the page first.
    [Fact]
    public void AStartingPointWithNothingAfterItWrapsToTheFirstStop()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><button id=a>a</button><button id=b>b</button><dialog id=d><button>in</button></dialog>",
            new HtmlPageOptions(FontProviders.CreateDefault()));
        p.ShowModal(Ix.Id(p, "d"));
        p.CloseDialog(Ix.Id(p, "d"));
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal("a", p.FocusedElement.GetAttribute("id"));

        p.Focus(Ix.Id(p, "b"), FocusReason.Script);
        p.Blur();
        p.HandleKey(Ix.Key("Tab"));
        Assert.True(p.FocusedElement.IsNull);
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal("a", p.FocusedElement.GetAttribute("id"));
    }
}
