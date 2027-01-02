using System;
using OneFont;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tests.Support;
using OneRender.Text;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>shape-outside on floats (CSS Shapes 1 §3, §5, §6): the line beside a float starts at the edge of the float's shape, not of its margin box.</summary>
public class ShapeOutsideTests
{
    private sealed class NoFonts : IFontProvider
    {
        public FontCatalog Catalog => throw new NotSupportedException();

        public ResolvedFontList Resolve(in ComputedValues style) => throw new NotSupportedException();

        public ShapedText Shape(ReadOnlySpan<char> text, in ComputedValues style, bool rightToLeft = false) => throw new NotSupportedException();

        public FontMetricsInfo GetMetrics(in ComputedValues style) => throw new NotSupportedException();
    }

    // A 10 by 10 grid whose columns from `from` on are opaque (alpha 255), for url() shapes.
    private sealed class Mask(int from, byte value = 255) : IResourceResolver
    {
        public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
        {
            width = height = 10;
            return true;
        }

        public bool TryGetImageAlpha(ReadOnlySpan<char> address, out int width, out int height, out ReadOnlyMemory<byte> alpha)
        {
            width = height = 10;
            var a = new byte[100];
            for (int y = 0; y < 10; y++)
            {
                for (int x = from; x < 10; x++)
                {
                    a[(y * 10) + x] = value;
                }
            }

            alpha = a;
            return true;
        }
    }

    // The x of the first line of #t, with a 100 by 100 left float whose style is `floatStyle`, text lines 20 px high.
    private static double LineStart(string floatStyle, string css = "", IResourceResolver? resolver = null, string side = "left", double width = 400)
    {
        string html = "<!DOCTYPE html><html><head><style>body{margin:0}#f{float:" + side + ";width:100px;height:100px;" + floatStyle + "}#t{margin:0;line-height:20px;font-size:16px}" + css
            + "</style></head><body><div id=f></div><p id=t>x</p></body></html>";
        Pipeline p = Pipeline.FromHtml(html, width, 600, resolver: resolver);
        var f = new FragmentTree(p.Boxes);
        var engine = new BlockLayoutEngine(new PlaceholderInlineLayout());
        engine.Layout(p.Boxes, new LayoutInput(width, double.NaN, new NoFonts()), f);
        Fragment para = f.FragmentOf(p.Boxes.PrincipalBox(p.Styled.FindBySource(p.Document.GetElementById("t").Index)));
        Fragment line = para.FirstChild;
        while (!line.IsNull && line.Kind != FragmentKind.Line)
        {
            line = line.NextSibling;
        }

        Assert.False(line.IsNull);
        Rect r = f.AbsoluteBorderBox(line);
        return side == "left" ? r.X : r.X + r.Width;
    }

    [Fact]
    public void WithoutAShapeTheLineStartsAtTheMarginBox()
    {
        Assert.Equal(100, LineStart(""), 0.01);
    }

    [Fact]
    public void ACircleLeavesRoomWhereItsCurveFallsAway()
    {
        // The line occupies y 0..20; the circle is widest at its last row, 30 px above the center: 50 + sqrt(50² - 30²) = 90.
        Assert.Equal(90, LineStart("shape-outside:circle(50px at 50px 50px)"), 0.3);
    }

