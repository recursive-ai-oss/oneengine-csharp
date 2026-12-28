using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>With a host's microtask queue, the selectedcontent steps of a removal or a move wait for it (HTML 4.10.17).</summary>
public class SelectedContentMicrotaskTests
{
    private static (MutableDocument, Queue<Action>) Make(string body)
    {
        var d = MutableDocument.Parse("<!DOCTYPE html>" + body);
        var queue = new Queue<Action>();
        d.SelectedContentMicrotasks = queue.Enqueue;
        return (d, queue);
    }

    private static MutableNode[] All(MutableDocument d, string name) => [.. d.Root.QuerySelectorAll(name)];

    private static void Run(Queue<Action> queue)
    {
        while (queue.Count > 0)
        {
            queue.Dequeue()();
        }
    }

    [Fact]
    public void Removing_the_selected_option_updates_once_in_a_microtask()
    {
        var (d, queue) = Make("<select><button><selectedcontent></selectedcontent></button><option>one</option><option>two</option><option>three</option></select>");
        MutableNode copy = All(d, "selectedcontent")[0];
        All(d, "option")[0].Remove();
        All(d, "option")[0].Remove();
        Assert.Equal("one", copy.TextContent);
        Assert.Single(queue);
        Run(queue);
        Assert.Equal("three", copy.TextContent);
    }

    [Fact]
    public void A_moved_copy_waits_and_an_inserted_option_does_not()
    {
        var (d, queue) = Make("<select><button><selectedcontent></selectedcontent></button><option>one</option></select>"
            + "<select><button></button><option>two</option></select>");
        MutableNode copy = All(d, "selectedcontent")[0];
        All(d, "button")[1].MoveBefore(copy, default);
        Assert.Equal("one", copy.TextContent);
        Run(queue);
        Assert.Equal("two", copy.TextContent);
        MutableNode option = d.CreateElement("option");
        option.SetAttribute("selected", "");
        option.SetTextContent("three");
        All(d, "select")[1].AppendChild(option);
        Assert.Equal("three", copy.TextContent);
        Assert.Empty(queue);
    }

    [Fact]
    public void A_select_outside_the_document_is_not_updated_by_insertion()
    {
        var (d, _) = Make("<select><button><selectedcontent></selectedcontent></button><option>one</option></select>");
        MutableNode select = d.CreateElement("select");
        MutableNode copy = d.CreateElement("selectedcontent");
        copy.SetTextContent("untouched");
        select.AppendChild(copy);
        MutableNode option = d.CreateElement("option");
        option.SetTextContent("inner");
        select.AppendChild(option);
        Assert.Equal("untouched", copy.TextContent);
    }

    [Fact]
    public void A_disabled_select_disables_its_options_and_its_child_button_submits_nothing()
    {
        var d = MutableDocument.Parse("<!DOCTYPE html><form><select disabled><button id=in></button><optgroup><option id=a></option></optgroup>"
            + "<option id=b></option></select><button id=out></button></form>");
        Assert.Equal(["a", "b"], d.Root.QuerySelectorAll("option:disabled").Select(e => e.GetAttribute("id")!));
        Assert.Equal(["out"], d.Root.QuerySelectorAll("button:default").Select(e => e.GetAttribute("id")!));
    }
}
