using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A select with its base appearance (CSS Forms 1): its button, its picker and what is in them.</summary>
public class SelectPickerTests
{
    private const string Base = "body{font:16px/20px sans-serif}select,::picker(select){appearance:base-select}";

    private static InteractivePage Page(string body, string style = "") => Ix.Page(body, 600, 400, Base + style);

    private static Layout.Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    private static void Click(InteractivePage p, string id)
    {
        Layout.Rect r = Box(p, id);
        p.HandlePointer(Ix.Down(r.X + 4, r.Y + 4, 1));
        p.HandlePointer(Ix.Up(r.X + 4, r.Y + 4, 2));
    }

    [Fact]
    public void TheKeyboardMovesFocusAmongTheOptionsAndOnlyEnterChangesTheValue()
    {
        InteractivePage p = Page("<select id=s><option id=a>One</option><option id=b>Two</option><option id=c>Three</option></select>");
        p.Focus(Ix.Id(p, "s"));
        void Press(string key) => p.HandleKey(Ix.Key(key));
        string Focused() => p.FocusedElement.GetAttribute("id") ?? string.Empty;
        Press("ArrowDown");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal("a", Focused());
        Press("End");
        Assert.Equal("c", Focused());
        Press("ArrowUp");
        Assert.Equal("b", Focused());
        Assert.Equal(0, p.GetSelectedIndex(Ix.Id(p, "s")));
        Press("Enter");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal(1, p.GetSelectedIndex(Ix.Id(p, "s")));
        Assert.Equal("s", Focused());
    }

    [Fact]
    public void ArrowsPassOverHiddenOptionsAndFollowVerticalWriting()
    {
        InteractivePage p = Page("<select id=s><option id=a>One</option><option hidden>No</option><option id=c>Three</option><option style='display:none'>No</option></select>");
        p.Focus(Ix.Id(p, "s"));
        void Press(string key) => p.HandleKey(Ix.Key(key));
        string Focused() => p.FocusedElement.GetAttribute("id") ?? string.Empty;
        Press("ArrowDown");
        Press("ArrowDown");
        Assert.Equal("c", Focused());
        Press("ArrowDown");
        Assert.Equal("c", Focused());
        Press("ArrowUp");
        Assert.Equal("a", Focused());

        InteractivePage v = Page("<select id=s><option id=a>One</option><option id=b>Two</option></select>", "select{writing-mode:vertical-rl}");
        v.Focus(Ix.Id(v, "s"));
        v.HandleKey(Ix.Key("ArrowDown"));
        v.HandleKey(Ix.Key("ArrowLeft"));
        Assert.Equal("b", v.FocusedElement.GetAttribute("id"));
        v.HandleKey(Ix.Key("ArrowRight"));
        Assert.Equal("a", v.FocusedElement.GetAttribute("id"));
    }

