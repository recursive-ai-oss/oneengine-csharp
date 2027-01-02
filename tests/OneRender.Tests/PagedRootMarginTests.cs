using OneRender.Layout;
using OneRender.Image;
using OneRender.Paged;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests;

public class PagedRootMarginTests
{
    // The root element's margin is part of the first page; one taller than the page leaves that page empty and is cut off there
    // (CSS Break 3 section 5.2), so the content starts at the top of the second.
    [Theory]
    [InlineData(100, 1, 100)]
    [InlineData(250, 2, 0)]
    [InlineData(960, 2, 0)]
    public void ARootMarginPushesTheContentDownThePages(int margin, int pages, int top)
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>@page{size:400px 200px;margin:0}html{margin-top:" + margin + "px}body{margin:0}</style><div id=t style='height:20px'></div>",
            new PagedOptions(FontProviders.CreateDefault()));

        Assert.Equal(pages, doc.PageCount);
        Assert.True(doc.Content.Fragments.TryGetFirstBorderBox(doc.Content.Document.GetElementById("t"), out Rect r));
        Assert.Equal(top, r.Y, 3);
    }
}
