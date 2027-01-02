using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>A fieldset is at least as long as its lines need (HTML section 15.3.13, <c>min-inline-size: min-content</c>), in any writing mode.</summary>
public class VerticalFieldsetMinimumTests
{
    [Theory]
    [InlineData("vertical-lr")]
    [InlineData("vertical-rl")]
    public void AVerticalFieldsetOfNoHeightHoldsItsContent(string mode)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 };
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><fieldset id=f style='width:0;height:0;border:0;padding:0;margin:0;writing-mode:" + mode
            + "'><div style=width:100px;height:100px></div></fieldset>", options);
        Assert.True(p.Page.Fragments.TryGetBorderBox(p.Page.Document.GetElementById("f"), out Rect r));
        Assert.Equal(100, r.Height);
    }
}
