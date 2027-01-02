using System;
using System.Globalization;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Stacking contexts that come, go and change what scopes they open, as a popup that fades in over a link does. Every step holds the list and
// pixels against a full paint.
public sealed class PatchSpliceTests
{
    private const string Style = "<style>body{margin:8px;font-size:10px}p{margin:2px 0}"
        + ".pop{position:absolute;z-index:5;left:40px;top:30px;width:150px;background:#fed;border:1px solid #333}"
        + ".pop div{overflow:hidden;height:14px}.pop b{position:relative;z-index:1}.pop .long{overflow:hidden;height:12px}.tip{position:absolute;left:200px;top:10px;width:60px;background:#def}</style>";

    private static readonly string Filler = string.Concat(Enumerable.Range(0, 8).Select(i => "<p id=p" + i + ">more " + i + "</p>"));

    // Text enough that painting a popup many times over stays far from the payload a list is rebuilt at.
    private static readonly string Article = "<p style='font-size:4px'>" + string.Concat(Enumerable.Repeat("words of the article under the pointer ", 60)) + "</p>";

    private static PatchReachTests.View Make(string before = "", string after = "") =>
        new(Style + "<p id=head style='background:#eee'>head</p>" + before + Filler + Article + after);

    private static MutableNode Popup(PatchReachTests.View view, string style, string? parent = null)
    {
        MutableNode popup = view.Document.CreateElement("div");
        popup.SetAttribute("class", "pop");
        popup.SetAttribute("style", style);
        MutableNode picture = view.Document.CreateElement("div"), lifted = view.Document.CreateElement("b"), extract = view.Document.CreateElement("span"), faded = view.Document.CreateElement("p");
        picture.AppendChild(view.Document.CreateTextNode("a picture "));
        lifted.AppendChild(view.Document.CreateTextNode("lifted"));
        picture.AppendChild(lifted);
        extract.SetAttribute("style", "outline:1px solid red");
        extract.AppendChild(view.Document.CreateTextNode("an extract of the article"));
        faded.SetAttribute("style", "opacity:.5");
        faded.AppendChild(view.Document.CreateTextNode("faded"));
        popup.AppendChild(picture);
        popup.AppendChild(extract);
        popup.AppendChild(faded);
        MutableNode scroller = view.Document.CreateElement("p");
        scroller.SetAttribute("class", "long");
        scroller.AppendChild(view.Document.CreateTextNode("an extract that is longer than the two lines its box has room for, so there is something to scroll"));
        popup.AppendChild(scroller);
        (parent is null ? view.Document.Root.QuerySelector("body") : view.Element(parent)).AppendChild(popup);
        return popup;
    }

    // Whatever follows a spliced stretch is still patched where it now stands.
    private static void TouchTheRest(PatchReachTests.View view, string where, int step)
    {
        view.Element("#p5").SetAttribute("style", "color:#" + (step % 10).ToString(CultureInfo.InvariantCulture) + "00;background:#ffc");
        view.Check(true, where + ", a later box");
        view.Element("#head").SetAttribute("style", "background:#ee" + (step % 10).ToString(CultureInfo.InvariantCulture));
        view.Check(true, where + ", an earlier box");
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("<div class=tip>tip</div>", "")]
    [InlineData("", "<div class=tip>tip</div>")]
    [InlineData("<div class=tip style='z-index:9'>tip</div>", "<div class=tip style='z-index:2'>tip</div>")]
    public void APopupThatFadesInAndOutIsPatched(string before, string after)
    {
        PatchReachTests.View view = Make(before, after);
        for (int round = 0; round < 2; round++)
        {
            MutableNode popup = Popup(view, "opacity:0");
            int units = view.Painter.SplicedUnits;
            view.Check(true, "added");
            Assert.True(view.Painter.SplicedUnits > units, "the popup was not painted as a whole");
            TouchTheRest(view, "added", round);
            foreach (string opacity in new[] { "0.3", "0.7", "1", "0.4", "0" })
            {
                popup.SetAttribute("style", "opacity:" + opacity);
                view.Check(true, "opacity " + opacity);
            }

            TouchTheRest(view, "faded", round + 3);
            popup.QuerySelector("span").SetAttribute("style", "color:#080");
            view.Check(true, "inside");
            popup.Remove();
            view.Check(true, "removed");
            TouchTheRest(view, "removed", round + 5);
        }
    }

