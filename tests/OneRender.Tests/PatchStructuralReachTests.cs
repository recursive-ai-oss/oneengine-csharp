using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Content added and removed on pages that hold what a patch once gave up on: boxes left out behind a clip, replaced pictures, units with no
// scope of their own, and boxes with deferred content under them. The list and pixels equal those of a full paint.
public sealed class PatchStructuralReachTests
{
    private const string Style = "<style>body{margin:8px;font-size:10px}p,ul{margin:0}#side{position:absolute;left:250px;top:0;width:120px;height:80px;overflow:auto}"
        + "li{position:relative;height:20px;background:#eef}</style>";

    private static readonly string Filler = string.Concat(Enumerable.Repeat("<p>more</p>", 8));

    private static readonly string Side = "<ul id=side>" + string.Concat(Enumerable.Range(0, 60).Select(i => "<li>item " + i + "</li>")) + "</ul>";

    // The first paragraph gives added content something with items to follow.
    private static PatchReachTests.View Make(string body) => new(Style + "<p style='background:#eee'>head</p>" + body + Filler);

    private static void Add(PatchReachTests.View view, string parent, string text)
    {
        MutableNode added = view.Document.CreateElement("div");
        added.AppendChild(view.Document.CreateTextNode(text));
        view.Element(parent).AppendChild(added);
    }

    [Fact]
    public void ContentAddedAndRemovedBesideBoxesLeftOutBehindAClipIsPatched()
    {
        var view = Make("<div id=into style='width:200px'></div>" + Side);
        int mapped = view.Painter.MappedPaints;
        Add(view, "#into", "one");
        view.Check(true, "added");
        Add(view, "#into", "two");
        view.Check(true, "added again");
        view.Element("#into div").Remove();
        view.Check(true, "removed");
        Assert.True(view.Painter.MappedPaints > mapped, "the two layouts were not paired");
    }

    [Fact]
    public void ABoxLeftOutThatComesIntoViewIsPainted()
    {
        var view = Make("<div id=into style='width:200px'></div>" + Side);
        Add(view, "#into", "one");
        view.Check(true, "added");
        for (int i = 0; i < 20; i++)
        {
            view.Element("#side li").Remove();
        }

        Add(view, "#into", "two");
        view.Check(null, "moved into view");
    }

    // The parent's style makes the picture's box again, in the same fragment.
    [Fact]
    public void APictureWhoseBoxIsMadeAgainIsPatched()
    {
        var view = Make("<div id=at><img style='display:block' src=gone.png width=30 height=20><i style='display:block'>below</i></div>");
        view.Element("#at").SetAttribute("style", "white-space:pre");
        view.Check(true, "changed");
    }

    [Theory]
    [InlineData("flex", "")]
    [InlineData("grid", "overflow:hidden")]
    public void AnAnonymousItemRemovedIsPatched(string display, string extra)
    {
        var view = Make("<div id=box style='display:" + display + ";width:200px;" + extra + "'><span>first</span> loose text </div><p>after</p>");
        MutableNode box = view.Element("#box");
        box.LastChild!.Remove();
        view.Check(null, "removed");
    }

    [Fact]
    public void ContentAddedUnderABoxWithDeferredClippedContentIsPatched()
    {
        var view = Make("<div style='position:relative;z-index:1;width:200px;height:100px;background:#ffd'><div style='overflow:hidden;height:20px'><div style='position:relative;z-index:1'>deferred</div></div>"
            + "<p style='background:#fee'>first</p><div id=into></div></div>");
        Add(view, "#into", "one");
        view.Check(true, "added");
        view.Element("#into div").Remove();
        view.Check(true, "removed");
    }
}
