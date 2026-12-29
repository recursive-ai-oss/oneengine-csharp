using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class OutsideBodyEditingTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EnterInAChildOfHtmlOrHeadSplitsIt(bool designMode, bool inHead)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><html><head><title>t</title></head><body><br></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        if (designMode)
        {
            p.DesignMode = true;
        }
        else
        {
            md.DocumentElement.SetAttribute("contenteditable", "");
        }

        MutableNode div = md.CreateElement("div");
        div.SetInnerHtml("abcd");
        MutableNode parent = md.DocumentElement;
        if (inHead)
        {
            parent = parent.FirstChild;
            parent.SetAttribute("style", "display:block");
            parent.FirstChild.SetAttribute("style", "display:block");
        }

        parent.AppendChild(div);
        p.Flush();
        p.CollapseSelection(div.FirstChild, 2);
        p.HandleKey(Ix.Key("Enter"));
        Assert.Equal("<div>ab</div><div>cd</div>", md.SerializeChildren(parent).Substring(md.SerializeChildren(parent).IndexOf("<div", System.StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACommandInAChildOfHtmlSplitsIt(bool designMode)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><html><head><title>t</title></head><body><br></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        if (designMode)
        {
            p.DesignMode = true;
        }
        else
        {
            md.DocumentElement.SetAttribute("contenteditable", "");
        }

        MutableNode div = md.CreateElement("div");
        div.SetInnerHtml("abcd");
        md.DocumentElement.AppendChild(div);
        p.CollapseSelection(div.FirstChild, 2);
        p.ExecCommand("insertParagraph");
        string html = md.SerializeChildren(md.DocumentElement);
        Assert.Equal("<div>ab</div><div>cd</div>", html.Substring(html.IndexOf("</body>", System.StringComparison.Ordinal) + 7));
    }

    [Theory]
    [InlineData("", "<div><br></div><div><br></div>")]
    [InlineData("<br>", "<div><br></div><div><br></div>")]
    public void EnterInAnEmptyChildOfHtmlSplitsIt(string content, string expected)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><html><head><title>t</title></head><body><br></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        p.DesignMode = true;
        MutableNode div = md.CreateElement("div");
        md.DocumentElement.AppendChild(div);
        div.SetInnerHtml(content);
        p.CollapseSelection(div, 0);
        p.HandleKey(Ix.Key("Enter"));
        string html = md.SerializeChildren(md.DocumentElement);
        Assert.Equal(expected, html.Substring(html.IndexOf("</body>", System.StringComparison.Ordinal) + 7));
    }
}
