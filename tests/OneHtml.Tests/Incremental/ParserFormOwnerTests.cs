using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

public class ParserFormOwnerTests
{
    private static MutableDocument Parse(string html) => ParserDriver.Parse(html, "three", 1).Document;

    [Fact]
    public void A_control_in_a_table_belongs_to_the_form_the_parser_had_open()
    {
        MutableDocument d = Parse("<table><form id=f><tr><td><input id=i><input type=radio name=r id=j></td></tr></form></table>");
        MutableNode form = d.Root.GetElementById("f"), input = d.Root.GetElementById("i");
        Assert.Equal(form, input.FormOwner);

        // Taking the control out and putting it back resets the form owner to the nearest ancestor form, here none.
        MutableNode cell = input.Parent;
        cell.RemoveChild(input);
        cell.AppendChild(input);
        Assert.True(input.FormOwner.IsNull);

        // Taking the form out leaves the controls that are not in it without one.
        MutableNode other = d.Root.GetElementById("j");
        Assert.Equal(form, other.FormOwner);
        form.Parent.RemoveChild(form);
        Assert.True(other.FormOwner.IsNull);
    }

    [Theory]
    [InlineData("<input type=radio name=n id=a checked><input name=n id=b checked>", "type", "radio")]
    [InlineData("<input type=radio name=n id=a checked><input type=radio name=m id=b checked>", "name", "n")]
    public void A_checked_radio_button_that_joins_a_group_unchecks_the_others(string markup, string attribute, string value)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>" + markup);
        MutableNode a = d.Root.GetElementById("a"), b = d.Root.GetElementById("b");
        b.SetAttribute(attribute, value);
        Assert.False(a.Checked);
        Assert.True(b.Checked);
    }

    [Fact]
    public void A_control_and_its_form_removed_together_keep_the_tie()
    {
        MutableDocument d = Parse("<div id=root><table><form id=f><tr><td><input id=i></td></tr></form></table></div>");
        MutableNode root = d.Root.GetElementById("root"), form = d.Root.GetElementById("f"), input = d.Root.GetElementById("i");
        root.Parent.RemoveChild(root);
        Assert.Equal(form, input.FormOwner);
    }
}
