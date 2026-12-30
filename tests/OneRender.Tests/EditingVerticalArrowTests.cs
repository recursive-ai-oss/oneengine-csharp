using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Arrow keys in vertical text: along the line they move by character, across the lines by line, as Chrome does.
public class EditingVerticalArrowTests
{
    private static InteractivePage Make(MutableDocument md) =>
        InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });

    private static void Press(InteractivePage p, string key)
    {
        p.HandleKey(Ix.Key(key));
        p.HandleKey(Ix.Key(key, down: false));
    }

    // From the sixth position of the second of three lines: up, down, left, right, Home and End.
    public static TheoryData<string, string> Modes => new()
    {
        { "vertical-rl", "1:4 1:6 2:5 0:5 1:0 1:11" },
        { "vertical-lr", "1:4 1:6 0:5 2:5 1:0 1:11" },
        { "sideways-rl", "1:4 1:6 2:5 0:5 1:0 1:11" },
        { "sideways-lr", "1:6 1:4 0:5 2:5 1:0 1:11" },
    };

    private static readonly string[] Keys = ["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End"];

    [Theory]
    [MemberData(nameof(Modes))]
    public void AnEditingHost(string mode, string expected)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h contenteditable style='writing-mode:" + mode + ";width:300px;height:300px;font:20px monospace'>abc def ghi<br>jkl mno pqr<br>stu vwx yz</div>");
        InteractivePage p = Make(md);
        MutableNode h = md.GetElementById("h");
        p.Focus(h, FocusReason.Script);
        MutableNode second = h.FirstChild.NextSibling.NextSibling;
        var seen = new List<string>();
        foreach (string key in Keys)
        {
            Assert.True(p.SetBaseAndExtent(second, 5, second, 5));
            Press(p, key);
            Assert.True(p.TryGetMutableSelection(out MutableNode node, out int offset, out _, out _));
            int line = node.Equals(h.FirstChild) ? 0 : node.Equals(second) ? 1 : node.Equals(h.LastChild) ? 2 : -1;
            seen.Add($"{line}:{offset}");
        }

        Assert.Equal(expected, string.Join(' ', seen));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ATextArea(string mode, string expected)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><textarea id=h style='writing-mode:" + mode + ";width:300px;height:300px;font:20px monospace'>abc def ghi\njkl mno pqr\nstu vwx yz</textarea>");
        InteractivePage p = Make(md);
        Node h = Ix.Id(p, "h");
        p.Focus(h, FocusReason.Script);
        var seen = new List<string>();
        foreach (string key in Keys)
        {
            p.SetSelection(h, 17, 17);
            Press(p, key);
            Assert.True(p.GetSelection(h, out int start, out _));
            seen.Add($"{start / 12}:{start % 12}");
        }

        Assert.Equal(expected, string.Join(' ', seen));
    }

    [Fact]
    public void ATextAreaStopsOnEmptyLines()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><textarea id=h style='writing-mode:vertical-rl;width:300px;height:300px;font:20px monospace'>ab\n\n\ncd</textarea>");
        InteractivePage p = Make(md);
        Node h = Ix.Id(p, "h");
        p.Focus(h, FocusReason.Script);
        p.SetSelection(h, 1, 1);
        var seen = new List<int>();
        foreach (string key in (string[])["ArrowLeft", "ArrowLeft", "ArrowLeft", "ArrowRight", "ArrowRight", "ArrowRight"])
        {
            Press(p, key);
            Assert.True(p.GetSelection(h, out int start, out _));
            seen.Add(start);
        }

        Assert.Equal([3, 4, 6, 4, 3, 1], seen);
    }
}
