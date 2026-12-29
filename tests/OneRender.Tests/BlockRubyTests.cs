using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>display: block ruby</c> is a block holding one ruby container (CSS Ruby 1 section 2, CSS Display 3 section 2).</summary>
public class BlockRubyTests
{
    [Theory]
    [InlineData("<div id=t style='display:block ruby'>a<rt>b</rt></div>")]
    [InlineData("<div style='display:grid'><ruby id=t>a<rt>b</rt></ruby></div>")]
    public void ABlockRubySetsItsAnnotationOverItsBase(string body)
    {
        // An annotation laid out as plain inline text would make the box one line wide and no taller than the base's line.
        TableLayoutTests.Lay block = TableLayoutTests.Run("<div style='font:20px/1 serif'>" + body + "</div>");
        TableLayoutTests.Lay inline = TableLayoutTests.Run("<div style='font:20px/1 serif'><div id=t><ruby>a<rt>b</rt></ruby></div></div>");
        Assert.Equal(inline["t"].Height, block["t"].Height);
    }

    private static InteractivePage Page(string body) => InteractivePage.Create(
        MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:20px/1 serif}</style><body>" + body), new HtmlPageOptions(FontProviders.CreateDefault()));

    [Theory]
    [InlineData("")]
    [InlineData("<rt>b</rt>")]
    public void ContentAddedToABlockRubyIsLaidOutAsIfItHadBeenThere(string before)
    {
        InteractivePage edited = Page("<div id=t style='display:block ruby'>" + before + "</div>");
        _ = edited.Page.Fragments;
        edited.MutableDocument!.GetElementById("t").SetInnerHtml("a<rt>b</rt>");
        InteractivePage built = Page("<div id=t style='display:block ruby'>a<rt>b</rt></div>");
        MutableNode t = edited.MutableDocument!.GetElementById("t");
        Assert.Equal(built.GetResolvedValue(built.MutableDocument!.GetElementById("t"), "height"), edited.GetResolvedValue(t, "height"));
        Assert.Equal(built.Page.Fragments.Dump(), edited.Page.Fragments.Dump());
    }

    [Fact]
    public void ABlockifiedRubyComputesToBlockRuby()
    {
        InteractivePage p = Page("<div style='display:grid'><ruby id=t>a<rt>b</rt></ruby></div>");
        Assert.Equal("block ruby", p.GetResolvedValue(p.MutableDocument!.GetElementById("t"), "display"));
    }
}
