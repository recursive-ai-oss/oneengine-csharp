using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Edits inside a display: none part of a shadow tree leave the boxes of the rest of the tree alone, and the page stays equal to a fresh one.</summary>
public class ShadowHiddenEditTests
{
    private const string Html =
        "<!DOCTYPE html><html><head><style>html,body{margin:0}body{font:14px Liberation Sans}</style></head><body>" +
        "<div id=host><template shadowrootmode=open><style>li,p{height:12px;margin:0}.off{display:none}</style>" +
        "<p id=stays>stays</p><div id=menu class=off><ul id=list><li>one</li></ul></div><p>after</p></template><span id=light>light</span></div></body></html>";

    private static HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };

    private static MutableNode Find(MutableNode from, string id)
    {
        for (MutableNode c = from.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind != NodeKind.Element)
            {
                continue;
            }

            if (c.GetAttribute("id") == id)
            {
                return c;
            }

            MutableNode found = Find(c, id);
            if (found.IsNull && !c.ShadowRoot.IsNull)
            {
                found = Find(c.ShadowRoot, id);
            }

            if (!found.IsNull)
            {
                return found;
            }
        }

        return default;
    }

    private static string Describe(InteractivePage p) => p.Page.Styled.Dump() + "\n--\n" + p.Page.Boxes.Dump() + "\n--\n" + p.Page.Fragments.Dump();

    private static void AssertSameAsFresh(InteractivePage p, MutableDocument md, string where)
    {
        InteractivePage fresh = InteractivePage.Create(MutableDocument.Create(md.Snapshot().Document), Options());
        Assert.True(Describe(fresh) == Describe(p), where + "\nincremental:\n" + Describe(p) + "\nfresh:\n" + Describe(fresh));
    }

    private static MutableNode Item(MutableDocument md, string text)
    {
        MutableNode li = md.CreateElement("li");
        li.AppendChild(md.CreateTextNode(text));
        return li;
    }

    [Fact]
    public void EditsUnderDisplayNoneKeepTheBoxesOfTheShadowTree()
    {
        MutableDocument md = MutableDocument.Parse(Html);
        InteractivePage p = InteractivePage.Create(md, Options());
        MutableNode list = Find(md.Root, "list"), menu = Find(md.Root, "menu");
        int Stays() => p.Page.Styled.FindBySource(md.Snapshot().Document.GetNode(md.Snapshot().ToNode(Find(md.Root, "stays")).Index).Index).Index;
        int before = Stays();

        for (int i = 0; i < 3; i++)
        {
            list.AppendChild(Item(md, "more" + i));
            list.FirstChild.Remove();
            p.Flush();
            AssertSameAsFresh(p, md, "edit " + i);
        }

        Assert.Equal(before, Stays());
        Assert.Equal(0, p.MutationRebuildCount);

        // Shown in the same batch as the edit.
        list.AppendChild(Item(md, "shown"));
        menu.RemoveAttribute("class");
        p.Flush();
        AssertSameAsFresh(p, md, "shown");

        // Hidden in the same batch as an edit, then edited while hidden, then shown.
        menu.SetAttribute("class", "off");
        list.AppendChild(Item(md, "hiding"));
        p.Flush();
        AssertSameAsFresh(p, md, "hiding");
        list.AppendChild(Item(md, "hidden"));
        menu.AppendChild(md.CreateElement("slot"));
        p.Flush();
        AssertSameAsFresh(p, md, "slot in hidden");
        menu.LastChild.Remove();
        p.Flush();
        AssertSameAsFresh(p, md, "slot removed");
        menu.RemoveAttribute("class");
        p.Flush();
        AssertSameAsFresh(p, md, "shown again");
    }

    [Fact]
    public void ASlotTakenOutOfAHiddenPartHandsItsNodesOn()
    {
        MutableDocument md = MutableDocument.Parse(Html);
        InteractivePage p = InteractivePage.Create(md, Options());
        MutableNode menu = Find(md.Root, "menu");
        MutableNode root = menu.Parent;
        MutableNode hidden = md.CreateElement("slot");
        menu.AppendChild(hidden);
        root.AppendChild(md.CreateElement("slot"));
        p.Flush();
        AssertSameAsFresh(p, md, "two slots");
        hidden.Remove();
        p.Flush();
        AssertSameAsFresh(p, md, "first slot gone");
        menu.AppendChild(hidden);
        p.Flush();
        AssertSameAsFresh(p, md, "first slot back");
    }
}
