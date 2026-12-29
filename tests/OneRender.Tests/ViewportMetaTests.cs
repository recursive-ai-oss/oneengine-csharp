using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using OneRender.Image;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class ViewportMetaTests
{
    private static readonly DeviceViewport Phone = new(400, 800, 3);

    [Theory]
    [InlineData(null, 980, 1960)]
    [InlineData("", 980, 1960)]
    [InlineData("width=device-width", 400, 800)]
    [InlineData("width = device-width initial-scale = 1.0", 400, 800)]
    [InlineData("WIDTH=Device-Width;initial-scale=1x", 400, 800)]
    [InlineData("width=500", 500, 1000)]
    [InlineData("width=345", 345, 690)]
    [InlineData("initial-scale=0.5", 800, 1600)]
    [InlineData("width=1000, initial-scale=1", 1000, 2000)]
    [InlineData("width=device-width, initial-scale=0.5", 800, 1600)]
    [InlineData("width=device-width, initial-scale=2", 400, 800)]
    [InlineData("initial-scale=0.1, minimum-scale=0.4", 1000, 2000)]
    [InlineData("width=999999999", 10000, 20000)]
    [InlineData("width=-5", 980, 1960)]
    [InlineData("width=NaN,initial-scale=Infinity,=,,width", 980, 1960)]
    public void TheElementSetsTheLayoutViewport(string? content, double width, double height)
    {
        DeviceViewport layout = ViewportMeta.Resolve(Phone, content);
        Assert.Equal((width, height), (layout.Width, layout.Height));
        Assert.Equal(Phone.Width * Phone.DevicePixelRatio, layout.Width * layout.DevicePixelRatio, 6);
    }

    [Fact]
    public void AnElementAScriptWritesIsFollowedAtTheNextRead()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><head></head><body><div id=d style=\"height:1px\"></div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 800 });
        page.MetaViewportDevice = new DeviceViewport(400, 800, 1);
        Assert.Equal(980, page.ViewportWidth);

        MutableNode meta = document.CreateElement("meta");
        meta.SetAttribute("name", "viewport");
        meta.SetAttribute("content", "width=345");
        document.Root.GetElementsByTagName("head")[0].AppendChild(meta);
        page.Flush();
        Assert.Equal(345, page.ViewportWidth);

        meta.SetAttribute("content", "width=device-width");
        page.Flush();
        Assert.Equal(400, page.ViewportWidth);

        page.MetaViewportDevice = null;
        meta.SetAttribute("content", "width=345");
        page.Flush();
        Assert.Equal(400, page.ViewportWidth);
    }

    [Fact]
    public void ScrollbarsCanBeChangedInPlace()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><div style=\"overflow:scroll;width:100px;height:100px\"><div id=i></div></div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()));
        double Inner() => page.GetBoundingClientRect(document.GetElementById("i")).Width;
        Assert.Equal(85, Inner());
        page.Scrollbars = OneRender.Layout.ScrollbarMode.Hidden;
        Assert.Equal(100, Inner());
        page.Scrollbars = OneRender.Layout.ScrollbarMode.Classic;
        Assert.Equal(85, Inner());
    }

    [Fact]
    public void DeviceWidthIsTheScreensWhenTheHostGivesOne()
    {
        var features = MediaFeatures.Default with { Width = 980, DeviceWidth = 400 };
        Assert.True(MediaQueryList.Parse("(max-device-width: 400px) and (min-width: 980px)").Matches(features));
        Assert.True(MediaQueryList.Parse("(device-width: 980px)").Matches(features with { DeviceWidth = null }));
    }

    [Fact]
    public void ScriptingCanBeTurnedOffForAParsedDocument()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body>", new RecursiveAI.OneHtml.ParseOptions { ScriptingEnabled = true });
        MutableNode noscript = document.CreateElement("noscript");
        noscript.SetInnerHtml("<div></div>");
        Assert.Equal(0, Elements(noscript));
        document.ScriptingEnabled = false;
        noscript.SetInnerHtml("<div></div>");
        Assert.Equal(1, Elements(noscript));
    }

    private static int Elements(MutableNode node)
    {
        int count = 0;
        foreach (MutableNode child in node.Children)
        {
            count += child.Kind == NodeKind.Element ? 1 : 0;
        }

        return count;
    }
}
