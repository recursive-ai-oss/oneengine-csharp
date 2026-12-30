using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A single-line text field scrolls its text along the line inside its content box (HTML §15.5.1, CSSOM View §6): the scrolling area in
/// that axis is the text alone, so the offset runs to text width less content width, downwards from zero in a right-to-left field.
/// </summary>
public class TextFieldScrollAreaTests
{
    private const string Css = "input{box-sizing:content-box;width:100px;border:0;padding:0 20px;font:20px/1 monospace}";

    private static (int Width, double Left) Scrolled(string input, double to)
    {
        InteractivePage p = Ix.Page(input, 400, 300, Css);
        var n = Ix.Id(p, "f");
        p.ScrollTo(n, new ScrollToOptions { Left = to });
        return (p.Layout.ScrollWidth(n), p.Layout.ScrollLeft(n));
    }

    [Fact]
    public void TheAreaIsTheTextWithoutThePadding()
    {
        // 25 characters of 12 px.
        Assert.Equal((300, 200d), Scrolled("<input id=f value=XXXXXXXXXXXXXXXXXXXXXXXXX>", 1000));
        Assert.Equal((100, 0d), Scrolled("<input id=f value=X>", 1000));
    }

    [Fact]
    public void ARightToLeftFieldScrollsDownFromZero()
    {
        Assert.Equal((300, -200d), Scrolled("<input id=f dir=rtl value=XXXXXXXXXXXXXXXXXXXXXXXXX>", -1000));
    }

    [Fact]
    public void APlaceholderCannotBeScrolledTo()
    {
        Assert.Equal((100, 0d), Scrolled("<input id=f placeholder='a placeholder far wider than the field'>", 1000));
    }
}
