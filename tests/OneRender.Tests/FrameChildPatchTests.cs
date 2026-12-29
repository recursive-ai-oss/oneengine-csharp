using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A change in the document a frame shows patches the frame's own items: the list is what a paint from scratch gives, and the damage
/// covers what changed.
/// </summary>
public class FrameChildPatchTests
{
    private const int W = 400, H = 300;

    private sealed class Host : IFrameHost
    {
        public InteractivePage? Frame;

        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            page = Frame!;
            page.Resize(width, height);
            return true;
        }
    }

    private const string Inner = "<!DOCTYPE html><style>body{margin:0;font:12px Liberation Sans}li{height:14px}li.done{text-decoration:line-through;color:#888}"
        + "li.sel{background:#fc0}#s{height:60px;overflow:auto}input{width:120px;height:14px}</style>"
        + "<input id=i><ul id=l><li>one<li>two</ul><div id=s><p>a<p>b<p>c<p>d<p>e</div><svg width=20 height=10><image href=a width=10 height=10 /></svg><img src=a width=10 height=10><p id=t>end</p>";

    private static byte[] Png(int w, int h, int tint)
    {
        byte[] pixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            pixels[i * 4] = (byte)(tint * 53);
            pixels[(i * 4) + 1] = (byte)(tint * 97);
            pixels[(i * 4) + 2] = (byte)((i % w) * 255 / w);
            pixels[(i * 4) + 3] = 255;
        }

        return new RgbaImage(w, h, pixels).ToPng();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomChangesInAFrameEqualAPaintFromScratch(int seed)
    {
        var fonts = FontProviders.CreateDefault();
        var images = new ImageStore(a => a == "a" ? Png(4, 4, 1) : null);
        var host = new Host();
        var options = new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, FrameHost = host, Images = images, Replaced = images };
        InteractivePage child = InteractivePage.Create(MutableDocument.Parse(Inner), options);
        host.Frame = child;
        InteractivePage page = InteractivePage.Create(
            MutableDocument.Parse("<style>body{margin:0}iframe{display:block;border:0;width:300px;height:220px;margin:10px}</style><div>above</div><iframe id=f></iframe><div>below</div>"),
            options);
        Node frame = page.Page.Document.GetElementById("f");
        var painter = new Painter();
        var retained = new RetainedDisplayList();
        var paint = new PaintOptions(W, H) { Images = images, Fonts = fonts };
        page.Repaint(painter, retained, in paint);

        var rng = new Random(seed);
        for (int step = 0; step < 150; step++)
        {
            var before = new RetainedDisplayList();
            Fresh(page, before, in paint);
            retained.ClearDamage();
            int what = rng.Next(7);
            MutableDocument doc = child.MutableDocument!;
            Node list = child.Page.Document.GetElementById("l");
            var items = new List<Node>();
            for (Node c = list.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.IsElement)
                {
                    items.Add(c);
                }
            }

            if (what == 0 && items.Count < 12)
            {
                MutableNode added = doc.CreateElement("li");
                added.SetTextContent("item " + step);
                child.MutableNodeOf(list).AppendChild(added);
            }
            else if (what == 1 && items.Count > 0)
            {
                child.MutableNodeOf(items[rng.Next(items.Count)]).Remove();
            }
            else if (what == 2 && items.Count > 0)
            {
                child.MutableNodeOf(items[rng.Next(items.Count)]).SetAttribute("class", rng.Next(3) switch { 0 => "done", 1 => "sel", _ => "" });
            }
            else if (what == 3)
            {
                child.MutableNodeOf(child.Page.Document.GetElementById("t")).SetTextContent("step " + step);
            }
            else if (what == 4)
            {
                child.HandleWheel(new WheelInput { X = 30, Y = 100, DeltaY = rng.Next(-30, 40), Time = step });
            }
            else if (what == 5)
            {
                child.HandlePointer(new PointerInput { Action = PointerAction.Move, X = rng.Next(280), Y = rng.Next(200), Time = step });
            }

            child.Flush();
            page.InvalidateFrame(frame);
            painter.PatchScroll(retained);
            page.Repaint(painter, retained, in paint);
            Check(page, before.Current, retained, in paint, $"step {step} change {what}");
        }

        Assert.True(child.FramePatches > 25, $"the frame's list was patched {child.FramePatches} times");
    }

    private static void Fresh(InteractivePage p, RetainedDisplayList list, in PaintOptions options)
    {
        p.Flush();
        PaintOptions framed = options with { Frames = p.Page.NestedFrames, Form = p.Page.Form, Scroll = p.Page.Scroll };
        new Painter { PaintsFramesAfresh = true }.Paint(p.Page.Fragments, list, in framed);
    }

    private static void Check(InteractivePage p, DisplayList before, RetainedDisplayList retained, in PaintOptions options, string where)
    {
        var fresh = new RetainedDisplayList();
        Fresh(p, fresh, in options);
        DisplayList a = retained.Current, b = fresh.Current;
        Assert.True(a.Count == b.Count, $"{where}: {a.Count} items, {b.Count} in a paint from scratch");
        for (int k = 0; k < a.Count; k++)
        {
            Assert.True(a[k].Kind == b[k].Kind && a[k].Id == b[k].Id && a[k].ContentHash == b[k].ContentHash && a[k].ContextHash == b[k].ContextHash && a[k].RootBounds == b[k].RootBounds,
                $"{where}: item {k} {a[k].Kind} {a[k].RootBounds} vs {b[k].Kind} {b[k].RootBounds}");
        }

        var had = new HashSet<(ItemKind, ulong, ulong, RectF)>();
        for (int k = 0; k < before.Count; k++)
        {
            had.Add((before[k].Kind, before[k].ContentHash, before[k].ContextHash, before[k].RootBounds));
        }

        for (int k = 0; k < a.Count; k++)
        {
            RectF r = a[k].RootBounds;
            float x = r.X + (r.Width / 2), y = r.Y + (r.Height / 2);
            // Only what the frame clips to is on screen.
            if (r.Width <= 0 || r.Height <= 0 || x < 11 || x > 309 || y < 30 || y > 230 || had.Contains((a[k].Kind, a[k].ContentHash, a[k].ContextHash, r)))
            {
                continue;
            }

            bool covered = false;
            for (int j = 0; j < retained.Damage.Count; j++)
            {
                RectF d = retained.Damage[j];
                covered |= x >= d.X && x <= d.X + d.Width && y >= d.Y && y <= d.Y + d.Height;
            }

            Assert.True(covered, $"{where}: changed item {k} {a[k].Kind} {r} is not damaged");
        }
    }
}
