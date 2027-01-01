using System.Linq;
using System.Text;
using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A picture inside a picture inside a drawing is drawn (SVG 2 section 12.4), up to a fixed depth that bounds what hostile nesting
/// can cost.
/// </summary>
public class SvgImageNestingTests
{
    private static string Holding(string svg) =>
        "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><image width='10' height='10' href='data:image/svg+xml;base64,"
        + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg)) + "'/></svg>";

    [Theory]
    [InlineData(1, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(3, true)]
    [InlineData(40, false)]
    public void PicturesNestToAFixedDepth(int levels, bool drawn)
    {
        string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10' fill='#008000'/></svg>";
        for (int i = 0; i < levels; i++)
        {
            svg = Holding(svg);
        }

        Assert.Equal(drawn, Draws(svg));
    }

    // The fourth level is only for small documents: uses at every level multiply, 100 to the power of 4 drawings here.
    [Fact]
    public void ADeepPictureThatRepeatsItselfIsRefused()
    {
        const string Open = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>";
        string svg = Open + "<rect width='10' height='10' fill='#008000'/></svg>";
        string uses = string.Concat(Enumerable.Repeat("<use href='#i'/>", 150));
        for (int i = 0; i < 4; i++)
        {
            svg = Open + "<defs><image id='i' width='10' height='10' href='data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))
                + "'/></defs>" + uses + "</svg>";
        }

        Assert.False(Draws(svg));
    }

    private static bool Draws(string svg)
    {
        var store = new ImageStore(a => a == "a.svg" ? Encoding.UTF8.GetBytes(svg) : null);
        return store.TryGetImageAlpha("a.svg", out int w, out _, out ReadOnlyMemory<byte> alpha) && alpha.Span[(5 * w) + 5] == 255;
    }
}
