using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Collapsed table borders are painted together, after the table's blocks. A change in such a table, or content added and removed beside it, is
// patched into the list and leaves what a full paint leaves.
public sealed class PatchCollapsedTableTests
{
    private const int W = 400, H = 300;

    private const string Style = "<style>body{margin:8px;font-size:10px}p{margin:4px 0}table{border-collapse:collapse}td{border:1px solid #444;padding:2px}"
        + "figure{display:table;border-collapse:collapse;border:1px solid #c8ccd1;border-bottom:0;margin:4px}figure a{display:block}</style>";

    private const string Figure = "<figure><a><span id=pic style='display:block;width:60px;height:20px;background:red'></span></a></figure>";

    private const string Table = "<table><tr><td id=a>one</td><td id=b>two</td></tr><tr><td><div id=in style='border:2px solid blue'>in</div></td><td>four</td></tr></table>";

    // Most of it stands to the side, where no change moves it, so that what a change touches is a small part of the page.
    private static readonly string Side = "<div style='position:absolute;left:250px;top:0;width:100px'>" + string.Concat(Enumerable.Repeat("<p>more</p>", 40)) + "</div>";

    private const string Other = "<p id=other style='background:#eee'>other</p>";

    private static void Run(string body, bool patched, params System.Action<MutableDocument>[] changes) => Run(null, body, patched, changes);

    private static void Run(System.Action<Layout.FragmentTree>? prepare, string body, bool patched, System.Action<MutableDocument>[] changes)
    {
        var fonts = FontProviders.CreateDefault();
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html>" + Style + body);
        var page = InteractivePage.Create(md, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, Scrollbars = Layout.ScrollbarMode.Hidden }, null);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(painter, list, in options);
        prepare?.Invoke(page.Page.Fragments);
        for (int step = 0; step < changes.Length; step++)
        {
            int before = painter.PatchedPaints + painter.UnitRepaints;
            changes[step](md);
            page.Repaint(painter, list, in options);

            var full = new RetainedDisplayList();
            new Painter().Paint(page.Page.Fragments, full, in options);
            var damage = new DamageRegion();
            DisplayList.ComputeDamage(full.Current, list.Current, damage);
            Assert.True(damage.Count == 0, $"step {step}: the list differs from a painted one");
            Assert.True(DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions()).Pixels.AsSpan()
                .SequenceEqual(DisplayListRasterizer.Render(full.Current, W, H, new RasterOptions()).Pixels), $"step {step}: the pixels differ");
            Assert.True((painter.PatchedPaints + painter.UnitRepaints > before) == patched, $"step {step}: patched is {!patched}, decline {painter.LastPatchDecline}");
        }
    }

    private static System.Action<MutableDocument> Set(string selector, string style) => md => md.Root.QuerySelector(selector).SetAttribute("style", style);

    [Fact]
    public void APictureResizedInATableFigureIsPatched() => Run(Side + "<p>first</p>" + Figure + Other, true,
        Set("#pic", "display:block;width:60px;height:45px;background:red"), Set("#pic", "display:block;width:90px;height:10px;background:red"));

    [Fact]
    public void ChangesInATableWithCollapsedBordersArePatched() => Run(Side + "<p>first</p>" + Table + Other, true,
        Set("#a", "color:#800"), Set("#b", "background:#ffc"), Set("#in", "border:2px solid green"), Set("#a", "border-color:red"),
        Set("#a", "height:30px;border-color:red"), Set("#other", "color:#080"));

    [Theory]
    [InlineData(Figure)]
    [InlineData(Table)]
    public void ContentAddedAfterAndBeforeACollapsedTableIsPatched(string table) => Run(Side + "<p style='background:#eee'>before</p>" + table + Other, true,
        md => Add(md, "body", null, "background:#eee;border:1px solid black"),
        md => Add(md, "body", "table,figure", "width:50px;background:yellow"),
        md => md.Root.QuerySelector(".added").Remove(),
        md => Add(md, "body", "table,figure", "height:0;border-top:3px solid green"));

    [Theory]
    [InlineData(Figure)]
    [InlineData(Table)]
    public void ABlockPutRightAfterACollapsedTableStandsOverItsBorders(string table) => Run(Side + "<p style='background:#eee'>before</p>" + table + Other, true,
        md => Add(md, "body", "#other", "margin-top:-12px;height:12px;background:rgba(0,200,0,0.5)"));

    [Fact]
    public void ABorderThatAppearsInATableWithNoneIsPaintedInFull() => Run(Side + "<table><tr><td id=a style='border:0'>one</td></tr></table>" + Other, false,
        Set("#a", "border:3px solid red"));

    // Layout of part of a tree leaves the border entries of the fragments it gave up: content added beside the table is patched all the same.
    [Fact]
    public void ABorderEntryOfAFragmentGivenUpDoesNotKeepAChangeFromBeingPatched() => Run(
        tree =>
        {
            int bordered = Enumerable.Range(0, tree.Count).First(i => tree.TryGetTableBorders(i, out _));
            Assert.True(tree.TryGetTableBorders(bordered, out Layout.TableBorderPaint paint));
            // What a slot that was given up leaves.
            tree.SetTableBorders(tree.Count, in paint);
        },
        Side + "<p style='background:#eee'>before</p>" + Table + Other, true, [md => Add(md, "body", "table", "width:50px;background:yellow")]);

    private static void Add(MutableDocument md, string parent, string? before, string style)
    {
        MutableNode added = md.CreateElement("div");
        added.SetAttribute("style", style);
        added.SetAttribute("class", "added");
        if (!style.StartsWith("height:0", System.StringComparison.Ordinal))
        {
            added.AppendChild(md.CreateTextNode("added"));
        }

        MutableNode into = md.Root.QuerySelector(parent);
        if (before is null)
        {
            into.AppendChild(added);
        }
        else
        {
            into.InsertBefore(added, md.Root.QuerySelector(before));
        }
    }
}
