using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>A text area's <c>rows</c> and <c>cols</c> size its text; a scrollbar that always shows is added outside it (HTML §15.5.17).</summary>
public class TextAreaScrollbarSizeTests
{
    [Theory]
    [InlineData("horizontal-tb", "overflow-x")]
    [InlineData("vertical-lr", "overflow-y")]
    public void AScrollbarAlwaysShownAcrossTheLinesAddsItsThickness(string mode, string property)
    {
        InteractivePage p = InteractivePage.Create(Ix.Head + "<textarea id=a rows=1 style='writing-mode:" + mode + "'></textarea><textarea id=b rows=1 style='writing-mode:" + mode + ";" + property + ":scroll'></textarea></body></html>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        Layout.Rect a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a")), b = p.Layout.GetBoundingClientRect(Ix.Id(p, "b"));
        bool vertical = mode != "horizontal-tb";
        Assert.Equal(vertical ? a.Height : a.Width, vertical ? b.Height : b.Width);
        Assert.Equal((vertical ? a.Width : a.Height) + 15, vertical ? b.Width : b.Height, 1);
    }
}
