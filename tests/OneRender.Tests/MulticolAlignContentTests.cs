using System.Linq;
using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Box Alignment 3 section 5.3: <c>align-content</c> of a multi-column container.</summary>
public class MulticolAlignContentTests
{
    // Its rows of columns and its spanner move as one within the content box.
    [Theory]
    [InlineData("normal", 0)]
    [InlineData("center", 30)]
    [InlineData("end", 60)]
    [InlineData("space-evenly", 30)]
    public void ColumnsAndSpannersMoveTogether(string align, double top)
    {
        var boxes = GeometryProbe.LayOut(
            "<!DOCTYPE html><style>body{margin:0;font:10px/10px monospace}.m{width:400px;height:90px;columns:2;widows:1;orphans:1}</style>"
            + "<div class=m style=align-content:" + align + "><div>text<br>text</div><div style=column-span:all>span</div><div>text<br>text</div></div>",
            null, null, 800, 600, FontProviders.ForCurrentThread()).ToDictionary(b => b.Path);
        Assert.Equal(top + 10, boxes["0/1/0/1"].Y, 6);
        Assert.Equal(top + 20, boxes.Values.Where(b => b.Path == "0/1/0/2").Min(b => b.Y), 6);
    }
}
