using System;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A shaped clip applies to what its element draws as a whole, and a background clipped to text keeps the glyphs' edges.</summary>
public class ClipEdgeGroupTests
{
    private static byte[] Pixels(string style, string body) => HtmlRender.ToImage(
        "<!DOCTYPE html><style>body{margin:8px;background:#fff}" + style + "</style>" + body,
        new HtmlRenderOptions { Width = 240, Height = 160 }).Pixels[..];

    [Fact]
    public void ABorderUnderTheContentDoesNotShowThroughTheClipEdge()
    {
        const string Body = "<div id=a><div></div></div>";
        const string Child = "#a div{width:116px;height:116px;margin:-8px;background:green}#a{width:100px;height:100px;clip-path:padding-box;border-radius:58px;";

        // The child covers the red border, so nothing of it may show along the curve.
        Assert.Equal(Pixels(Child + "border:8px solid green}", Body), Pixels(Child + "border:8px solid red}", Body));
    }

    [Theory]
    [InlineData("#a{background:linear-gradient(green,green) red}", "<div id=a></div>")]
    [InlineData("#a{background:red;overflow:hidden}#a div{height:100px;background:green}", "<div id=a><div></div></div>")]
    [InlineData("#a{background:red;overflow:clip;corner-shape:bevel}#a div{height:200px;background:green}", "<div id=a><div></div></div>")]
    [InlineData("#a{clip-path:border-box;background:green;outline:8px solid red}", "<div id=a></div>")]
    public void WhatLiesUnderDoesNotShowThroughACurvedClipEdge(string style, string body)
    {
        byte[] pixels = Pixels("#a{width:100px;height:100px;border-radius:40px}" + style, body);
        Assert.DoesNotContain(Enumerable.Range(0, pixels.Length / 4), i => pixels[i * 4] > pixels[(i * 4) + 1] + 1);
    }

    [Fact]
    public void APartDrawnAloneMatchesTheWholeUnderAClippedBackground()
    {
        var fonts = FontProviders.CreateDefault();
        const string Page = "<!DOCTYPE html><style>body{margin:8px;font:14px sans-serif}#a{width:180px;height:90px;border-radius:30px;overflow:hidden;"
            + "background:red}#a div{height:40px;background:rgba(0,128,0,.6);mix-blend-mode:multiply}</style><div id=a><div>one</div><div>two</div><div>three</div></div>";
        var list = new RetainedDisplayList();
        var doc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse(Page);
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(fonts) { ViewportWidth = 240, ViewportHeight = 160 });
        page.Repaint(new Painter(), list, new PaintOptions(240, 160) { Fonts = fonts });
        var options = new RasterOptions { Background = PaintColor.White };
        var full = DisplayListRasterizer.Render(list.Current, 240, 160, options);
        var tiled = DisplayListRasterizer.Render(list.Current, 240, 160, options);
        Array.Clear(tiled.Pixels);
        foreach ((int x, int y) in new[] { (0, 0), (23, 0), (0, 17), (23, 17) })
        {
            int width = x == 0 ? 23 : 217, height = y == 0 ? 17 : 143;
            var part = new RgbaImage(width, height, new byte[width * height * 4]);
            DisplayListRasterizer.RenderWindow(list.Current, part, x, y, options: options);
            for (int row = 0; row < part.Height; row++)
            {
                part.Pixels.AsSpan(row * part.Width * 4, part.Width * 4).CopyTo(tiled.Pixels.AsSpan((((y + row) * 240) + x) * 4));
            }
        }

        Assert.True(full.Pixels.AsSpan().SequenceEqual(tiled.Pixels));
    }

    [Fact]
    public void AShapeArcRadiusIsAPartOfTheBoxAsLaidOut()
    {
        const string Box = "#a{width:353.4px;height:353.4px;background:green;clip-path:shape(from 0 100px, arc to 200px 100px of R small cw)}";
        Assert.Equal(Pixels(Box.Replace("R", "141.36px", StringComparison.Ordinal), "<div id=a></div>"), Pixels(Box.Replace("R", "40%", StringComparison.Ordinal), "<div id=a></div>"));
    }

    [Fact]
    public void ABackgroundClippedToTextKeepsGlyphsThatReachPastTheBox()
    {
        const string Div = "div{font:100px sans-serif;line-height:1;width:max-content;letter-spacing:-1.5px;";

        // The negative spacing ends the box before the last glyph does.
        byte[] clipped = Pixels(Div + "background:linear-gradient(green,green);background-clip:text;color:transparent}", "<div>WW</div>");
        byte[] text = Pixels(Div + "color:green}", "<div>WW</div>");
        Assert.Equal(Ink(text), Ink(clipped));
    }

    // The rightmost column with anything drawn in it.
    private static int Ink(byte[] pixels)
    {
        int right = -1;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 250)
            {
                right = Math.Max(right, i / 4 % 240);
            }
        }

        return right;
    }
}
