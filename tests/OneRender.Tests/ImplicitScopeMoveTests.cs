using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// An <c>@scope</c> without a scope-start is rooted at its style element's parent (CSS Cascade 6 section 3.5), so moving or removing that
/// element moves or drops the root.
/// </summary>
public class ImplicitScopeMoveTests
{
    [Fact]
    public void MovingAndRemovingTheStyleElementMovesTheRoot()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><div id=fixture class=target>"
            + "<div id=left class=target><style id=left-sheet>@scope { :scope, .target { background-color: blue } }</style><div><div id=left-target class=target></div></div></div>"
            + "<div id=right class=target><style id=right-sheet>@scope { :scope, .target { outline-style: solid } }</style><div><div id=right-target class=target></div></div></div>"
            + "<div id=outside class=target></div></div>");
        var page = OneRender.Interaction.InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 300 });
        MutableNode leftSheet = doc.GetElementById("left-sheet"), rightSheet = doc.GetElementById("right-sheet");
        MutableNode left = doc.GetElementById("left"), right = doc.GetElementById("right"), fixture = doc.GetElementById("fixture");
        var s = new StringBuilder();
        int z = 0;
        void Check(string what)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    fixture.SetAttribute("style", "z-index: " + ++z);
                }

                s.Append('\n').Append(what).Append(pass).Append(':');
                foreach (string id in new[] { "fixture", "left", "left-target", "right", "right-target", "outside" })
                {
                    MutableNode n = doc.GetElementById(id);
                    s.Append(' ').Append(page.GetResolvedValue(n, "background-color") == "rgb(0, 0, 255)" ? "B" : "-").Append(page.GetResolvedValue(n, "outline-style") == "solid" ? "O" : "-");
                }
            }
        }

        Check("start");
        right.AppendChild(leftSheet);
        Check("move");
        rightSheet.Remove();
        Check("rm");
        left.AppendChild(leftSheet);
        Check("back");
        right.AppendChild(rightSheet);
        Check("re");
        leftSheet.Remove();
        rightSheet.Remove();
        Check("gone");
        // fixture, left, left-target, right, right-target, outside: blue background, then solid outline.
        Assert.Equal("\nstart0: -- B- B- -O -O --\nstart1: -- B- B- -O -O --\nmove0: -- -- -- BO BO --\nmove1: -- -- -- BO BO --\nrm0: -- -- -- B- B- --\nrm1: -- -- -- B- B- --\nback0: -- B- B- -- -- --\nback1: -- B- B- -- -- --\nre0: -- B- B- -O -O --\nre1: -- B- B- -O -O --\ngone0: -- -- -- -- -- --\ngone1: -- -- -- -- -- --", s.ToString());
    }
}

/// <summary>A constructed sheet has no owner node: its implicit <c>@scope</c> is rooted at the tree that adopts it.</summary>
public class ImplicitScopeConstructedSheetTests
{
    [Fact]
    public void AnAdoptedSheetWithAnImplicitScopeStyles()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><div id=a class=a></div>");
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 300 });
        MutableNode root = doc.Root;
        root.AdoptedStyleSheets = [RecursiveAI.OneHtml.Css.ConstructedStyleSheet.Create("@scope { .a { outline-style: solid } }")];

        Assert.Equal("solid", page.GetResolvedValue(doc.GetElementById("a"), "outline-style"));
    }
}