    // Wikipedia's tables: borders collapsed elsewhere on the page do not keep a popup from being painted alone.
    [Fact]
    public void APopupOnAPageWithCollapsedTablesIsPatched()
    {
        PatchReachTests.View view = Make(after: "<table style='border-collapse:collapse'><tr><td style='border:1px solid red'>cell</td></tr></table>");
        MutableNode popup = Popup(view, "opacity:.5");
        int units = view.Painter.SplicedUnits;
        view.Check(true, "added");
        popup.SetAttribute("style", "opacity:1");
        view.Check(true, "opaque");
        popup.Remove();
        view.Check(true, "removed");
        Assert.True(view.Painter.SplicedUnits > units, "the popup was not painted as a whole");
        TouchTheRest(view, "removed", 2);
    }

    // A box inside a context is made again while the context itself changes what it opens: it goes in once.
    [Fact]
    public void AContextAddedInsideOnePaintedAgainIsPaintedOnce()
    {
        PatchReachTests.View view = Make();
        MutableNode popup = Popup(view, "opacity:.5");
        view.Check(true, "added");
        MutableNode inner = view.Document.CreateElement("div");
        inner.SetAttribute("style", "position:relative;z-index:2;filter:brightness(2)");
        inner.AppendChild(view.Document.CreateTextNode("inner"));
        popup.AppendChild(inner);
        popup.SetAttribute("style", "opacity:1");
        view.Check(null, "added inside");
        inner.Remove();
        popup.SetAttribute("style", "opacity:.5");
        view.Check(null, "removed inside");
        TouchTheRest(view, "after", 3);
    }

    // The visited colors are put on for the paint of a patch as for a full one, and taken off again after it.
    [Fact]
    public void AVisitedLinkInAContextThatComesAndGoesShowsItsVisitedColor()
    {
        const string Link = "<style>a{display:block;height:12px;background:#ff0000;text-decoration:none}a:visited{background-color:#00ff00}</style>";
        var view = new PatchReachTests.View(Style + Link + "<p id=head style='background:#eee'>head</p>" + Filler + Article + "<div id=into></div>", visited: true);
        foreach (string style in new[] { "opacity:.5", "" })
        {
            MutableNode popup = view.Document.CreateElement("div"), link = view.Document.CreateElement("a"), plain = view.Document.CreateElement("a");
            popup.SetAttribute("class", "pop");
            popup.SetAttribute("style", style);
            link.SetAttribute("href", "one");
            link.AppendChild(view.Document.CreateTextNode("visited"));
            popup.AppendChild(link);
            int units = view.Painter.SplicedUnits;
            view.Element("body").AppendChild(popup);
            view.Check(true, "added " + style);
            popup.SetAttribute("style", "opacity:1");
            view.Check(true, "opaque");
            Assert.True(style.Length == 0 || view.Painter.SplicedUnits > units, "the popup was not painted as a whole");

            // A link outside any popup is added by the other path.
            plain.SetAttribute("href", "two");
            view.Element("#into").AppendChild(plain);
            view.Check(true, "added beside");
            AssertColors(view, visited: true);
            popup.Remove();
            view.Check(true, "removed");
            plain.Remove();
            view.Check(true, "removed beside");
        }
    }

