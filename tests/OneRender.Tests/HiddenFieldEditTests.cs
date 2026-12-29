using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Editing where a script hides what is being edited, and deletion in a selection or in an editing host that shows nothing.</summary>
public class HiddenFieldEditTests
{
    private static (MutableDocument Doc, InteractivePage Page, MutableNode Element) Make(string body)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'>" + body);
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden });
        return (md, p, md.GetElementById("e"));
    }

    [Theory]
    [InlineData("keypress", "input")]
    [InlineData("keypress", "textarea")]
    [InlineData("beforeinput", "input")]
    public void TypingLeavesAFieldThatAListenerHidAlone(string type, string tag)
    {
        var (md, p, field) = Make($"<div><{tag} id=e value=before></{tag}></div>");
        p.Focus(field);
        p.Events.AddEventListener(p.NodeOf(field), type, _ => field.Parent.SetAttribute("style", "display:none"));
        KeyInput down = Ix.Key("a", true) with { TextFollows = true };
        p.HandleKey(down);
        p.InsertText("a");
        p.HandleKey(Ix.Key("a", false));
        Assert.Equal(tag == "input" ? "before" : "", p.GetValue(p.NodeOf(field)));
    }

    [Fact]
    public void CtrlBackspaceOverASelectionReportsAContentDeletion()
    {
        var (md, p, host) = Make("<div id=e contenteditable>hello world</div>");
        var types = new List<string>();
        p.Events.AddEventListener(p.NodeOf(host), "beforeinput", e => types.Add(((InputEvent)e).InputType));
        p.Focus(host);
        p.SetBaseAndExtent(host.FirstChild, 6, host.FirstChild, 8);
        p.HandleKey(Ix.Key("Backspace", true, KeyModifiers.Control));
        Assert.Equal(["deleteContentBackward"], types);
        Assert.Equal("hello rld", host.TextContent);
    }

    [Fact]
    public void BackspaceLeavesTheWhiteSpaceOfAnEmptyHost()
    {
        var (md, p, host) = Make("<div id=e contenteditable>\n  </div>");
        p.Focus(host);
        p.SetBaseAndExtent(host.FirstChild, 3, host.FirstChild, 3);
        p.HandleKey(Ix.Key("Backspace", true));
        Assert.Equal("\n  ", host.TextContent);
    }
}
