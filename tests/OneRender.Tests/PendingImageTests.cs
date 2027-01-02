using System;
using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Text;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

// An image or SVG file the host is still loading: what paints meanwhile, and that its arrival or failure leaves the page as a new one.
public class PendingImageTests
{
    private const int W = 160, H = 90;

    private const string Head = "<style>body{margin:0;background:yellow}#t{width:120px;height:60px;margin:10px;background-color:green}</style>";

    private const string Defs = "<svg xmlns='http://www.w3.org/2000/svg'><clipPath id='c'><circle cx='50' cy='30' r='25'/></clipPath>"
        + "<mask id='m' maskContentUnits='userSpaceOnUse'><rect width='60' height='60' fill='white'/></mask></svg>";

    private enum State { Pending, Loaded, Failed }

    // A host whose files are all in one state, which the test moves.
    private sealed class Host : IImageSource, IImageResolver, IResourceResolver
    {
        private static readonly byte[] Blue = new RgbaImage(20, 20, Enumerable.Range(0, 400).SelectMany(_ => new byte[] { 0, 0, 255, 255 }).ToArray()).ToPng();

        private readonly ImageStore _store = new(a => a.EndsWith(".png", StringComparison.Ordinal) ? Blue : null);

        public State State;
        public readonly HashSet<string> Asked = [];

        public bool TryGetImage(string address, out ImageInfo image) => TryGetImage(address, false, out image);

        public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image)
        {
            Asked.Add(address);
            image = default;
            return State == State.Loaded && _store.TryGetImage(address, storedOrientation, out image);
        }

        public bool IsImagePending(string address) => State == State.Pending;

        public bool TryGetSvg(string address, out string? svg)
        {
            svg = State == State.Loaded ? Defs : null;
            return svg is not null;
        }

        public bool IsSvgPending(string address) => State == State.Pending;

        public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
        {
            width = height = 20;
            return State == State.Loaded;
        }

