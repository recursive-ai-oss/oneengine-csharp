using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 2 section 4.5: <c>columns</c> takes a column-height after a slash.</summary>
public class MulticolColumnsShorthandTests
{
    [Theory]
    [InlineData("2 / 40px")]
    [InlineData("var(--n) / 40px")]
    public void TheHeightAfterTheSlashSetsTheRows(string columns)
    {
        InteractivePage p = Ix.Page("<div id=m style='--n:2;columns:" + columns + ";width:100px;column-gap:0;row-gap:0'>"
            + "<div id=a style='height:160px'></div></div>", 800, 600);
        Assert.Equal(80, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height, 2);
    }
}
