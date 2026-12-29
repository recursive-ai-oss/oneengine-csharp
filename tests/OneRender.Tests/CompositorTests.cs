using System.Linq;
using System.Numerics;
using System.Text;
using OneRender.Image;
using OneRender.Painting;
using RecursiveAI.OneEngine.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// What the compositor draws from a commit, also after it scrolls by itself, is what a full render of the page's list at the same
/// scroll positions gives; a commit copies only the chunks that changed.
/// </summary>
[Collection("ContainedLayoutSwitch")]
public class CompositorTests
{
    private const int W = 600, H = 400;

    private static string Rows(int n, string prefix = "Row")
    {
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            sb.Append("<div id=").Append(prefix).Append(i).Append(" style='height:24px;padding:0 6px;border-bottom:1px solid #ddd'>").Append(prefix).Append(' ').Append(i).Append(" of the list</div>");
        }

        return sb.ToString();
    }

    public static TheoryData<string, string> Pages() => new()
    {
        { "document", Rows(200) },
        { "fixed-and-sticky", "<div style='position:fixed;left:0;top:0;right:0;height:30px;background:rgba(255,200,0,.8)'>fixed</div>" + Rows(5) + "<div><div style='position:sticky;top:30px;height:26px;background:#cde'>sticky</div>" + Rows(30, "A") + "</div>" + Rows(100) },
        { "scroller", "<div style='height:40px;background:#eee'>head</div><div style='height:200px;width:400px;overflow:auto;border:1px solid #999'>" + Rows(100, "A") + "</div>" + Rows(100) },
        { "rounded-scroller", "<div style='height:200px;width:400px;overflow:auto;border-radius:30px;background:#def'>" + Rows(100, "A") + "</div>" + Rows(100) },
        { "groups", "<div style='opacity:.6'><div style='height:150px;overflow:auto'>" + Rows(50, "A") + "</div></div><div style='filter:blur(1px);height:40px'>blurred</div><div style='transform:rotate(2deg);width:300px;height:120px;overflow:auto'>" + Rows(20, "B") + "</div>" + Rows(80) },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void ScrolledByTheCompositorItDrawsWhatTheListDoes(string name, string body)
    {
        foreach (float dpr in new[] { 1f, 2f })
        {
            var (page, painter, list, options) = ScrollCostTests.Open(ScrollCostTests.Doc(body, ""));
            var committer = new FrameCommitter();
            var ro = new RasterOptions { DevicePixelRatio = dpr };
            using var compositor = new Compositor(ro);
            compositor.Submit(committer.Commit(painter, list, new Vector2(W, H)));
            compositor.Draw();
            Same(list, compositor, dpr, name + " first");

            var rng = new Random(3);
            int scrolled = 0, compared = 0;
            for (int step = 0; step < 24; step++)
            {
                var at = step % 2 == 0 ? new Vector2(100, 100) : new Vector2(550, 350);
                var by = new Vector2(0, step % 7 == 6 ? -rng.Next(1, 90) : rng.Next(1, 60));
                scrolled += compositor.ScrollBy(at, by) ? 1 : 0;
                compositor.Draw();
                byte[] drawn = [.. compositor.Surface!.Pixels];

                // The page catches up, and its own list is what the compositor should have drawn.
                bool covered = true;
                committer.SyncScroll(compositor, (box, to) =>
                {
                    if (box.IsNull)
                    {
                        options.Scroll!.SetViewportOffset(to.X, to.Y);
                    }
                    else
                    {
                        options.Scroll!.SetOffset(box, to.X, to.Y);
                    }
                });
                // Past what the last paint covered, the compositor has nothing to show until the page commits again.
                covered = painter.ScrollCovers(options.Scroll!);
                compared += covered ? 1 : 0;
                if (painter.PatchScroll(list) < 0)
                {
                    page.Repaint(painter, list, in options);
                }

                if (covered)
                {
                    Equal(list, drawn, dpr, $"{name} x{dpr} step {step}", name == "groups" ? 1 : 0);
                }

                compositor.Submit(committer.Commit(painter, list, new Vector2(W, H)));
                compositor.Draw();
                Same(list, compositor, dpr, $"{name} x{dpr} step {step} committed");
            }

            if (name is "scroller" or "rounded-scroller")
            {
                Assert.True(compositor.TryGetScroll(InnerScroller(committer, painter, list), out Vector2 inner) && inner.Y > 0, name + ": the inner scroller never moved");
            }

            Assert.True(scrolled > 12, name);
            Assert.True(compared > 12, $"{name}: compared {compared}");
        }
    }

    [Fact]
    public void ACommitCopiesOnlyWhatChangedAndAScrollCopiesNothing()
    {
        var (page, painter, list, options) = ScrollCostTests.Open(ScrollCostTests.Doc(Rows(200), ""));
        var committer = new FrameCommitter();
        FrameCommit first = committer.Commit(painter, list, new Vector2(W, H));
        options.Scroll!.SetViewportOffset(0, 100);
        Assert.True(painter.PatchScroll(list) >= 0);
        FrameCommit scrolled = committer.Commit(painter, list, new Vector2(W, H));
        Assert.Empty(scrolled.Damage);
        Assert.Equal(Chunks(first), Chunks(scrolled));
        Assert.True(first.Layers.Zip(scrolled.Layers).All(p => ReferenceEquals(p.First, p.Second)));
        Assert.True(scrolled.Scrollers.Single().Version > first.Scrollers.Single().Version);

        Assert.True(page.HandlePointer(new() { Action = Interaction.PointerAction.Move, X = 1, Y = 1, Time = 1 }) != Interaction.InputOutcome.Scrolled);
        var doc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse(ScrollCostTests.Doc(Rows(200), ""));
        var fonts = FontProviders.CreateDefault();
        var edited = Interaction.InteractivePage.Create(doc, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var repainter = new Painter();
        var kept = new RetainedDisplayList();
        var paint = new PaintOptions(W, H) { Fonts = fonts, Scroll = edited.Page.Scroll, Images = new ImageStore(_ => null) };
        edited.Repaint(repainter, kept, in paint);
        var other = new FrameCommitter();
        FrameCommit before = other.Commit(repainter, kept, new Vector2(W, H));
        doc.GetElementById("Row3").SetAttribute("style", "height:24px;padding:0 6px;border-bottom:1px solid #ddd;background:#f00");
        edited.Repaint(repainter, kept, in paint);
        FrameCommit after = other.Commit(repainter, kept, new Vector2(W, H));
        int fresh = Chunks(after).Except(Chunks(before)).Count();
        Assert.True(fresh is >= 1 and <= 3, $"{fresh} of {Chunks(after).Count}: " + string.Join("; ", Chunks(after).Except(Chunks(before)).Select(c => $"{c.Bounds} n={c.Content.Count}")) + " || was " + string.Join("; ", Chunks(before).Except(Chunks(after)).Select(c => $"{c.Bounds} n={c.Content.Count}")));
        Assert.True(Chunks(after).Count > 8);
        Assert.NotEmpty(after.Damage);
    }

    [Fact]
    public void OnItsOwnThreadItScrollsWhileThePageDoesNothing()
    {
        var (_, painter, list, _) = ScrollCostTests.Open(ScrollCostTests.Doc(Rows(200), ""));
        using var shown = new System.Threading.SemaphoreSlim(0);
        byte[] last = [];
        using var compositor = new Compositor(null, (surface, _) =>
        {
            last = [.. surface.Pixels];
            shown.Release();
        });
        compositor.Submit(new FrameCommitter().Commit(painter, list, new Vector2(W, H)));
        Assert.True(shown.Wait(30_000, TestContext.Current.CancellationToken));
        byte[] top = last;
        Assert.True(compositor.ScrollBy(new Vector2(100, 100), new Vector2(0, 48)));
        Assert.True(shown.Wait(30_000, TestContext.Current.CancellationToken));
        Assert.True(compositor.TryGetScroll(0, out Vector2 at));
        Assert.Equal(48, at.Y);
        // Left of the scroll bar, what was 48 rows down is now at the top.
        for (int y = 0; y < 300; y++)
        {
            Assert.True(top.AsSpan((y + 48) * W * 4, 500 * 4).SequenceEqual(last.AsSpan(y * W * 4, 500 * 4)), $"row {y}");
        }
    }

    [Fact]
    public void TheUserDoesNotScrollWhatOverflowHiddenClips()
    {
        var (_, painter, list, options) = ScrollCostTests.Open(ScrollCostTests.Doc(
            "<div id=s style='height:200px;overflow:hidden'>" + Rows(50, "A") + "</div>" + Rows(100), ""));
        using var compositor = new Compositor();
        var committer = new FrameCommitter();
        compositor.Submit(committer.Commit(painter, list, new Vector2(W, H)));
        Assert.True(compositor.ScrollBy(new Vector2(100, 100), new Vector2(0, 40)));
        committer.SyncScroll(compositor, (box, to) =>
        {
            // The wheel over the clipped box went to the page.
            Assert.True(box.IsNull);
            Assert.Equal(40, to.Y);
        });
    }

    [Fact]
    public void WhatAnOuterClipCutsOffAScrollerTakesNoInput()
    {
        using Compositor compositor = Committed("<div style='height:50px;overflow:hidden'><div style='height:200px;overflow:auto'>" + Rows(40, "A") + "</div></div>" + Rows(100));
        Assert.True(compositor.ScrollBy(new Vector2(50, 120), new Vector2(0, 30)));
        Assert.True(compositor.TryGetScroll(0, out Vector2 viewport));
        Assert.Equal(30, viewport.Y);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("overscroll-behavior:contain", false)]
    [InlineData("overscroll-behavior:none", false)]
    [InlineData("overscroll-behavior-x:contain", true)]
    public void AScrollAtTheEndOfAScrollerGoesOnUnlessTheScrollerKeepsIt(string style, bool goesOn)
    {
        using Compositor compositor = Committed("<div style='height:100px;overflow:auto;" + style + "'>" + Rows(10, "A") + "</div>" + Rows(100));
        var at = new Vector2(50, 50);
        Assert.True(compositor.ScrollBy(at, new Vector2(0, 1000)));
        Assert.Equal(goesOn, compositor.ScrollBy(at, new Vector2(0, 40)));
        Assert.True(compositor.TryGetScroll(0, out Vector2 viewport));
        Assert.Equal(goesOn ? 40 : 0, viewport.Y);
    }

    [Theory]
    [InlineData("<div style='height:100px;overflow:auto;scroll-snap-type:y mandatory'>")]
    [InlineData("<style>html{scroll-snap-type:y proximity}</style><div>")]
    public void AScrollThatSnapsIsThePages(string open)
    {
        using Compositor compositor = Committed(open + Rows(10, "A") + "</div>" + Rows(100));
        Assert.False(compositor.ScrollBy(new Vector2(50, 50), new Vector2(0, 40)));
    }

    [Fact]
    public void AScrollBarsDragPutsAScrollerWithinItsRange()
    {
        using Compositor compositor = Committed(Rows(100));
        Assert.True(compositor.ScrollTo(0, new Vector2(0, 1e6f)));
        Assert.True(compositor.TryGetScroll(0, out Vector2 end));
        Assert.InRange(end.Y, 1000, 3000);
        Assert.False(compositor.ScrollTo(0, end));
        Assert.False(compositor.ScrollTo(12345, Vector2.Zero));
    }

    private static long InnerScroller(FrameCommitter committer, Painter painter, RetainedDisplayList list) =>
        committer.Commit(painter, list, new Vector2(W, H)).Scrollers.First(f => f.Key != 0).Key;

    private static Compositor Committed(string body)
    {
        var (_, painter, list, _) = ScrollCostTests.Open(ScrollCostTests.Doc(body, ""));
        var compositor = new Compositor();
        compositor.Submit(new FrameCommitter().Commit(painter, list, new Vector2(W, H)));
        return compositor;
    }

    private static List<DisplayChunk> Chunks(FrameCommit commit) => [.. commit.Layers.SelectMany(l => l.Chunks)];

    // The edge of something turned can round one level apart when only a region around it is drawn.
    private static void Same(RetainedDisplayList list, Compositor compositor, float dpr, string where) =>
        Equal(list, compositor.Surface!.Pixels, dpr, where, where.StartsWith("groups", StringComparison.Ordinal) ? 1 : 0);

    private static void Equal(RetainedDisplayList list, byte[] drawn, float dpr, string where, int slack = 0)
    {
        byte[] full = DisplayListRasterizer.Render(list.Current, (int)(W * dpr), (int)(H * dpr), new RasterOptions { DevicePixelRatio = dpr }).Pixels;
        int wrong = 0, first = -1;
        for (int i = 0; i < full.Length; i++)
        {
            if (Math.Abs(full[i] - drawn[i]) > slack)
            {
                wrong++;
                first = first < 0 ? i / 4 : first;
            }
        }

        Assert.True(wrong == 0, $"{where}: {wrong} bytes differ, first at ({first % (int)(W * dpr)}, {first / (int)(W * dpr)})");
    }
}
