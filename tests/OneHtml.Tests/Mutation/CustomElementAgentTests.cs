using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Elements that move between the documents of one agent, and form-associated custom elements that are disabled.</summary>
public class CustomElementAgentTests
{
    [Fact]
    public void Documents_that_share_a_stack_are_heard_of_in_order()
    {
        var main = MutableDocument.Parse("<body></body>");
        var other = MutableDocument.ParseFromString("<body></body>", "text/html");
        var def = new CustomElementTests.Def("a-b");
        main.CustomElements.Define(def);
        other.ShareCustomElementReactions(main);
        MutableNode e = main.CreateElement("a-b");
        def.Log.Clear();

        Assert.True(e.Matches(":defined"), "made custom");
        MutableNode body = other.Root.QuerySelector("body");
        MutableNode moved = body.AppendChild(e);
        Assert.Equal(["adopted", "connected"], def.Take());
        moved.Remove();
        Assert.Equal(["disconnected"], def.Take());
        body.AppendChild(moved);
        Assert.Equal(["connected"], def.Take());

        // In the other document's template contents too.
        MutableDocument inert = other.TemplateContentsOwnerDocument;
        MutableNode there = inert.Root.QuerySelector("body").AppendChild(moved);
        Assert.Equal(["disconnected", "adopted", "connected"], def.Take());
        there.Remove();
        Assert.Equal(["disconnected"], def.Take());
    }

    [Fact]
    public void A_form_associated_custom_element_is_disabled_as_a_control_is()
    {
        var d = MutableDocument.Parse(
            "<fieldset disabled><legend><a-b id=l></a-b></legend><a-b id=o></a-b></fieldset><a-b id=own disabled></a-b><c-d disabled></c-d>");
        d.CustomElements.Define(new CustomElementTests.Def("a-b", face: true));
        d.CustomElements.Define(new CustomElementTests.Def("c-d"));

        Assert.True(d.Root.QuerySelector("#l").Matches(":enabled"));
        Assert.True(d.Root.QuerySelector("#o").Matches(":disabled"));
        Assert.True(d.Root.QuerySelector("#own").Matches(":disabled"));
        Assert.False(d.Root.QuerySelector("c-d").Matches(":disabled"));
        Assert.False(d.Root.QuerySelector("c-d").Matches(":enabled"));
    }
}