        public RgbaImage? Resolve(ImageHandle handle) => _store.Resolve(handle);
    }

    private sealed class Surface
    {
        public readonly Host Host = new();
        public readonly InteractivePage Page;
        public readonly Painter Painter = new();
        private readonly RetainedDisplayList _list = new();
        private PaintOptions _options;

        public Surface(string html, State state)
        {
            Host.State = state;
            var fonts = FontProviders.CreateDefault();
            Page = InteractivePage.Create(html, new HtmlPageOptions(fonts) { Images = Host, Replaced = Host, ViewportWidth = W, ViewportHeight = H, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
            _options = new PaintOptions(W, H) { Fonts = fonts, Images = Host, Scroll = Page.Page.Scroll };
            Page.Repaint(Painter, _list, in _options);
        }

        public byte[] Paint()
        {
            _options = _options with { Scroll = Page.Page.Scroll };
            Page.Repaint(Painter, _list, in _options);
            return DisplayListRasterizer.Render(_list.Current, W, H, new RasterOptions { Images = Host }).Pixels;
        }

        public long Repaint()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Page.Repaint(Painter, _list, in _options);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        public void Arrive(State state)
        {
            Host.State = state;
            Page.ImageAvailable(TestContext.Current.CancellationToken);
        }

        public int Missing => Painter.Diagnostics.Items.Count(d => d.Kind == DiagnosticKind.MissingResource);
    }

    private static byte[] Fresh(string html, State state) => new Surface(html, state).Paint();

    private static string Styled(string css, string body = "<div id=t></div>") => Head + "<style>#t{" + css + "}</style>" + body;

    private static readonly string Hidden = Head;

    // Each of these leaves nothing of the element while it waits.
    public static TheoryData<string> Hiding =>
    [
        "mask-image:url(a.png)",
        "mask-image:linear-gradient(black,black),url(a.png)",
        "mask-image:linear-gradient(black,black),url(a.png);mask-composite:subtract;mask-repeat:no-repeat",
        "mask-image:url(a.png),linear-gradient(black,black);mask-composite:intersect",
        "mask-image:url(defs.svg#m)",
        "mask-image:linear-gradient(black,black),url(defs.svg#m)",
        "mask-image:linear-gradient(black,black),url(a.png);backdrop-filter:invert(1);background-color:rgba(255,255,255,0.5)",
        "clip-path:url(defs.svg#c)",
    ];

    [Theory]
    [MemberData(nameof(Hiding))]
    public void APendingMaskOrClipHidesTheElementUntilItArrives(string css)
    {
        string html = Styled(css);
        var page = new Surface(html, State.Pending);
        Assert.Equal(Fresh(Hidden, State.Loaded), page.Paint());
        Assert.Equal(0, page.Missing);

        // A report that changes nothing leaves it hidden.
        page.Arrive(State.Pending);
        Assert.Equal(Fresh(Hidden, State.Loaded), page.Paint());

        page.Arrive(State.Loaded);
        byte[] loaded = Fresh(html, State.Loaded);
        Assert.NotEqual(Fresh(Hidden, State.Loaded), loaded);
        Assert.Equal(loaded, page.Paint());
    }

    [Theory]
    [MemberData(nameof(Hiding))]
    public void APendingFileThatFailsPaintsAsAFailedOne(string css)
    {
        string html = Styled(css);
        var page = new Surface(html, State.Pending);
        page.Arrive(State.Failed);
        Assert.Equal(Fresh(html, State.Failed), page.Paint());
    }

    [Fact]
    public void AFailedClipPathFileClipsNothingAndAFailedMaskLayerIsTransparent()
    {
        Assert.Equal(Fresh(Styled(string.Empty), State.Loaded), Fresh(Styled("clip-path:url(defs.svg#c)"), State.Failed));
        Assert.Equal(Fresh(Hidden, State.Loaded), Fresh(Styled("mask-image:url(a.png)"), State.Failed));
        Assert.Equal(Fresh(Styled(string.Empty), State.Loaded), Fresh(Styled("mask-image:linear-gradient(black,black),url(a.png)"), State.Failed));
    }

    public static TheoryData<string, string> Pictures => new()
    {
        { "background-image:url(a.png)", "<div id=t></div>" },
        { "border:10px solid red;border-image:url(a.png) 5", "<div id=t></div>" },
        { "display:list-item;list-style-position:inside;list-style-image:url(a.png)", "<div id=t></div>" },
        { "content:url(a.png)", "<div id=t></div>" },
        { string.Empty, "<style>#t::before{content:'A' url(a.png) 'B'}</style><div id=t></div>" },
    };

    [Theory]
    [MemberData(nameof(Pictures))]
    public void APendingPicturePaintsAsAMissingOneWithoutADiagnostic(string css, string body)
    {
        string html = Styled(css, body);
        var page = new Surface(html, State.Pending);
        Assert.Equal(Fresh(html, State.Failed), page.Paint());
        Assert.Equal(0, page.Missing);

        page.Arrive(State.Loaded);
        Assert.Equal(Fresh(html, State.Loaded), page.Paint());

        var failed = new Surface(html, State.Pending);
        failed.Arrive(State.Failed);
        Assert.Equal(Fresh(html, State.Failed), failed.Paint());
    }

    [Fact]
    public void EveryMaskLayerIsAskedForWhileOnePends()
    {
        var page = new Surface(Styled("mask-image:url(a.png),url(b.png)"), State.Pending);
        Assert.Contains("a.png", page.Host.Asked);
        Assert.Contains("b.png", page.Host.Asked);
    }

    [Fact]
    public void ABaseAddressReachesThePendingQuestionsResolved()
    {
        string html = "<base href='https://example.test/d/'>" + Styled("mask-image:url(a.png)");
        var page = new Surface(html, State.Pending);
        Assert.Equal(Fresh(Hidden, State.Loaded), page.Paint());
        page.Arrive(State.Loaded);
        Assert.Equal(Fresh(html, State.Loaded), page.Paint());
    }

    [Theory]
    [InlineData("mask-image:url(a.png)")]
    [InlineData("clip-path:url(defs.svg#c)")]
    [InlineData("background-image:url(a.png)")]
    public void FramesWithSomethingPendingAllocateNothing(string css)
    {
        var page = new Surface(Styled(css), State.Pending);
        long least = long.MaxValue;
        for (int i = 0; i < 40; i++)
        {
            least = Math.Min(least, page.Repaint());
        }

        Assert.Equal(0, least);
    }
}
