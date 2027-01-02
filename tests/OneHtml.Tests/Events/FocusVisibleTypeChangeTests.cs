using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

public class FocusVisibleTypeChangeTests
{
    // HTML 6.6.4: a button focused by a pointer shows no focus, and does once it is a text field.
    [Fact]
    public void A_focused_input_that_becomes_a_text_field_matches_focus_visible()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><input id=i type=button>");
        MutableNode input = doc.GetElementById("i");
        Focus.FocusElementWithSource(input, FocusSource.PointingDevice);
        Assert.True(input.Matches(":focus"));
        Assert.False(input.Matches(":focus-visible"));

        input.SetAttribute("type", "text");

        Assert.True(input.Matches(":focus-visible"));
    }
}