    [Fact]
    public void CancelingKeypressDoesNotKeepAPickerFromPicking()
    {
        InteractivePage p = Page("<select id=s><option>One</option><option id=b>Two</option></select>");
        p.Focus(Ix.Id(p, "s"));
        p.HandleKey(Ix.Key("ArrowDown"));
        p.HandleKey(Ix.Key("ArrowDown"));
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "b")), "keypress", e => e.PreventDefault());
        p.HandleKey(Ix.Key("Enter"));
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal(1, p.GetSelectedIndex(Ix.Id(p, "s")));
    }

    [Fact]
    public void TheKeyThatPicksInAListBoxTakesTheChoiceBackAndTypeAheadStartsAfreshInEachSelect()
    {
        InteractivePage p = Page("<select id=s size=3><option id=a>one</option><option id=b>two</option></select><select id=t multiple size=3><option id=c>one</option><option id=d>two</option></select>");
        void Press(string key) => p.HandleKey(Ix.Key(key));
        p.Focus(Ix.Id(p, "a"));
        Press(" ");
        Assert.True(p.IsOptionSelected(Ix.Id(p, "a")));
        Press(" ");
        Assert.False(p.IsOptionSelected(Ix.Id(p, "a")));
        Press("t");
        Assert.Equal("b", p.FocusedElement.GetAttribute("id"));
        p.Focus(Ix.Id(p, "c"));
        Press("t");
        Assert.Equal("d", p.FocusedElement.GetAttribute("id"));
    }

    [Fact]
    public void ASelectThatBecomesAListBoxNoLongerMatchesOpen()
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>" + Base + "</style><select id=s><option>One</option><option>Two</option></select>");
        InteractivePage p = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        MutableNode s = doc.GetElementById("s")!;
        doc.SetFormState(s, FormStateKind.Open, true);
        p.Flush();
        Assert.True(s.Matches(":open"));
        s.SetAttribute("size", "2");
        Assert.False(s.Matches(":open"));
        s.RemoveAttribute("size");
        Assert.True(s.Matches(":open"));
    }

    // The cascade gives options their look by what the select computes to, which a class can change after the first layout.
    [Theory]
    [InlineData(".c,.c::picker(select){appearance:base-select}")]
    [InlineData("select{appearance:base-select}.c::picker(select){appearance:base-select}")]
    public void OptionsTakeTheRowsOfBaseAppearanceWhenItStartsToApply(string css)
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>body{font:16px/20px sans-serif}" + css + "</style><select id=s><option id=a>One</option></select>");
        InteractivePage p = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        MutableNode s = doc.GetElementById("s")!;
        doc.SetFormState(s, FormStateKind.Open, true);
        p.Flush();
        s.SetAttribute("class", "c");
        p.Flush(); // a change of appearance closes an open picker
        doc.SetFormState(s, FormStateKind.Open, true);
        p.Flush();
        Assert.Equal(24, Box(p, "a").Height);
    }

    [Fact]
    public void TheButtonOfASelectIsInert()
    {
        InteractivePage p = Page("<select id=s disabled><button id=b>x</button><option>One</option></select><input id=i>");
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal("i", p.FocusedElement.GetAttribute("id"));
    }

    [Fact]
    public void TheIconIsGeneratedAndSourceWhitespaceMakesNoLines()
    {
        InteractivePage p = Page("<select id=s>\n  <option id=a>One</option>\n  <option id=b>Two</option>\n</select>");
        InteractivePage bare = Page("<select id=s><option>One</option></select>", "select::picker-icon{content:none}");
        Assert.True(Box(p, "s").Width > Box(bare, "s").Width + 8, Box(p, "s").ToString());
        Click(p, "s");
        Assert.Equal(Box(p, "a").Bottom, Box(p, "b").Y, 0.01);
    }

    // CSS Anchor Positioning 1 section 6.5: the option that is kept is a full layout, not the measuring pass that tried it.
    [Theory]
    [InlineData("flex")]
    [InlineData("grid")]
    public void ABoxPlacedWithPositionTryFallbacksKeepsItsContent(string display)
    {
        InteractivePage p = Ix.Page(
            "<div style='anchor-name:--a;width:40px;height:20px'></div><div id=p><div style='display:" + display + "'><span id=c>one</span></div></div>", 600, 400,
            "#p{position:absolute;position-anchor:--a;position-area:block-end span-inline-end;position-try-fallbacks:flip-block}");
        Assert.True(Box(p, "c").Width > 0, Box(p, "c").ToString());
    }

    [Fact]
    public void TheSelectIsABoxAroundItsButtonAndThePickerOpensBelowIt()
    {
        InteractivePage p = Page("<select id=s><option id=a>One</option><option id=b>Two longer option</option></select><div id=d>x</div>");
        Layout.Rect s = Box(p, "s");
        Assert.True(s.Height >= 24, s.ToString());
        Assert.Equal(0, Box(p, "a").Height);
        double below = Box(p, "d").Y;

        Click(p, "s");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Layout.Rect a = Box(p, "a"), b = Box(p, "b");
        Assert.True(a.Y >= s.Bottom, a.ToString());
        Assert.Equal(24, a.Height, 0.01);
        Assert.Equal(a.Bottom, b.Y, 0.01);
        Assert.Equal(a.Width, b.Width, 0.01);
        Assert.Equal(below, Box(p, "d").Y);
        Assert.Equal("a", Ix.At(p, a.X + 3, a.Y + 3));
    }

    [Fact]
    public void AClickOnAnOptionPicksItAndClosesThePicker()
    {
        InteractivePage p = Page("<select id=s><option>One</option><option id=b>Two</option></select>");
        Click(p, "s");
        Click(p, "b");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal(1, p.GetSelectedIndex(Ix.Id(p, "s")));
    }

    [Fact]
    public void AButtonAndSelectedContentAreTheSelectsOwnBoxes()
    {
        InteractivePage p = Page("<select id=s><button><span id=c style='display:inline-block;width:50px;height:10px'></span></button><option>One</option></select>");
        Assert.Equal(50, Box(p, "c").Width, 0.01);
        Assert.True(Box(p, "c").X > Box(p, "s").X);
    }

    [Fact]
    public void TheOpenStateIsTheDocumentsWhoeverSetsIt()
    {
        InteractivePage p = Page("<select id=s><option id=a>One</option></select><select id=t><option id=b>Two</option></select>", "#s:open{width:200px}");
        Click(p, "s");
        Assert.Equal(200, Box(p, "s").Width, 0.01);
    }

    [Fact]
    public void APickerAScriptRuntimeOpensIsDrawnAndAClickElsewhereClosesIt()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>" + Base + "</style><body style='margin:0'><select id=s><option id=a>One</option></select><div id=d style='height:200px;margin-top:100px'></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        MutableNode select = md.GetElementById("s");
        md.SetFormState(select, FormStateKind.Open, true);
        p.Flush();
        Assert.True(p.IsDropdownOpen(p.NodeOf(select)));
        Assert.True(p.Layout.GetBoundingClientRect(p.NodeOf(md.GetElementById("a"))).Height > 0);

        Layout.Rect d = p.Layout.GetBoundingClientRect(p.NodeOf(md.GetElementById("d")));
        p.HandlePointer(Ix.Down(d.X + 300, d.Y + 100, 1));
        p.HandlePointer(Ix.Up(d.X + 300, d.Y + 100, 2));
        Assert.False(p.IsDropdownOpen(p.NodeOf(select)));
        Assert.Null(md.GetFormState(select, FormStateKind.Open));
    }

    [Fact]
    public void WithoutABasePickerTheDropDownListsTheOptions()
    {
        InteractivePage p = Ix.Page("<select id=s style='appearance:base-select'><option id=a>One</option></select>", 600, 400, "");
        Click(p, "s");
        Assert.True(Box(p, "a").Height > 0);
    }

    [Fact]
    public void TheButtonTakesNothingFromTheRulesForButtons()
    {
        InteractivePage p = Page("<div style='color:green'><select id=s><button id=b>Open</button><option>One</option></select></div>");
        Assert.Equal(p.GetResolvedValue(Ix.Id(p, "s"), "color"), p.GetResolvedValue(Ix.Id(p, "b"), "color"));
        Assert.Equal("0px", p.GetResolvedValue(Ix.Id(p, "b"), "padding-left"));
    }

    [Theory]
    [InlineData("multiple", 96)]
    [InlineData("size=2", 48)]
    public void AListBoxIsAsManyRowsHighAsItsSizeSays(string attribute, double content)
    {
        InteractivePage p = Page("<select id=s " + attribute + "><option>One</option></select>");
        Assert.Equal(content + 2, Box(p, "s").Height);
    }

    [Fact]
    public void TheBoxOfASelectDoesNotClipItsContentLikeTheNativeDropDown()
    {
        InteractivePage p = Page("<select id=s><option>One</option></select>");
        Assert.Equal("visible", p.GetResolvedValue(Ix.Id(p, "s"), "overflow-x"));
    }

    [Theory]
    [InlineData("<select id=s><option>One</option></select>")]
    [InlineData("<select id=s><button id=b>Open</button><option>One</option></select>")]
    public void ThePointerOverASelectHoversIt(string html)
    {
        InteractivePage p = Page(html, "select:hover{width:200px}select:active{height:60px}");
        Layout.Rect r = Box(p, "s");
        p.HandlePointer(Ix.Move(r.X + 12, r.Y + 10, 1));
        Assert.Equal(200, Box(p, "s").Width);
        p.HandlePointer(Ix.Down(r.X + 12, r.Y + 10, 2));
        Assert.Equal(60, Box(p, "s").Height);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TheFocusedOptionShowsItsRingUnlessThePointerOpenedThePicker(bool clicked, bool ring)
    {
        var md = MutableDocument.Parse("<style>" + Base + "option:focus-visible{width:300px}</style><select id=s><option id=a>One</option></select>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        if (clicked)
        {
            Click(p, "s");
        }
        else
        {
            md.SetFormState(p.MutableNodeOf(Ix.Id(p, "s")), FormStateKind.Open, true);
        }

        p.Flush();
        Assert.Equal("a", p.FocusedElement.IsNull ? "none" : p.FocusedElement.GetAttribute("id"));
        Assert.Equal(ring, Box(p, "a").Width >= 300);
    }

    [Fact]
    public void OnlyAnOptionClosesThePickerWhenClickedInIt()
    {
        InteractivePage p = Page("<select id=s><div id=d>Heading</div><button id=b type=button>Help</button><option id=a>One</option></select>",
            "::picker(select){padding:20px}");
        Click(p, "s");
        Click(p, "d");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Click(p, "b");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Layout.Rect heading = Box(p, "d");
        p.HandlePointer(Ix.Down(heading.X + 4, heading.Y - 10, 3));
        p.HandlePointer(Ix.Up(heading.X + 4, heading.Y - 10, 4));
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Click(p, "a");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
    }

    [Fact]
    public void TheOptionsOfAListBoxTakeTheFocusAndSpaceToggles()
    {
        InteractivePage p = Page("<button id=before>b</button><select id=s multiple><option id=a>One</option><option id=b>Two</option><option disabled>x</option>" +
            "<option id=c>Three</option></select><button id=after>a</button>");
        string Focused() => p.FocusedElement.GetAttribute("id") ?? string.Empty;
        void Press(string key) => p.HandleKey(Ix.Key(key));
        p.Focus(Ix.Id(p, "before"));
        Press("Tab");
        Assert.Equal("a", Focused());
        Press(" ");
        Press("ArrowDown");
        Press("Enter");
        Press("ArrowDown");
        Assert.Equal("c", Focused());
        Assert.Equal([0, 1], Selected(p));
        Press("Tab");
        Assert.Equal("after", Focused());
        Click(p, "a");
        Assert.Equal([1], Selected(p));
        Assert.Equal("a", Focused());
    }

    private static readonly string[] ListIds = ["a", "b", "c"];

    private static int[] Selected(InteractivePage p) => [.. ListIds.Select((id, i) => (id, i)).Where(o => p.IsOptionSelected(Ix.Id(p, o.id))).Select(o => o.i)];

    // HTML, the select element: the picker closes when the select stops having its base appearance or becomes a list box.
    [Theory]
    [InlineData("style", "appearance:auto")]
    [InlineData("size", "4")]
    [InlineData("multiple", "")]
    public void AChangeOfWhatThePickerIsClosesIt(string attribute, string value)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>" + Base + "</style><select id=s><option>One</option></select>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        MutableNode s = md.GetElementById("s");
        p.Focus(p.NodeOf(s));
        p.HandleKey(Ix.Key("ArrowDown"));
        Assert.True(md.GetFormState(s, FormStateKind.Open));
        s.SetAttribute(attribute, value);
        p.Flush();
        Assert.NotEqual(true, md.GetFormState(s, FormStateKind.Open));
        p.Flush();
        Assert.False(p.IsDropdownOpen(p.NodeOf(s)));
    }

    [Theory]
    [InlineData("<div id=o popover>x</div>", true, false)]
    [InlineData("", false, true)]
    public void AnotherPopoverClosesThePickerButOneInsideItDoesNot(string outside, bool closes, bool inside)
    {
        InteractivePage p = Page("<select id=s><option>One" + (inside ? "<div id=o popover>x</div>" : "") + "</option></select>" + outside);
        p.Focus(Ix.Id(p, "s"));
        p.HandleKey(Ix.Key("ArrowDown"));
        p.ShowPopover(Ix.Id(p, "o"));
        Assert.Equal(closes, !p.IsDropdownOpen(Ix.Id(p, "s")));
    }

    private const string Three = "<select id=s><option id=a>One</option><option id=b>Two</option></select><p id=away>away</p>";

    private static (double X, double Y) Middle(InteractivePage p, string id)
    {
        Layout.Rect r = Box(p, id);
        return (r.X + (r.Width / 2), r.Y + (r.Height / 2));
    }

    private static void Press(InteractivePage p, string id)
    {
        (double x, double y) = Middle(p, id);
        p.HandlePointer(Ix.Down(x, y));
    }

    private static void Release(InteractivePage p, string id)
    {
        (double x, double y) = Middle(p, id);
        p.HandlePointer(Ix.Move(x, y, 1, MouseButtons.Primary));
        p.HandlePointer(Ix.Up(x, y, 2));
    }

    [Fact]
    public void APressOpensThePickerAndAReleaseOnAnotherOptionPicksIt()
    {
        InteractivePage p = Page(Three);
        Press(p, "s");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal("a", p.FocusedElement.GetAttribute("id"));
        Release(p, "s");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Press(p, "s");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Release(p, "s");
        Press(p, "s");
        Release(p, "b");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal(1, p.GetSelectedIndex(Ix.Id(p, "s")));
    }

    [Fact]
    public void ACanceledPressLeavesThePickerClosed()
    {
        InteractivePage p = Page(Three);
        p.Events.AddEventListener(Ix.Id(p, "s"), "mousedown", e => e.PreventDefault());
        Press(p, "s");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
    }

    [Fact]
    public void AOneRowMultipleSelectTogglesItsOptionsAndStaysOpen()
    {
        InteractivePage p = Page("<select id=s multiple size=1><option id=a>One</option><option id=b>Two</option></select>");
        Press(p, "s");
        Release(p, "s");
        Press(p, "a");
        Release(p, "a");
        Press(p, "b");
        Release(p, "b");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        p.HandleKey(Ix.Key("Enter"));
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.True(p.IsOptionSelected(Ix.Id(p, "a")));
        Assert.False(p.IsOptionSelected(Ix.Id(p, "b")));
    }

    [Fact]
    public void APickerWithInteractiveContentIsTabbedThroughLikeADialog()
    {
        InteractivePage p = Page("<select id=s><a id=l href=x>Link</a><option id=a>One</option><button id=c>C</button><option id=b>Two</option></select>");
        p.Focus(Ix.Id(p, "s"));
        void Key(string key) => p.HandleKey(Ix.Key(key));
        string Focused() => p.FocusedElement.GetAttribute("id") ?? string.Empty;
        Key(" ");
        Assert.Equal("l", Focused());
        Key("Tab");
        Assert.Equal("a", Focused());
        Key("Tab");
        Assert.Equal("c", Focused());
        Key("ArrowDown");
        Assert.Equal("b", Focused());
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
    }

    [Fact]
    public void PointingAtAnOptionOfAnOpenPickerDoesNotPointAtTheSelect()
    {
        InteractivePage p = Page("<div id=d><select id=s><option id=a>One</option></select></div>", "#d:hover,#s:hover,#a:hover{text-indent:1px}");
        Press(p, "s");
        Release(p, "s");
        (double x, double y) = Middle(p, "a");
        p.HandlePointer(Ix.Move(x, y, 3));
        Assert.Equal("1px", p.GetResolvedValue(Ix.Id(p, "a"), "text-indent"));
        Assert.Equal("0px", p.GetResolvedValue(Ix.Id(p, "d"), "text-indent"));
    }

    [Fact]
    public void APickerWithADiscreteDisplayTransitionLeavesByIt()
    {
        InteractivePage p = Page("<select id=s><option id=a>One</option></select>", "::picker(select){transition:display 10s allow-discrete}");
        Press(p, "s");
        Release(p, "s");
        Press(p, "s");
        Release(p, "s");
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.True(Box(p, "a").Height > 0);
        p.Advance(16);
        p.Advance(20000);
        Assert.Equal(0, Box(p, "a").Height);
    }

    [Fact]
    public void ACanceledReleaseOnAnOptionPicksNothing()
    {
        InteractivePage p = Page(Three);
        Press(p, "s");
        Release(p, "s");
        p.Events.AddEventListener(Ix.Id(p, "s"), "mouseup", e => e.PreventDefault());
        Press(p, "b");
        Release(p, "b");
        Assert.True(p.IsDropdownOpen(Ix.Id(p, "s")));
        Assert.Equal(0, p.GetSelectedIndex(Ix.Id(p, "s")));
    }

    [Fact]
    public void OpeningShowsTheSelectedOptionAndPagingGoesToTheEdgeOfWhatIsInSightFirst()
    {
        var options = new System.Text.StringBuilder("<select id=s>");
        for (int i = 0; i < 60; i++)
        {
            options.Append("<option id=o").Append(i).Append(i == 30 ? " selected>" : ">").Append(i).Append("</option>");
        }

        InteractivePage p = Page(options + "</select>");
        p.Focus(Ix.Id(p, "s"));
        p.HandleKey(Ix.Key("ArrowDown"));
        double top = Box(p, "o30").Y;
        Assert.InRange(top, 0, 400);
        p.HandleKey(Ix.Key("PageDown"));
        string edge = p.FocusedElement.GetAttribute("id")!;
        p.HandleKey(Ix.Key("PageDown"));
        Assert.NotEqual(edge, p.FocusedElement.GetAttribute("id"));
        Assert.NotEqual(top, Box(p, "o30").Y);
    }

    [Fact]
    public void APickerWhoseOpenRulesChangeItsAppearanceClosesAtOnce()
    {
        InteractivePage p = Page(Three, "select:open::picker(select){appearance:auto}");
        p.Focus(Ix.Id(p, "s"));
        p.HandleKey(Ix.Key("ArrowDown"));
        p.Flush();
        Assert.False(p.IsDropdownOpen(Ix.Id(p, "s")));
    }

    private static (MutableDocument Doc, InteractivePage Page) Live(string style, string body)
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>" + style + "</style>" + body);
        return (doc, InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 }));
    }

    // The picker opens while the document has changes the page has not taken in, as after a script that adds a sheet and calls showPicker().
    [Fact]
    public void APickerOpenedAheadOfAFlushClosesWhenItStopsBeingOne()
    {
        var (doc, p) = Live("select{appearance:base-select}", "<select id=s><option>One</option></select>");
        MutableNode sheet = doc.CreateElement("style");
        sheet.AppendChild(doc.CreateTextNode("::picker(select){appearance:base-select}"));
        doc.DocumentElement.AppendChild(sheet);
        MutableNode s = doc.GetElementById("s")!;
        doc.SetFormState(s, FormStateKind.Open, true);
        p.Flush();
        Assert.True(s.Matches(":open"));
        sheet.Remove();
        p.Flush();
        Assert.False(s.Matches(":open"));
    }

    // showPicker() and the change after it can reach the page in one flush.
    [Fact]
    public void APickerThatStopsBeingOneBeforeThePageSawItOpenCloses()
    {
        var (doc, p) = Live(Base, "<select id=s><option>One</option></select>");
        MutableNode s = doc.GetElementById("s")!;
        MutableNode sheet = doc.CreateElement("style");
        sheet.AppendChild(doc.CreateTextNode("::picker(select){appearance:base-select;color:red}"));
        doc.DocumentElement.AppendChild(sheet);
        p.Flush();
        doc.SetFormState(s, FormStateKind.Open, true);
        doc.GetElementById("s")!.SetAttribute("style", "appearance:auto");
        p.Flush();
        Assert.False(s.Matches(":open"));
    }

    // What it was before it opened does not count.
    [Fact]
    public void APickerOpenedAfterItsAppearanceChangedStaysOpen()
    {
        var (doc, p) = Live(Base, "<select id=s><option>One</option></select>");
        MutableNode s = doc.GetElementById("s")!;
        s.SetAttribute("style", "appearance:auto");
        doc.SetFormState(s, FormStateKind.Open, true);
        p.Flush();
        Assert.True(s.Matches(":open"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpenPickerIsPaintedAgainWhenAClassAboveChangesItsRules(bool slotted)
    {
        string rules = slotted
            ? "::slotted(select),::slotted(select)::picker(select){appearance:base-select}.a ::slotted(select)::picker(select){background:lime}"
            : Base + ".a select::picker(select){background:lime}";
        var (doc, p) = Live(slotted ? "" : rules, slotted ? "<div id=h><select id=s><option id=o>One</option></select></div>" : "<div id=w><select id=s><option id=o>One</option></select></div>");
        MutableNode wrapper = doc.GetElementById(slotted ? "h" : "w");
        if (slotted)
        {
            MutableNode root = wrapper.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.SetInnerHtml("<style>" + rules + "</style><div id=w><slot></slot></div>");
            wrapper = root.FirstChild.NextSibling;
        }

        doc.SetFormState(doc.GetElementById("s"), FormStateKind.Open, true);
        p.Flush();
        var list = new RetainedDisplayList();
        int Green()
        {
            p.Repaint(new Painter(), list, new PaintOptions(600, 400) { Fonts = FontProviders.CreateDefault(), Scroll = p.Page.Scroll });
            RgbaImage image = DisplayListRasterizer.Render(list.Current, 600, 400, new RasterOptions());
            return Enumerable.Range(0, image.Pixels.Length / 4).Count(i => image.Pixels[i * 4] == 0 && image.Pixels[(i * 4) + 1] == 255 && image.Pixels[(i * 4) + 2] == 0);
        }

        Assert.Equal(0, Green());
        wrapper.SetAttribute("class", "a");
        p.Flush();
        Assert.NotEqual(0, Green());
        wrapper.RemoveAttribute("class");
        p.Flush();
        Assert.Equal(0, Green());
    }

    // The picker is the parent of the options in the flat tree.
    [Fact]
    public void OptionsInheritFromThePicker()
    {
        var (doc, p) = Live(Base + "select{color:rgb(1,2,3)}::picker(select){color:rgb(0,100,0)}.a select::picker(select){color:rgb(0,0,200)}",
            "<div id=w><select id=s><button id=b>x</button><option id=o>One</option><optgroup label=g><option id=g>Two</option></optgroup></select></div>");
        doc.SetFormState(doc.GetElementById("s"), FormStateKind.Open, true);
        p.Flush();
        string Color(string id) => p.GetResolvedValue(Ix.Id(p, id), "color")!;
        Assert.Equal("rgb(0, 100, 0)", Color("o"));
        Assert.Equal("rgb(0, 100, 0)", Color("g"));
        Assert.Equal("rgb(1, 2, 3)", Color("b"));
        doc.GetElementById("w").SetAttribute("class", "a");
        p.Flush();
        Assert.Equal("rgb(0, 0, 200)", Color("o"));
        Assert.Equal("rgb(0, 0, 200)", Color("g"));
        doc.GetElementById("w").RemoveAttribute("class");
        p.Flush();
        Assert.Equal("rgb(0, 100, 0)", Color("o"));
    }

    [Theory]
    [InlineData(false, "rgb(200, 0, 0)")]
    [InlineData(true, "rgb(100, 0, 0)")]
    public void OptionsFollowWhatThePickerBecomesAsItOpens(bool transition, string expected)
    {
        var (doc, p) = Live(Base + "::picker(select){color:black}select:open::picker(select){color:rgb(200,0,0)}"
            + (transition ? "::picker(select){transition:color 100s steps(1,jump-both)}@starting-style{select:open::picker(select){color:black}}" : ""),
            "<select id=s><option id=o>One</option></select><button id=b>b</button>");
        string Color() => p.GetResolvedValue(Ix.Id(p, "o"), "color")!;
        Assert.Equal("rgb(0, 0, 0)", Color());
        Click(p, "b");
        doc.SetFormState(doc.GetElementById("s")!, FormStateKind.Open, true);
        p.Flush();
        p.Advance(16);
        p.Advance(32);
        Assert.Equal(expected, Color());
    }
}
