using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

// CSS Pseudo-Elements 4 section 3.2: white-space applies to ::placeholder, whose text then overflows its text area.
public class PlaceholderWhiteSpaceTests
{
    [Fact]
    public void ANowrapPlaceholderOverflowsTheTextArea()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><style>::placeholder{white-space:nowrap}</style><textarea id=t cols=10 placeholder='something very very very very long'></textarea>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.True(p.Layout.ScrollWidth(Ix.Id(p, "t")) > p.Layout.ClientWidth(Ix.Id(p, "t")));
    }
}
