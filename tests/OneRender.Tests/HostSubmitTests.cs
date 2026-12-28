using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A host's own document hooks decide the submissions that real input starts.</summary>
public class HostSubmitTests
{
    private sealed class Host(bool takes) : EventHostHooks
    {
        public List<string> Asked { get; } = [];

        public override bool BeforeSubmit(MutableNode form, MutableNode submitter)
        {
            Asked.Add(submitter.IsNull ? "-" : submitter.GetAttribute("id")!);
            return !takes;
        }
    }

    [Theory]
    [InlineData("<form><input id=t><button id=b>go</button></form>", true, "b", 0)]
    [InlineData("<form><input id=t></form>", true, "-", 0)]
    [InlineData("<form><input id=t><button id=b>go</button></form>", false, "b", 1)]
    public void EnterAsksTheHost(string body, bool takes, string asked, int submits)
    {
        InteractivePage page = Ix.Page(body, 600, 400, "");
        var host = new Host(takes);
        MutableDocument document = page.Events.Bridge.ToMutable(Ix.Id(page, "t")).Document!;
        document.EventHooks = host;
        int seen = 0;
        page.Events.AddEventListener(page.DocumentTarget, "submit", _ => seen++, new EventListenerOptions { Capture = true });

        page.Focus(Ix.Id(page, "t"));
        page.HandleKey(Ix.Key("Enter"));

        Assert.Equal([asked], host.Asked);
        Assert.Equal(submits, seen);
    }
}
