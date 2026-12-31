using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Activation behaviour a host answers for when a click needs it, without registering elements.</summary>
public class ActivationLookupTests
{
    private sealed class Logging(List<string> log, string name) : ActivationBehavior
    {
        public override object? LegacyPreActivation(MutableNode element, DomEvent e)
        {
            log.Add(name + ":pre:" + element.GetAttribute("id"));
            return null;
        }

        public override void LegacyCanceledActivation(MutableNode element, DomEvent e, object? state) => log.Add(name + ":canceled:" + element.GetAttribute("id"));

        public override void Activate(MutableNode element, DomEvent e) => log.Add(name + ":run:" + element.GetAttribute("id"));
    }

    private sealed class Host : EventHostHooks
    {
        private readonly Logging _lookedUp;

        public Host() => _lookedUp = new Logging(Log, "host");

        public List<string> Log { get; } = [];

        // Buttons, inputs that are not checkboxes, and elements marked act.
        public override ActivationBehavior? GetActivationBehavior(MutableNode element) =>
            element.LocalName == "button" || (element.LocalName == "input" && element.GetAttribute("type") != "checkbox") || element.HasAttribute("act")
                ? _lookedUp
                : null;
    }

    private static (MutableDocument, Host) Page(string body)
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><body>" + body);
        var host = new Host();
        d.EventHooks = host;
        return (d, host);
    }

    private static void Click(MutableNode n, bool cancel = false)
    {
        if (cancel)
        {
            n.AddEventListener("click", e => e.PreventDefault());
        }

        n.Click();
    }

    [Fact]
    public void The_answer_makes_an_element_an_activation_target()
    {
        (MutableDocument d, Host host) = Page("<div act id=outer><div act id=inner><span id=s></span></div></div>");
        Click(d.GetElementById("s"));
        Assert.Equal(["host:pre:inner", "host:run:inner"], host.Log);
    }

    [Fact]
    public void A_canceled_click_reverts()
    {
        (MutableDocument d, Host host) = Page("<button id=b type=button></button>");
        Click(d.GetElementById("b"), cancel: true);
        Assert.Equal(["host:pre:b", "host:canceled:b"], host.Log);
    }

    [Fact]
    public void A_registered_behaviour_takes_the_place_of_the_answer()
    {
        (MutableDocument d, Host host) = Page("<button id=b type=button></button>");
        MutableNode b = d.GetElementById("b");
        b.SetActivationBehavior(new Logging(host.Log, "own"));
        b.Click();
        b.SetActivationBehavior(null);
        b.Click();
        Assert.Equal(["own:pre:b", "own:run:b", "host:pre:b", "host:run:b"], host.Log);
    }

    [Fact]
    public void The_answer_is_for_the_element_as_it_is_when_asked()
    {
        (MutableDocument d, Host host) = Page("<input id=i type=button>");
        MutableNode i = d.GetElementById("i");
        i.AddEventListener("click", _ => i.SetAttribute("type", "checkbox"));
        i.Click();
        Assert.Equal(["host:pre:i"], host.Log);
    }

    [Fact]
    public void A_disabled_control_is_not_asked_to_activate()
    {
        (MutableDocument d, Host host) = Page("<button id=b disabled></button>");
        EventDispatcher.Dispatch(d.GetElementById("b"), new MouseEvent("click", bubbles: true, cancelable: true));
        Assert.Empty(host.Log);
    }
}
