using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A later layout places the paragraphs that did not change from what an earlier one prepared. After each edit the page is the one a new
/// build of the same document makes.
/// </summary>
public class ParagraphReuseTests
{
    private static InteractivePage Build(MutableDocument md) =>
        InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 640, ViewportHeight = 300 });

    private static string Page()
    {
        var html = new StringBuilder("<!DOCTYPE html><style>body{margin:0;font:14px/18px Liberation Sans}ol{column-width:200px;counter-reset:n;padding-left:40px}"
            + "li{counter-increment:n}li::marker{content:'[' counter(n) '] '}.f{float:right}.big{font-size:20px}.narrow{width:300px}.in{text-indent:20px}"
            + ".grid{display:grid;grid-template-columns:auto}</style><body><div class=grid><div id=main><ol id=list>");
        for (int i = 0; i < 30; i++)
        {
            html.Append("<li>reference <b>number</b> ").Append(i).Append(" with enough words to wrap onto a second line of the column</li>");
        }

        return html.Append("</ol><div id=box class=in>text before <span id=toggle>[hide]</span> and a good deal of text after it that goes on for a while"
            + "<div>a block</div>the text after the block</div><table><tr><td>a cell</td><td>another cell with more words in it</td></tr></table></div></div>").ToString();
    }

    // Each new width adds a copy of every paragraph's lines, until the ones no longer in use are dropped.
    [Fact]
    public void PagesResizedOverAndOverMatchNewOnes()
    {
        var html = new StringBuilder("<!DOCTYPE html><body style='margin:0;font:14px/18px Liberation Sans'><div id=main>");
        for (int i = 0; i < 400; i++)
        {
            html.Append("<p>paragraph <b>number</b> ").Append(i).Append(" with enough words to wrap when the column is narrow enough</p>");
        }

        MutableDocument md = MutableDocument.Parse(html.Append("</div>").ToString());
        InteractivePage page = Build(md);
        MutableNode main = md.GetElementById("main");
        for (int i = 0; i < 12; i++)
        {
            main.SetAttribute("style", "width:" + (200 + (i % 3 * 100)) + "px");
            if (i % 4 == 3)
            {
                main.FirstChild.SetInnerHtml("changed " + i);
            }

            page.Flush();
            InteractivePage fresh = Build(MutableDocument.Create(md.Snapshot().Document));
            Assert.Equal(StructuralEditEqualityTests.Describe(fresh), StructuralEditEqualityTests.Describe(page));
        }
    }

    [Fact]
    public void EditedPagesMatchNewOnes()
    {
        MutableDocument md = MutableDocument.Parse(Page());
        InteractivePage page = Build(md);
        MutableNode list = md.GetElementById("list"), box = md.GetElementById("box"), toggle = md.GetElementById("toggle"), main = md.GetElementById("main");
        System.Action[] edits =
        [
            () => list.FirstChild.SetInnerHtml("a changed reference"),
            () => toggle.SetAttribute("class", "f"),
            () => toggle.RemoveAttribute("class"),
            () => toggle.SetAttribute("class", "big"),
            () => main.SetAttribute("class", "narrow"),
            () =>
            {
                MutableNode li = md.CreateElement("li");
                li.SetInnerHtml("a new first reference");
                list.InsertBefore(li, list.FirstChild);
            },
            () => box.SetAttribute("class", ""),
            () => box.SetAttribute("class", "in"),
            () => main.RemoveAttribute("class"),
            () => list.RemoveChild(list.LastChild),
            () => box.RemoveChild(box.FirstChild),
        ];

        for (int i = 0; i < edits.Length; i++)
        {
            edits[i]();
            page.Flush();
            InteractivePage fresh = Build(MutableDocument.Create(md.Snapshot().Document));
            Assert.Equal(StructuralEditEqualityTests.Describe(fresh), StructuralEditEqualityTests.Describe(page));
        }
    }
}