    // A circle drawn with curves differs from circle() by hundredths of a pixel, which moves no text.
    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(80)]
    [InlineData(120)]
    public void ACircleOfCurvesPlacesTheLineWhereACircleDoes(int below)
    {
        const string Path = "path('M 45 55 C 69.8528 55 90 75.1472 90 100 C 90 124.8528 69.8528 145 45 145 C 20.1472 145 0 124.8528 0 100 C 0 75.1472 20.1472 55 45 55 Z')";
        const string Size = "width:200px;height:200px;shape-outside:";
        string padding = $"#t{{padding-top:{below}px}}";
        Assert.Equal(LineStart(Size + "circle(45px at 45px 100px)", padding), LineStart(Size + Path, padding));
    }

    // The line over the band from 0 to 20 of a circle of radius 80 starts at 80 + the root of 2800, and no coarser.
    [Fact]
    public void ACircleEdgeIsNotMovedToACoarserGrid() =>
        Assert.Equal(80 + Math.Sqrt(2800), LineStart("width:160px;height:160px;shape-outside:circle(80px at 80px 80px)"), 0.01);

    [Fact]
    public void AnInsetShapeIsClippedToItsEdges()
    {
        Assert.Equal(50, LineStart("shape-outside:inset(0 50px 0 0)"), 0.01);
    }

    [Fact]
    public void ShapeMarginGrowsTheShapeButNotPastTheMarginBox()
    {
        Assert.Equal(60, LineStart("shape-outside:inset(0 50px 0 0);shape-margin:10px"), 0.3);
        Assert.Equal(100, LineStart("shape-outside:inset(0 50px 0 0);shape-margin:80px"), 0.01);
    }

    [Fact]
    public void ARightFloatKeepsTheLineClearOfItsLeftEdgeOfTheShape()
    {
        Assert.Equal(350, LineStart("shape-outside:inset(0 0 0 50px)", side: "right"), 0.01);
    }

    [Fact]
    public void ABoxKeywordFollowsTheBorderRadius()
    {
        // A circle drawn with border-radius: the line's lowest row sees the curve like the circle() case.
        Assert.Equal(90, LineStart("shape-outside:border-box;border-radius:50px"), 0.3);
    }

    [Fact]
    public void AnImageShapeIsWhereItsAlphaPassesTheThreshold()
    {
        Assert.Equal(100, LineStart("shape-outside:url(a.png)", resolver: new Mask(0)), 0.01);
        Assert.Equal(100, LineStart("shape-outside:url(a.png)", resolver: new Mask(0, 100)), 0.01);
        // Alpha 100 of 255 passes a threshold of 0.2 but not one of 0.5.
        Assert.Equal(100, LineStart("shape-outside:url(a.png);shape-image-threshold:0.2", resolver: new Mask(0, 100)), 0.01);
        Assert.Equal(0, LineStart("shape-outside:url(a.png);shape-image-threshold:0.5", resolver: new Mask(0, 100)), 0.01);
    }

    [Fact]
    public void AnImageThatTheHostLacksActsAsNone()
    {
        Assert.Equal(100, LineStart("shape-outside:url(missing.png)"), 0.01);
    }

    [Fact]
    public void AGradientShapeUsesItsOpacity()
    {
        // Opaque on the left half of the content box only.
        Assert.Equal(50, LineStart("shape-outside:linear-gradient(to right, black 50%, transparent 50%)"), 0.6);
    }

    [Fact]
    public void AMarginGrownPolygonLeavesTheRoomItsExpandedEdgesAllow()
    {
        // An L shape in a 200 by 180 margin box; the right bar's inner edge is at 160, grown by 40 to 120.
        string shape = "shape-outside:polygon(0px 130px, 0px 180px, 200px 180px, 200px 0px, 160px 0px, 160px 130px);shape-margin:40px;width:180px;height:160px;margin:10px";
        Assert.Equal(220, LineStart(shape, "#t{margin-top:40px}", side: "right", width: 300), 0.3);
    }

    [Fact]
    public void ComputedValuesSerializeAsWritten()
    {
        Pipeline p = Pipeline.FromHtml("<!DOCTYPE html><div id=f style='float:left;shape-outside:circle(10px at 20px 30px) border-box;shape-margin:5px;shape-image-threshold:50%'></div>", 400, 600);
        StyledNode n = p.Styled.FindBySource(p.Document.GetElementById("f").Index);
        Assert.Equal("circle(10px at 20px 30px) border-box", ComputedValueText.Get(PropertyId.ShapeOutside, in n.Values));
        Assert.Equal("5px", ComputedValueText.Get(PropertyId.ShapeMargin, in n.Values));
        Assert.Equal("0.5", ComputedValueText.Get(PropertyId.ShapeImageThreshold, in n.Values));
    }

    [Theory]
    [InlineData("notch", 82)]
    [InlineData("bevel", 106)]
    [InlineData("round", 130)]
    [InlineData("square", 140)]
    [InlineData("scoop", 88)]
    public void ABoxShapeFollowsTheCornerShape(string shape, double corner)
    {
        InteractivePage p = Ix.Page("<div style='width:200px;line-height:0'><div style='float:left;box-sizing:content-box;shape-outside:border-box;border-radius:48%;width:40px;height:40px;padding:20px;border:20px solid;margin:20px;corner-shape:" + shape
            + "'></div><div style='display:inline-block;width:200px;height:20px'></div><div id=b style='display:inline-block;width:60px;height:24px'></div></div>");
        Assert.Equal(corner, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).X, 2.0);
    }

    [Fact]
    public void ARoundedInsetGrownByAMarginStartsLinesOnWholePixels()
    {
        // The grown bottom-left corner reaches to about 100.23 px; the line takes the whole pixel outward of it.
        Assert.Equal(100, LineStart("shape-outside:inset(0px 10px 30px 110px round 0px 0px 0px 10px / 0px 0px 0px 20px);shape-margin:10px;width:200px;height:100px", "#t{margin-top:75px}", side: "right", width: 200), 0.001);
    }

    [Fact]
    public void ANarrowStripOfAWideGradientStillGrowsByItsMargin()
    {
        InteractivePage p = Ix.Page("<div style='width:50000px;font-size:0'><div style='float:left;width:46400px;height:30px;shape-outside:linear-gradient(to right, black 10px, transparent 10px);shape-margin:60000px'></div><span id=b style='display:inline-block;width:10px;height:10px'></span></div>");
        Assert.Equal(46400, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).X);
    }

    [Fact]
    public void ACircleGrownByAMarginPutsItsLineOnTheNearestPixel()
    {
        // The grown circle reaches 170.35 px at the top of the fifth line; a glyph there lands on pixel 170.
        InteractivePage p = Ix.Page("<div style='box-sizing:content-box;float:left;width:120px;height:120px;margin:10px;padding:10px;border:10px solid transparent;shape-margin:10px;shape-outside:margin-box circle(99% at top left)'></div>"
            + "<div style='height:80px'></div><div id=b style='display:inline-block;width:10px;height:20px'></div>", extraStyle: "body{line-height:0;width:300px}");
        Assert.Equal(170, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).X, 0.001);
    }

    [Fact]
    public void ALineWithNoWidthStaysBesideAFloatWiderThanItsContainer()
    {
        InteractivePage p = Ix.Page("<div style='display:flow-root;width:100px'><div style='float:left;width:200px;height:50px'></div><div id=b style='display:inline-block;width:0;height:10px'></div></div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "b"));
        Assert.Equal(200, r.X, 0.001);
        Assert.InRange(r.Y, 0, 20);
    }
}
