using OneRender.Image;
using OneRender.Paged;
using Xunit;

namespace OneRender.Tests;

/// <summary>Break 4 section 4.1: what a monolithic box holds past a page is still printed on the pages after it.</summary>
public class PagedMonolithicOverflowTests
{
    [Theory]
    [InlineData("clip", 4)]
    [InlineData("visible", 9)]
    public void ATallContainedPositionedBoxMakesThePagesItCovers(string overflow, int pages)
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>html,body{margin:0}</style><div style='position:absolute;width:100%;contain:size;height:400px;overflow-y:"
            + overflow + "'><div style='height:900px'></div></div>",
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(200, 100, 0, 0, 0, 0) });
        Assert.Equal(pages, doc.PageCount);
    }
}
