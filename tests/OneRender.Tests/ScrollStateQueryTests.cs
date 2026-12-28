using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>scroll-state()</c> container queries against the page's scroll positions, taken at each rendering update.</summary>
public class ScrollStateQueryTests
{
    private static readonly OneRender.Text.TextFontProvider Fonts = FontProviders.CreateDefault();

    private const string Sheet = "body{margin:0}#s{container-type:scroll-state;overflow:auto;height:100px;width:100px;scroll-snap-type:y proximity}"
        + "#f{height:400px}#stuck{position:sticky;top:0;container-type:scroll-state;height:20px}#snap{container-type:scroll-state;height:20px;scroll-snap-align:start}"
        + "#t,#u,#v{--down:no;--up:no;--stuck:no;--last:none;--snap:no}"
        + "@container scroll-state(scrollable: bottom){#t{--down:yes}}@container scroll-state(scrollable: top){#t{--up:yes}}"
        + "@container scroll-state(scrolled: bottom){#t{--last:bottom}}@container scroll-state(scrolled: top){#t{--last:top}}"
        + "@container scroll-state(stuck: top){#u{--stuck:yes}}@container scroll-state(snapped: y){#v{--snap:yes}}";

    [Fact]
    public void TheStateFollowsTheScrollAtTheNextRenderingUpdate()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>" + Sheet
            + "</style><div id=s><div id=snap><b id=v></b></div><div id=f><div id=t></div><div id=stuck><b id=u></b></div></div></div>");
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(Fonts) { ViewportWidth = 300, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);

        string Read(string id, string name)
        {
            DocumentStyles styles = page.FlushStyles();
            return styles.GetStyle(styles.Document.GetElementById(id)).GetPropertyValue(name);
        }

        Assert.Equal(("yes", "no", "none", "no", "yes"), (Read("t", "--down"), Read("t", "--up"), Read("t", "--last"), Read("u", "--stuck"), Read("v", "--snap")));

        page.ScrollBy(document.GetElementById("s"), new ScrollToOptions { Top = 200 });
        page.Advance(16);
        page.Advance(32);
        Assert.Equal(("yes", "yes", "bottom", "yes", "no"), (Read("t", "--down"), Read("t", "--up"), Read("t", "--last"), Read("u", "--stuck"), Read("v", "--snap")));

        // A position set outright is no relative scroll, so the last direction stays.
        page.ScrollTo(document.GetElementById("s"), new ScrollToOptions { Top = 0 });
        page.Advance(48);
        page.Advance(64);
        Assert.Equal(("no", "bottom"), (Read("t", "--up"), Read("t", "--last")));
    }
}
