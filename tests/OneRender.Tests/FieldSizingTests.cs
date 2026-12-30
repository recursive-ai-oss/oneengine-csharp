using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

// CSS Basic User Interface 4, field-sizing: content.
public class FieldSizingTests
{
    private const string Long = "The quick brown fox jumps over the lazy dog.";

    private static InteractivePage Load(string body) =>
        InteractivePage.Create(
            "<!DOCTYPE html><style>.c{field-sizing:content}.big::placeholder{font-size:40px}</style><body>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

    private static (double W, double H) Size(InteractivePage p, string id)
    {
        var r = p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById(id));
        return (r.Width, r.Height);
    }

    [Theory]
    [InlineData("<input id=a><input id=b class=c>")]
    [InlineData("<textarea id=a></textarea><textarea id=b class=c></textarea>")]
    [InlineData("<input id=a size=10><input id=b class=c size=10>")]
    [InlineData("<div style='display:block'><select id=a><option>a<option>quick brown fox</select><select id=b class=c><option>a<option>quick brown fox</select></div>")]
    public void AnEmptyOrShortControlIsNarrowerThanItsDefault(string body)
    {
        InteractivePage p = Load(body);
        Assert.True(Size(p, "b").W < Size(p, "a").W, $"{Size(p, "b")} {Size(p, "a")}");
        Assert.True(Size(p, "b").H > 0);
    }

    [Fact]
    public void ValueAndPlaceholderSizeAField()
    {
        InteractivePage p = Load($"<input id=e class=c><br><input id=v class=c value='{Long}'><br><input id=p class=c placeholder='{Long}'><br><input id=d>");
        Assert.True(Size(p, "v").W > Size(p, "d").W);
        Assert.Equal(Size(p, "v"), Size(p, "p"));
        Assert.Equal(Size(p, "d").H, Size(p, "e").H);
    }

    [Fact]
    public void ThePlaceholderFontSurvivesARestyle()
    {
        InteractivePage p = Load("<input id=a class='c big' placeholder='foo bar' value=''>");
        (double W, double H) before = Size(p, "a");
        p.SetValue(p.Page.Document.GetElementById("a"), "x");
        p.SetValue(p.Page.Document.GetElementById("a"), "");
        Assert.Equal(before, Size(p, "a"));
    }

    [Fact]
    public void ANumberFieldKeepsRoomForItsSpinButtons()
    {
        InteractivePage p = Load("<input id=t class=c value=123><input id=n type=number class=c value=123>");
        Assert.Equal(Size(p, "t").W + 15, Size(p, "n").W);
    }

    [Fact]
    public void ASpecifiedWidthHoldsTheSpinButtons()
    {
        InteractivePage p = Load("<input id=a type=number style='width:20ch'><input id=b type=number class=c style='width:20ch' value=1234>");
        Assert.Equal(Size(p, "a").W, Size(p, "b").W);
    }

    [Fact]
    public void ASpecifiedHeightIsKept()
    {
        InteractivePage p = Load("<input id=a class=c placeholder=text style='height:0;padding:0;border:0'>");
        Assert.Equal(0, Size(p, "a").H);
    }

    [Fact]
    public void ALargerPlaceholderMakesTheFieldTaller()
    {
        InteractivePage p = Load("<input id=e class=c><input id=p class='c big' placeholder='foo bar'><textarea id=te class=c></textarea><textarea id=tp class='c big' placeholder='foo'></textarea>");
        Assert.True(Size(p, "p").H > Size(p, "e").H);
        Assert.True(Size(p, "tp").H > Size(p, "te").H);
        Assert.True(Size(p, "tp").W > Size(p, "te").W);
    }

    [Fact]
    public void ATextAreaWrapsAndGrowsInAFixedWidth()
    {
        InteractivePage p = Load($"<textarea id=a style='width:20ch'></textarea><textarea id=b class=c style='width:20ch'></textarea><textarea id=l class=c style='width:20ch'>{Long}</textarea>");
        Assert.Equal(Size(p, "a").W, Size(p, "b").W);
        Assert.True(Size(p, "b").H < Size(p, "a").H);
        Assert.True(Size(p, "l").H > Size(p, "a").H);
    }

    [Fact]
    public void AListBoxIsAsTallAsItsOptions()
    {
        InteractivePage p = Load("<select id=z size=4></select><select id=y size=4 class=c></select><select id=o multiple class=c><option>fox</select><select id=t multiple class=c><option>fox<option>quick brown</select>");
        Assert.Equal(Size(p, "z").W, Size(p, "y").W);
        Assert.True(Size(p, "y").H < Size(p, "z").H);
        Assert.True(Size(p, "t").H > Size(p, "o").H);
        Assert.True(Size(p, "t").W > Size(p, "o").W);
    }

    [Fact]
    public void TheWidthFollowsTheSelectedOptionAndTheProperty()
    {
        InteractivePage p = Load("<select id=s class=c><option>1<option>quick brown fox</select>");
        double one = Size(p, "s").W;
        Node s = p.Page.Document.GetElementById("s");
        p.SetSelectedIndex(s, 1);
        Assert.True(Size(p, "s").W > one);
        Assert.Equal(Size(Load("<select id=s class=c><option>1<option selected>quick brown fox</select>"), "s"), Size(p, "s"));

        InteractivePage f = Load("<input id=i class=c>");
        f.SetValue(f.Page.Document.GetElementById("i"), Long);
        Assert.Equal(Size(Load($"<input id=i class=c value='{Long}'>"), "i"), Size(f, "i"));
    }
}
