using OneRender.Image;
using OneRender.Layout;
using OneRender.Paged;
using Xunit;

namespace OneRender.Tests;

/// <summary>Break 3 section 3.1: what follows a forced page break starts a page, clear of the floats of the page before.</summary>
public class PagedForcedBreakFloatTests
{
    [Fact]
    public void AFloatOfTheEarlierPageIsNotBesideTheContentAfterTheBreak()
    {
        PagedDocument doc = PagedDocument.Create(
            "<!DOCTYPE html><style>html,body{margin:0}.f{float:right;width:50px;height:80px}</style><div class=f></div>Text"
            + "<div style='break-before:page'><div class=f></div>Text</div>",
            new PagedOptions(FontProviders.CreateDefault()) { DefaultPage = new PageGeometry(200, 100, 0, 0, 0, 0) });
        Assert.Equal(2, doc.PageCount);
    }
}
