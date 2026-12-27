using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Directional marks decide <c>dir=auto</c> (HTML: the first character of bidirectional type L, R or AL).</summary>
public class DirAutoMarkTests
{
    private static ComputedStyle Style(string html)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    [Theory]
    [InlineData("&lrm;", "ltr")]
    [InlineData("&rlm;", "rtl")]
    [InlineData("&#x61C;", "rtl")]
    public void A_directional_mark_decides_dir_auto(string mark, string direction) =>
        Assert.Equal(direction, Style($"<div id=t dir=auto>{mark}{(direction == "ltr" ? "\u05d0" : "abc")}</div>").GetComputedValue("direction"));

    [Theory]
    [InlineData("<textarea id=t dir=auto>&rlm;</textarea>", "@1", "ltr")]
    [InlineData("<textarea id=t dir=auto></textarea>", "\u05d0", "rtl")]
    [InlineData("<input id=t dir=auto value=abc>", "\u05d0", "rtl")]
    public void A_value_set_later_decides_dir_auto(string control, string value, string direction)
    {
        MutableDocument live = MutableDocument.Parse("<!doctype html><body>" + control);
        live.Root.QuerySelector("#t").Value = value;
        Assert.Equal(direction, live.Root.QuerySelector("#t").Matches(":dir(rtl)") ? "rtl" : "ltr");
    }

    // HTML "auto directionality": a slot goes by what is assigned to it, else by what it holds; a slot inside another element's text stands for
    // its host's directionality.
    [Theory]
    [InlineData("<div><template shadowrootmode=open><slot dir=auto></slot></template><p id=t>\u05d0</p></div>", "rtl")]
    [InlineData("<div><template shadowrootmode=open><slot dir=auto>\u05d0</slot></template><p id=t>abc</p></div>", "ltr")]
    [InlineData("<div><template shadowrootmode=open><slot dir=auto></slot></template>\u05d0<p id=t></p></div>", "rtl")]
    [InlineData("<div><template shadowrootmode=open><slot dir=auto></slot></template><p id=t dir=ltr>\u05d0</p></div>", "ltr")]
    [InlineData("<div dir=rtl><template shadowrootmode=open><div id=x dir=auto><slot></slot>abc</div></template>q</div>", "rtl")]
    public void A_slot_takes_part_in_dir_auto(string html, string direction)
    {
        MutableDocument live = MutableDocument.Parse("<!doctype html><body>" + html);
        MutableNode host = live.Root.QuerySelector("body > div");
        MutableNode target = live.Root.QuerySelector("#t");
        if (target.IsNull)
        {
            target = host.ShadowRoot.QuerySelector("#x");
        }
        else if (!target.HasAttribute("dir"))
        {
            target = host.ShadowRoot.QuerySelector("slot");
        }

        Assert.Equal(direction, target.Matches(":dir(rtl)") ? "rtl" : "ltr");
    }

    [Theory]
    [InlineData("<input id=t type=password dir=auto value=&#x5D0;>")]
    [InlineData("<input id=t type=submit dir=auto value=&#x5D0;>")]
    [InlineData("<input id=t type=hidden dir=auto value=&#x5D0;>")]
    public void The_value_decides_dir_auto_for_every_auto_directionality_input(string control) =>
        Assert.True(MutableDocument.Parse("<!doctype html><body>" + control).Root.QuerySelector("#t").Matches(":dir(rtl)"));
}

/// <summary>DOM <c>adoptNode</c> leaves a template's contents with the template.</summary>
public class AdoptTemplateContentTests
{
    [Fact]
    public void Adopting_template_contents_from_another_document_does_nothing()
    {
        MutableDocument from = MutableDocument.Parse("<!doctype html><body><template><p>x</p></template>");
        MutableNode content = from.Root.QuerySelector("template").TemplateContent;
        MutableDocument to = MutableDocument.Parse("<!doctype html>");
        Assert.Equal(content, to.AdoptNode(content));
        Assert.Equal("<p>x</p>", from.SerializeChildren(from.Root.QuerySelector("template")));
    }
}
