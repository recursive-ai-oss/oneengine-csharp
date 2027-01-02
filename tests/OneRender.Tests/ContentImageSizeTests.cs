using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

// CSS Generated Content 3 section 2: an element replaced by an image the host does not have yet has no size of its own.
public class ContentImageSizeTests
{
    [Fact]
    public void AnElementWhoseContentImageIsNotThereIsEmpty()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=t style=\"content:url(missing.png);display:table\"></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Replaced = new NoImages() });
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((0.0, 0.0), (r.Width, r.Height));
    }

    private sealed class NoImages : OneRender.Tree.IResourceResolver
    {
        public bool TryGetNaturalSize(OneRender.Style.ReplacedKind kind, System.ReadOnlySpan<char> source, out double width, out double height)
        {
            width = height = 0;
            return false;
        }
    }
}
