using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Copy and paste carry markup as well as text, pasted markup loses what could run, and a selection across shadow trees is painted.
public class ClipboardMarkupTests
{
    private sealed class MarkupClipboard : IDataClipboard
    {
        public string? Text;
        public string? Html;

        public string? GetText() => Text;

        public void SetText(string text) => (Text, Html) = (text, null);

        public void Read(DataTransfer data)
        {
            if (Html is not null)
            {
                data.SetData("text/html", Html);
            }
        }

        public void Write(DataTransfer data) => (Text, Html) = (data.GetData("text/plain"), data.GetData("text/html"));
    }

    private static (MutableDocument Md, InteractivePage Page, MarkupClipboard Clip) Open(string body)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html>" + body);
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden });
        var clip = new MarkupClipboard();
        p.Clipboard = clip;
        return (md, p, clip);
    }

    private static void Paste(InteractivePage p, MutableNode into)
    {
        p.Focus(into, FocusReason.Script);
        p.CollapseSelection(into, 0);
        p.HandleKey(Ix.Key("v", m: KeyModifiers.Control));
    }

    // Chrome writes the styles that follow a paste on its line out again; what follows is all still there.
    [Fact]
    public void APasteKeepsWhatFollowsItAndWritesItsStylesOutAgain()
    {
        var (md, p, _) = Open("<div id=h contenteditable><p>ab cd <span contenteditable=false style='color:red'>no</span> after</p></div>");
        MutableNode host = md.GetElementById("h"), text = host.FirstChild.FirstChild;
        p.Focus(host, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(text, 0, text, 2));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.True(p.SetBaseAndExtent(text, 3, text, 3));
        p.HandleKey(Ix.Key("v", m: KeyModifiers.Control));
        Assert.Equal("<p>ab abcd <span contenteditable=\"false\" style=\"color: red;\">no</span> after</p>", host.GetHtml());
    }

    [Theory]
    [InlineData("<span id=copy style='font-weight:bold'>copy this</span>", "<span style=\"font-weight: 700;\">copy this</span>")]
    [InlineData("<b id=copy>rich</b>", "<b>rich</b>")]
    [InlineData("<div id=copy>\n  <a href='#x' onclick='go()'>link</a>\n</div>", "<a href=\"#x\">link</a>")]
    [InlineData("<p id=copy>plain</p>", "plain")]
    public void ACopiedSelectionTravelsAsMarkup(string body, string html)
    {
        var (md, p, clip) = Open(body);
        p.SelectAllChildren(md.GetElementById("copy"));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.Equal(html, clip.Html);
    }

    [Theory]
    [InlineData("<img src=x.png onerror=alert(1)><script>alert(1)</script>", "<img>")]
    [InlineData("<a href=' JaVa\tScript:alert(1)'>a</a>", "<a>a</a>")]
    [InlineData("<a href='data:text/html,x' ping=/p>a</a>", "<a>a</a>")]
    // Names a page script would find in place of its own.
    [InlineData("<p id=body name=cookie>a</p>", "<p>a</p>")]
    // Only the look of the text stays of a style.
    [InlineData("<p style='color: red; position: fixed; background: url(//x/y); background-image: url(//x/y); @import x; /**/top: 0'>a</p>", "<p style=\"color: red;\">a</p>")]
    // Nothing loads, and no control joins a form of the page.
    [InlineData("<img src=//x/y.png srcset='//x/y 2x'><img src='data:image/gif;base64,R0'><video poster=//x/p></video><table background=//x/b></table>",
        "<img><img src=\"data:image/gif;base64,R0\"><video></video><table></table>")]
    [InlineData("<input type=image src=//x/y><button>go</button><select><option>o</option></select><textarea>t</textarea><b>b</b>", "<b>b</b>")]
    [InlineData("<svg><image href=//x/y></image><rect fill=url(//x/y)></rect></svg>", "<svg><image></image><rect></rect></svg>")]
    [InlineData("<a href='data:image/svg+xml,x'>a</a>", "<a>a</a>")]
    [InlineData("<form action=/steal><x-run onfocus=f()><b>b</b></x-run></form><iframe srcdoc='<script></script>'></iframe><meta http-equiv=refresh>", "<b>b</b>")]
    [InlineData("<svg><a xlink:href='javascript:x'><set attributeName=href to=javascript:x></set><text>t</text></a></svg>", "<svg><a><text>t</text></a></svg>")]
    public void PastedMarkupLosesWhatCouldRun(string clipboard, string expected)
    {
        var (md, p, clip) = Open("<div id=into contenteditable></div>");
        (clip.Text, clip.Html) = ("t", clipboard);
        MutableNode into = md.GetElementById("into");
        Paste(p, into);
        Assert.Equal(expected, into.GetHtml());
    }

    [Theory]
    [InlineData("a<input type=password value=secret>b", "ab")]
    [InlineData("a<input value=typed>b", "a<input>b")]
    [InlineData("a<span style='visibility:hidden' data-k=secret>secret</span>b", "ab")]
    public void ACopyLeavesOutFieldValuesAndWhatIsNotVisible(string body, string html)
    {
        var (md, p, clip) = Open("<div id=copy>" + body + "</div>");
        p.SelectAllChildren(md.GetElementById("copy"));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.Equal(html, clip.Html);
    }

    [Theory]
    [InlineData("a<img alt=pic>b", "apicb")]
    [InlineData("<img alt=pic>", "pic")]
    [InlineData("<img alt=one><img alt=two>", "onetwo")]
    [InlineData("a <img alt=' two  words '> b", "a  two  words  b")]
    [InlineData("a<img alt=''><img>b", "ab")]
    [InlineData("a<img alt=x style='display:none'><img alt=y style='visibility:hidden'><img alt=z style='user-select:none'>b", "ab")]
    public void ACopiedPicturesTextIsItsAlt(string body, string text)
    {
        var (md, p, clip) = Open("<div id=copy>" + body + "</div>");
        p.SelectAllChildren(md.GetElementById("copy"));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.Equal(text, clip.Text);
        Assert.DoesNotContain("pic", p.GetDocumentSelectionText());
    }

    [Fact]
    public void PastedBlocksSplitAParagraphAndAPlaintextHostTakesTheText()
    {
        var (md, p, clip) = Open("<div contenteditable><p id=into>ab</p></div><div id=plain contenteditable=plaintext-only></div>");
        (clip.Text, clip.Html) = ("one", "<p>one</p>");
        MutableNode para = md.GetElementById("into");
        MutableNode host = para.Parent;
        p.Focus(host, FocusReason.Script);
        p.CollapseSelection(para.FirstChild, 1);
        p.HandleKey(Ix.Key("v", m: KeyModifiers.Control));
        Assert.Equal("a|one|b", string.Join("|", Texts(host)));

        MutableNode plain = md.GetElementById("plain");
        Paste(p, plain);
        Assert.Equal("one", plain.GetHtml());
    }

    private static System.Collections.Generic.IEnumerable<string> Texts(MutableNode parent)
    {
        for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            Assert.Equal("p", c.LocalName);
            yield return c.TextContent;
        }
    }

    [Theory]
    [InlineData("checkbox")]
    [InlineData("radio")]
    public void ADisabledBoxIsCheckedByAScriptsClickAndNotByTheUsers(string type)
    {
        var (md, p, _) = Open("<style>body{margin:0}</style><input id=c type=" + type + " disabled style='margin:0;width:20px;height:20px'>");
        MutableNode c = md.GetElementById("c");
        p.HandlePointer(Ix.Down(10, 10, 0));
        p.HandlePointer(Ix.Up(10, 10, 10));
        Assert.False(c.Checked);
        var log = new System.Collections.Generic.List<string>();
        foreach (string name in new[] { "click", "input", "change" })
        {
            c.AddEventListener(name, e => log.Add(e.Type));
        }

        c.DispatchEvent(RecursiveAI.OneHtml.Events.PointerEvent.CreateSyntheticClick());
        Assert.True(c.Checked);
        Assert.Equal("click,input,change", string.Join(",", log));
    }

    [Fact]
    public void ADragFromACanvasSelectsNothing()
    {
        var (_, p, _) = Open("<style>body{margin:0}canvas{display:block}</style><p>text</p><canvas width=100 height=100></canvas><p>more</p>");
        p.PointerSelectsText = true;
        p.HandlePointer(Ix.Move(2, 80));
        p.HandlePointer(Ix.Down(2, 80, 10));
        p.HandlePointer(Ix.Move(98, 80));
        p.HandlePointer(Ix.Up(98, 80, 30));
        p.Flush();
        Assert.Equal(string.Empty, p.GetDocumentSelectionText());
    }

    [Theory]
    [InlineData("\uD76C\uC9C4DJ", 2)]
    [InlineData("DJ\uD76C\uC9C4", 2)]
    public void AWordStopsBetweenHangulAndLatin(string text, int stop)
    {
        var (md, p, _) = Open("<div id=t contenteditable>" + text + "</div>");
        MutableNode node = md.GetElementById("t").FirstChild;
        p.CollapseSelection(node, 0);
        p.ModifySelection(SelectionAlteration.Move, SelectionModifyDirection.Forward, SelectionGranularity.Word);
        Assert.Equal(stop, p.DocumentSelection.FocusOffset);
    }

    [Fact]
    public void ASelectionAcrossShadowTreesIsPaintedLikeTheSameSelectionWithoutThem()
    {
        RgbaImage expected = Draw("<div>before</div><div id=a>inner one</div><div>between</div><div id=b>inner two</div>", shadow: false);
        RgbaImage actual = Draw("<div>before</div><div id=a></div><div>between</div><div id=b></div>", shadow: true);
        Assert.Equal(expected.Pixels, actual.Pixels);

        static RgbaImage Draw(string body, bool shadow)
        {
            var (md, p, _) = Open(body);
            MutableNode a = md.GetElementById("a"), b = md.GetElementById("b");
            if (shadow)
            {
                (a, b) = (Attach(md, a, "inner one"), Attach(md, b, "inner two"));
                p.Flush();
            }

            Assert.True(p.SetBaseAndExtent(a.FirstChild, 3, b.FirstChild, 5));
            var retained = new RetainedDisplayList();
            p.Repaint(new Painter(), retained, new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault(), Scroll = p.Page.Scroll });
            return DisplayListRasterizer.Render(retained.Current, 400, 300, new RasterOptions { Background = PaintColor.White });
        }

        static MutableNode Attach(MutableDocument md, MutableNode host, string text)
        {
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.AppendChild(md.CreateTextNode(text));
            return root;
        }
    }
}
