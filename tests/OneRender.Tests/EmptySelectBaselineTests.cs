using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>A drop-down that shows nothing sits on the line where one with a label does (HTML section 15.5.15).</summary>
public class EmptySelectBaselineTests
{
    [Fact]
    public void AnEmptyUnstyledDropDownLinesUpWithAFilledOne()
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 };
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><style>select{appearance:none;line-height:100px;width:100px;border:0;padding:0}</style>"
            + "<select id=e></select><select id=f><option>A</option></select>", options);
        Assert.True(p.Page.Fragments.TryGetBorderBox(p.Page.Document.GetElementById("e"), out Rect empty));
        Assert.True(p.Page.Fragments.TryGetBorderBox(p.Page.Document.GetElementById("f"), out Rect filled));
        Assert.Equal(filled.Y, empty.Y);
    }
}
