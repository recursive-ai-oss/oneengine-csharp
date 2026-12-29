using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Videos and frames with nothing loaded (HTML Standard §15.4).</summary>
public class ReplacedDefaultsTests
{
    [Theory]
    // With no preferred ratio the box is 300 by 150, one side at a time.
    [InlineData("<video id=a width=100></video>", 100, 150)]
    [InlineData("<video id=a style='max-width:100px'></video>", 100, 150)]
    // With one it has no natural size: it fills the line, or follows the side or limit that is given.
    [InlineData("<video id=a style='aspect-ratio:1'></video>", 500, 500)]
    [InlineData("<video id=a style='aspect-ratio:1;width:40px'></video>", 40, 40)]
    [InlineData("<video id=a width=100 height=100 style='width:auto;height:auto;max-height:100px'></video>", 100, 100)]
    [InlineData("<iframe id=a style='aspect-ratio:1;border:0'></iframe>", 500, 500)]
    public void AVideoWithoutAPictureTakesItsDefaultSize(string body, double width, double height)
    {
        InteractivePage p = Ix.Page("<!doctype html><style>body{margin:0;width:500px}video,iframe{display:block}</style>" + body, 800, 600);
        Layout.Rect r = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal((width, height), (r.Width, r.Height));
    }

    // HTML §15.3.2: the frame element's margin attributes are the margins of the body it shows.
    [Fact]
    public void AFramesMarginAttributesAreItsBodysMargins()
    {
        InteractivePage p = Ix.Page("<iframe id=a marginwidth=100 marginheight=20 srcdoc='<p id=t>x</p><div id=u style=height:5px></div>'></iframe>", 800, 600);
        var list = new OneRender.Painting.RetainedDisplayList();
        p.Repaint(new OneRender.Painting.Painter(), list, new OneRender.Painting.PaintOptions(800, 600) { Fonts = FontProviders.CreateDefault() });
        Assert.True(p.TryGetFramePage(Ix.Id(p, "a"), out InteractivePage? frame));
        Assert.Equal(100, frame!.Layout.GetBoundingClientRect(Ix.Id(frame, "u")).X);
    }
}
