using OneRender.Interaction;
using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

public sealed class DisplayListCopyTests
{
    private const string Page = "<style>.a{background:linear-gradient(red,blue);border-radius:8px;box-shadow:0 2px 9px black;opacity:.8}"
        + ".b{transform:translateX(4px);clip-path:circle(40%);text-decoration:underline}</style>"
        + "<div class=a>Gradient</div><div class=b><a href=x>Link</a> and text</div>";

    [Fact]
    public void ACopyDrawsWhatItsSourceDoes()
    {
        InteractivePage page = InteractivePage.Create(Page, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var source = new DisplayList();
        page.Page.Paint(source);
        var copy = new DisplayList();
        // Twice: the second time into storage already in use.
        for (int round = 0; round < 2; round++)
        {
            copy.CopyFrom(source);
            var damage = new DamageRegion();
            DisplayList.ComputeDamage(source, copy, damage);
            Assert.Equal(0, damage.Count);
            Assert.Equal(source.Count, copy.Count);
            for (int i = 0; i < source.Count; i++)
            {
                Assert.Equal(source[i].Kind, copy[i].Kind);
                Assert.Equal(source[i].Rect, copy[i].Rect);
                Assert.True(copy.TryFind(source[i].Id, out _) == source.TryFind(source[i].Id, out _));
            }
        }
    }
}
