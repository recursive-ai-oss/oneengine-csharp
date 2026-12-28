using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

public class FormValueRulesTests
{
    private static MutableNode Doc(string html) => MutableDocument.Parse("<!doctype html><body>" + html).Root;

    [Theory]
    [InlineData("#FfF", "#ffffff")]
    [InlineData(" rgb(1, 2, 3) ", "#010203")]
    [InlineData("red", "#ff0000")]
    [InlineData("currentcolor", "#000000")]
    [InlineData("nonsense", "#000000")]
    public void A_color_value_is_any_css_color_written_as_hex(string set, string expected)
    {
        MutableNode input = Doc("<input type=color id=i>").GetElementById("i");
        input.Value = set;
        Assert.Equal(expected, input.Value);
    }

    [Fact]
    public void Values_follow_the_type()
    {
        MutableNode root = Doc("<input id=r type=range max=1 step=0.2 value=0.6><input id=d type=date value=10000-01-01><textarea id=t>ac</textarea>");
        Assert.Equal("0.6", root.GetElementById("r").Value);
        Assert.Equal("10000-01-01", root.GetElementById("d").Value);
        MutableNode t = root.GetElementById("t");
        MutableNode inner = t.Document!.CreateElement("b");
        inner.AppendChild(t.Document.CreateTextNode("b"));
        t.AppendChild(inner);
        Assert.Equal("ac", t.Value);
    }

    [Fact]
    public void A_hidden_input_is_optional_and_readonly_bars_any_input()
    {
        MutableNode root = Doc("<input id=h type=hidden required><input id=c type=checkbox required readonly>");
        Assert.True(root.GetElementById("h").Matches(":optional:not(:required)"));
        Assert.False(root.GetElementById("c").Matches(":invalid"));
        Assert.False(root.GetElementById("h").Matches(":-webkit-autofill"));
    }

    [Fact]
    public void A_checked_radio_button_clicked_again_tells_of_no_change()
    {
        MutableNode radio = Doc("<input type=radio name=n id=r checked>").GetElementById("r");
        int changes = 0;
        radio.AddEventListener("change", _ => changes++);
        radio.Click();
        Assert.Equal(0, changes);
    }
}