    // The list holds the visited color, and a paint that puts none on finds the unvisited one on the boxes.
    private static void AssertColors(PatchReachTests.View view, bool visited)
    {
        Assert.Equal(visited, Shows(view.List.Current, 0, 255));
        Assert.False(Shows(view.List.Current, 255, 0), "a link was painted unvisited");
        var unswapped = new DisplayList();
        new Painter { UnvisitedOnly = true }.Paint(view.Page.Page.Fragments, unswapped, new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault(), Scroll = view.Page.Page.Scroll });
        Assert.False(Shows(unswapped, 0, 255), "the visited colors were left on the boxes");
    }

    private static bool Shows(DisplayList list, byte red, byte green)
    {
        byte[] pixels = DisplayListRasterizer.Render(list, 400, 300, new RasterOptions()).Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] == red && pixels[i + 1] == green && pixels[i + 2] == 0 && pixels[i + 3] == 255)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void OnePopupReplacedByAnotherIsPatched()
    {
        PatchReachTests.View view = Make(after: "<div class=tip style='z-index:7'>tip</div>");
        MutableNode first = Popup(view, "opacity:.2");
        view.Check(true, "first");
        first.Remove();
        MutableNode second = Popup(view, "opacity:0;left:60px");
        view.Check(true, "replaced");
        Popup(view, "z-index:1;top:70px");
        Popup(view, "z-index:8;top:90px");
        second.SetAttribute("style", "opacity:1;left:60px");
        view.Check(true, "two more");
        TouchTheRest(view, "two more", 1);
    }

    // What a patch may not paint alone still ends as a full paint does.
    [Theory]
    [InlineData("<div id=into style='overflow:hidden;height:60px'></div>", "")]
    [InlineData("<div id=into style='position:relative;z-index:1;opacity:.5'></div>", "")]
    [InlineData("<div id=into></div>", "z-index:-1")]
    [InlineData("<div id=into></div>", "mix-blend-mode:multiply")]
    [InlineData("<div id=into></div>", "position:fixed")]
    [InlineData("<div id=into style='position:sticky;top:0'></div>", "")]
    [InlineData("<div id=into style='display:flex'></div>", "")]
    [InlineData("<div id=into style='transform:translate(3px)'></div>", "backdrop-filter:blur(2px)")]
    public void APopupUnderWhatReachesIntoItShowsAsAFullPaintDoes(string into, string style)
    {
        PatchReachTests.View view = Make(into);
        MutableNode popup = Popup(view, style + ";opacity:.5", "#into");
        view.Check(null, "added");
        popup.SetAttribute("style", style);
        view.Check(null, "opaque");
        popup.Remove();
        view.Check(null, "removed");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void RandomEditsOfStackingContextsShowAsAFullPaintDoes(int seed)
    {
        var random = new Random(seed);
        PatchReachTests.View view = Make("<div class=tip>tip</div><div id=holder></div>", "<div class=tip style='z-index:3;top:120px'>low</div>");
        var popups = new List<MutableNode>();
        var nested = new Dictionary<MutableNode, Stack<MutableNode>>();
        string[] opacities = ["0", "0.25", "0.75", "1"];
        for (int step = 0; step < 120; step++)
        {
            // Some steps make several edits, which one patch then follows.
            for (int extra = random.Next(4) == 0 ? 2 : 0; extra > 0 && popups.Count > 0; extra--)
            {
                Nest(view, random, popups[random.Next(popups.Count)], nested, opacities);
            }

            switch (random.Next(popups.Count == 0 ? 2 : 7))
            {
                case 6:
                    Nest(view, random, popups[random.Next(popups.Count)], nested, opacities);
                    break;
                case 0 or 1 when popups.Count < 5:
                    popups.Add(Popup(view, Random(random, opacities), random.Next(3) == 0 ? "#holder" : null));
                    break;
                case 2:
                    int gone = random.Next(popups.Count);
                    popups[gone].Remove();
                    popups.RemoveAt(gone);
                    break;
                case 3:
                    popups[random.Next(popups.Count)].SetAttribute("style", Random(random, opacities));
                    break;
                case 4:
                    popups[random.Next(popups.Count)].QuerySelector("span").SetAttribute("style", "color:#" + random.Next(1000).ToString("D3", CultureInfo.InvariantCulture));
                    break;
                default:
                    view.Element("#p" + random.Next(8)).SetAttribute("style", "background:#" + random.Next(1000).ToString("D3", CultureInfo.InvariantCulture));
                    break;
            }

            view.Check(null, "seed " + seed + " step " + step);
        }

        Assert.True(view.Painter.SplicedUnits > 0, "only " + view.Painter.SplicedUnits + " were painted as a whole");
    }

    // A positioned box or a plain one added to a popup or to a box already inside it, or the last one added taken out.
    private static void Nest(PatchReachTests.View view, Random random, MutableNode popup, Dictionary<MutableNode, Stack<MutableNode>> nested, string[] opacities)
    {
        if (!nested.TryGetValue(popup, out Stack<MutableNode>? inside))
        {
            nested[popup] = inside = new Stack<MutableNode>();
        }

        if (inside.Count > 0 && random.Next(3) == 0)
        {
            inside.Pop().Remove();
            return;
        }

        MutableNode inner = view.Document.CreateElement("div");
        inner.SetAttribute("style", random.Next(3) switch
        {
            0 => "",
            1 => "position:relative;" + Random(random, opacities) + ";top:0;filter:brightness(2)",
            _ => "position:relative;background:#cdf",
        });
        inner.AppendChild(view.Document.CreateTextNode("inner"));
        (inside.Count > 0 && random.Next(2) == 0 ? inside.Peek() : popup).AppendChild(inner);
        inside.Push(inner);
    }

    private static string Random(Random random, string[] opacities) =>
        "opacity:" + opacities[random.Next(opacities.Length)] + ";z-index:" + random.Next(0, 10).ToString(CultureInfo.InvariantCulture)
        + ";top:" + random.Next(0, 150).ToString(CultureInfo.InvariantCulture) + "px" + (random.Next(4) == 0 ? ";transform:scale(0.9)" : "");
}
