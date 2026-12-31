using System.Collections.Generic;
using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Pages of a table whose tall rows are broken between lines, however the table is styled or held.</summary>
public class PagedTableBoxTests
{
    private const string Table = "<table border><tbody><tr><td>AAA</td></tr><tr><td>AAA</td></tr></tbody>"
        + "<tbody><tr><td><span>Cell in a second tbody element.</span></td></tr></tbody></table>";

    private const string Style = "<!DOCTYPE html><style>body{margin:0}.box{border:5px solid red;font:40px/1 monospace}tr{height:400px}td{width:220px}table{width:240px}span{background:blue}</style>";

    // Every border and background (one per line of text), with its place on the strip of pages.
    private static List<string> Items(string html)
    {
        PagedDocument doc = PagedDocument.Create(Style + html, new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(480, 288, 48, 48, 48, 48) });
        var list = new DisplayList();
        doc.PaintContent(list);
        var items = new List<string> { doc.PageCount + " pages" };
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind is ItemKind.Border or ItemKind.FillRect)
            {
                items.Add($"{item.Kind} {item.Rect.X} {item.Rect.Y} {item.Rect.Width} {item.Rect.Height}");
            }
        }

        items.Sort(System.StringComparer.Ordinal);
        return items;
    }

    // CSS Overflow 3 section 3: a table is not a scroll container, so overflow does not change where it breaks.
    [Fact]
    public void OverflowHiddenOnATableDoesNotKeepItWhole() =>
        Assert.Equal(
            Items("<div class=box>" + Table + "</div>"),
            Items("<style>table{overflow:hidden}</style><div class=box>" + Table + "</div>"));

    // CSS Flexbox 1 section 12: the lines a break pushes down grow the rows, the table and the flex container alike.
    [Fact]
    public void ATableInAFlexColumnBreaksAsInABlock() =>
        Assert.Equal(
            Items("<div class=box>" + Table + "</div>"),
            Items("<div class=box style='display:flex;flex-flow:column'>" + Table + "</div>"));
}
