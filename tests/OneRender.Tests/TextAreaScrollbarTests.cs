using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A text area is a scroll container (HTML rendering section, "the textarea element"): text that does not fit gets the bars its
/// <c>overflow</c> asks for, and they take room from its scrollport.
/// </summary>
public class TextAreaScrollbarTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0}textarea{font:20px/20px Liberation Sans;padding:0;border:0;width:80px;height:100px}</style>";

    private static HtmlPageOptions Options() =>
        new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Classic };

    private static InteractivePage Page(string body) => InteractivePage.Create(MutableDocument.Parse(Head + body), Options());

    [Theory]
    [InlineData("white-space:pre", "one two three", 80, 85)]
    [InlineData("white-space:normal", "a", 80, 100)]
    [InlineData("overflow-y:auto", "a b c d e f g h i j k l m n o p q r s t u v w x y z a b c d e f", 65, 100)]
    [InlineData("white-space:pre;overflow:hidden", "one two three", 80, 100)]
    public void BarsShowOnlyForTextThatDoesNotFit(string style, string text, int width, int height)
    {
        InteractivePage p = Page("<textarea id=t style='" + style + "'>" + text + "</textarea>");
        Assert.Equal((width, height), (p.Layout.ClientWidth(Ix.Id(p, "t")), p.Layout.ClientHeight(Ix.Id(p, "t"))));
    }

    [Theory]
    [InlineData("max-content")]
    [InlineData("min-content")]
    [InlineData("fit-content")]
    public void AnIntrinsicKeywordHeightHoldsTheTextWithTheHorizontalBarInside(string height)
    {
        InteractivePage p = Page("<textarea id=t style='white-space:pre;height:" + height + "'>one two three\n2\n3\n4\n5\n6\n7</textarea>");

        // Seven 20 px lines, less the 15 px bar for the scrollport; the lines then overflow it, so the vertical bar shows too.
        Assert.Equal((65, 125), (p.Layout.ClientWidth(Ix.Id(p, "t")), p.Layout.ClientHeight(Ix.Id(p, "t"))));
    }

    private static readonly string[] Styles =
        ["", "white-space:pre", "overflow:hidden", "overflow:scroll", "width:200px", "height:40px", "scrollbar-width:thin", "scrollbar-gutter:stable"];

    private static readonly string[] Texts = ["y", "x", "one two three four", "a b c d e f g h i j k l m n o p q r s t u v w x y z a b c d e f g h"];

    private static string Area(string style, string text) => "<div style='width:max-content'><textarea id=t style='" + style + "'>" + text + "</textarea></div><p>after</p>";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ChangesToATextAreaEqualAFreshPage(int seed)
    {
        var random = new Random(seed);
        var md = MutableDocument.Parse(Head + Area("", "x"));
        InteractivePage p = InteractivePage.Create(md, Options());
        var painter = new Painter();
        var retained = new RetainedDisplayList();
        var paint = new PaintOptions(400, 300);
        p.Repaint(painter, retained, in paint);
        MutableNode area = md.DocumentElement.LastChild.FirstChild.FirstChild;
        string style = "", text = "x";
        for (int step = 0; step < 60; step++)
        {
            if (random.Next(2) == 0)
            {
                style = Styles[random.Next(Styles.Length)] + ";" + Styles[random.Next(Styles.Length)];
                area.SetAttribute("style", style);
            }
            else
            {
                text = Texts[random.Next(Texts.Length)];
                if (area.FirstChild.IsNull)
                {
                    area.AppendChild(md.CreateTextNode(text));
                }
                else
                {
                    area.FirstChild.SetData(text);
                }
            }

            p.Flush();
            p.Repaint(painter, retained, in paint);
            retained.ClearDamage();
            var full = new RetainedDisplayList();
            InteractivePage.Create(MutableDocument.Parse(Head + Area(style, text)), Options()).Repaint(new Painter(), full, in paint);
            string where = "seed " + seed + " step " + step + " '" + style + "' '" + text + "'";
            Assert.True(
                DisplayListRasterizer.Render(retained.Current, 400, 300, new RasterOptions()).ToPng().AsSpan().SequenceEqual(
                    DisplayListRasterizer.Render(full.Current, 400, 300, new RasterOptions()).ToPng()),
                where);
        }
    }
}
