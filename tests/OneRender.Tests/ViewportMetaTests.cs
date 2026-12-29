using System;
using System.Linq;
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

    [Theory]
    [InlineData("width=1", 40)]
    [InlineData("width=0.0001", 40)]
    [InlineData("width=device-width, initial-scale=10, width=1", 40)]
    [InlineData("initial-scale=0.1", 4000)]
    public void AHostileElementStaysWithinWhatAPageAccepts(string content, double width)
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><meta name=viewport content=\"" + content + "\"><p>x</p>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 800 });
        page.MetaViewportDevice = new DeviceViewport(400, 800, 50);
        page.Flush();
        Assert.Equal(width, page.ViewportWidth);
        Assert.InRange(page.DevicePixelRatio, double.Epsilon, InteractivePage.MaxDevicePixelRatio);
        document.Root.GetElementsByTagName("p")[0].SetAttribute("id", "again");
        page.Flush();
        Assert.Equal(width, page.ViewportWidth);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(400, 800, 0)]
    [InlineData(double.PositiveInfinity, 800, 1)]
    [InlineData(400, double.NaN, 1)]
    [InlineData(-1, -1, -1)]
    public void ADeviceThatIsNotOneIsLeftAlone(double width, double height, double ratio)
    {
        DeviceViewport device = new(width, height, ratio);
        Assert.Equal(device, ViewportMeta.Resolve(device, "initial-scale=0.1"));
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><meta name=viewport content=width=345>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 800 });
        page.MetaViewportDevice = device;
        page.Flush();
        Assert.Equal(400, page.ViewportWidth);
    }

    [Theory]
    [InlineData(1e9, 1e9)]
    [InlineData(1e-9, 1e-9)]
    [InlineData(1, 1e300)]
    [InlineData(1e300, 1)]
    public void AnExtremeDeviceStaysWithinWhatAPageAccepts(double width, double height)
    {
        foreach (string content in new[] { "", "initial-scale=0.1", "width=device-width", "width=device-height", "width=1" })
        {
            DeviceViewport layout = ViewportMeta.Resolve(new DeviceViewport(width, height, 100), content);
            Assert.InRange(layout.Width, 1, InteractivePage.MaxViewportSize);
            Assert.InRange(layout.Height, 1, InteractivePage.MaxViewportSize);
            Assert.InRange(layout.DevicePixelRatio, double.Epsilon, InteractivePage.MaxDevicePixelRatio);
        }
    }

    [Theory]
    [InlineData("viewport")]
    [InlineData("description")]
    public void TenThousandMetaElementsRewrittenByScriptTakeLittleTime(string name)
    {
        const int Count = 10_000;
        string meta = "<meta name=" + name + " content=width=500>";
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><head><meta name=viewport content=width=345>" + string.Concat(Enumerable.Repeat(meta, Count)));
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 800 });
        page.MetaViewportDevice = new DeviceViewport(400, 800, 1);
        double expected = name == "viewport" ? 500 : 345;
        Assert.Equal(expected, page.ViewportWidth);

        LiveElementCollection metas = document.Root.GetElementsByTagName("meta");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < metas.Count; i++)
        {
            metas[i].SetAttribute("content", "width=600");
            if (i % 1000 == 999)
            {
                page.Flush();
            }
        }

        page.Flush();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "took " + clock.Elapsed);
        Assert.Equal(600, page.ViewportWidth);
    }

    [Fact]
    public void TheWinnerFollowsElementsThatChangeMoveAndLeave()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><head><meta name=viewport content=width=500><meta id=b><div id=d></div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 800 });
        page.MetaViewportDevice = new DeviceViewport(400, 800, 1);
        MutableNode second = document.GetElementById("b");
        second.SetAttribute("name", "viewport");
        Assert.Equal(500, Width(page));
        second.SetAttribute("content", "width=600");
        Assert.Equal(600, Width(page));
        second.RemoveAttribute("name");
        Assert.Equal(500, Width(page));
        second.SetAttribute("name", "viewport");
        MutableNode body = document.Root.GetElementsByTagName("body")[0];
        document.GetElementById("d").SetInnerHtml("<span><meta name=viewport content=width=700></span>");
        Assert.Equal(700, Width(page));
        body.ReplaceChildren([]);
        document.Root.GetElementsByTagName("head")[0].ReplaceChildren([]);
        Assert.Equal(980, Width(page));
    }

    private static double Width(InteractivePage page)
    {
        page.Flush();
        return page.ViewportWidth;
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
