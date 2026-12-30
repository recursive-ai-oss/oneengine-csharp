using OneRender.Image;
using OneRender.TestSupport;
using System.Linq;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// UI Events pseudoTarget: the hit test and the pointer, mouse and click events name the pseudo-element the point is on.
public class EventPseudoElementTests
{
    private const string Style =
        "div{position:absolute;left:0;width:100px;height:40px}" +
        "#b{top:0}#b::before{content:'b';display:block;width:100px;height:40px}" +
        "#a{top:40px}#a::after{content:'a';display:block;width:100px;height:40px}" +
        "#l{top:80px;display:list-item;list-style-position:inside;font:20px/40px monospace}" +
        "#n{top:120px;font:20px/40px monospace}#n::before{content:'x';display:list-item;list-style-position:inside}" +
        "#t{top:160px}" +
        "#g{top:200px}#g.on::after{content:' ';display:block;height:40px}" +
        "dialog{width:40px;height:20px;padding:0;border:0;margin:0;position:fixed;left:200px;top:100px}";

    private const string Body = "<div id=b></div><div id=a></div><div id=l></div><div id=n></div><div id=t>text</div><div id=g class=on></div><dialog id=d></dialog>";

    private static readonly string[] Release = ["mouseup", "click"];
    private static readonly string[] Fired = ["pointerdown", "mousedown", "pointerup", "mouseup", "click"];

    private static InteractivePage Open() => InteractivePage.Create(
        MutableDocument.Parse(Ix.Head.Replace("</style>", Style + "</style>", StringComparison.Ordinal) + Body + "</body></html>"),
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });

    [Theory]
    [InlineData(50, 20, "b", PseudoElementTarget.Before, PseudoElementTarget.None)]
    [InlineData(50, 60, "a", PseudoElementTarget.After, PseudoElementTarget.None)]
    [InlineData(5, 100, "l", PseudoElementTarget.Marker, PseudoElementTarget.None)]
    [InlineData(5, 140, "n", PseudoElementTarget.Marker, PseudoElementTarget.Before)]
    [InlineData(5, 180, "t", PseudoElementTarget.None, PseudoElementTarget.None)]
    [InlineData(90, 180, "t", PseudoElementTarget.None, PseudoElementTarget.None)]
    public void TheHitTestAndTheEventsNameThePseudoElement(double x, double y, string id, PseudoElementTarget pseudo, PseudoElementTarget owner)
    {
        InteractivePage p = Open();
        var seen = new List<string>();
        foreach (string type in Fired)
        {
            p.Events.AddEventListener(EventTarget.Window, type, e =>
            {
                Assert.Equal(pseudo != PseudoElementTarget.None, p.TryGetEventPseudoElement(e.Inner, out PseudoElementTarget got, out PseudoElementTarget of));
                seen.Add($"{e.Type} {Ix.IdOf(e.Target.Node)} {got} {of}");
            });
        }

        p.HandlePointer(Ix.Down(x, y, 1));
        p.HandlePointer(Ix.Up(x, y, 2));

        Assert.Equal(
            Fired.Select(t => $"{t} {id} {pseudo} {owner}"),
            seen);
    }

    [Fact]
    public void ABackdropIsNamedAndTheDialogItselfIsNot()
    {
        InteractivePage p = Open();
        p.ShowModal(Ix.Id(p, "d"));
        var seen = new List<PseudoElementTarget>();
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "d")), "click", e =>
        {
            p.TryGetEventPseudoElement(e.Inner, out PseudoElementTarget got, out _);
            seen.Add(got);
        });

        p.HandlePointer(Ix.Down(210, 110, 1));
        p.HandlePointer(Ix.Up(210, 110, 2));
        p.HandlePointer(Ix.Down(10, 280, 1000));
        p.HandlePointer(Ix.Up(10, 280, 1001));

        Assert.Equal([PseudoElementTarget.None, PseudoElementTarget.Backdrop], seen);
    }

    [Fact]
    public void AnEventAfterTheBoxIsGoneHasNone()
    {
        InteractivePage p = Open();
        Node g = Ix.Id(p, "g");
        var seen = new List<string>();
        MutableNode box = p.MutableNodeOf(g);
        p.Events.AddEventListener(EventTarget.Of(g), "pointerup", _ =>
        {
            box.RemoveAttribute("class");
            p.GetBoundingClientRect(box);
        });
        foreach (string type in Release)
        {
            p.Events.AddEventListener(EventTarget.Of(g), type, e =>
            {
                p.TryGetEventPseudoElement(e.Inner, out PseudoElementTarget got, out _);
                seen.Add($"{e.Type} {got}");
            });
        }

        p.HandlePointer(Ix.Down(50, 205, 1));
        p.HandlePointer(Ix.Up(50, 205, 2));

        Assert.Equal(["mouseup None", "click None"], seen);
    }

    [Fact]
    public void OnlyTheEventOnItsWayIsAnswered()
    {
        InteractivePage p = Open();
        Node b = Ix.Id(p, "b");
        DomEvent? kept = null;
        p.Events.AddEventListener(EventTarget.Of(b), "click", e =>
        {
            kept = e;
            var made = new DomEvent("made");
            p.Events.AddEventListener(EventTarget.Of(b), "made", m => Assert.False(p.TryGetEventPseudoElement(m.Inner, out _, out _)));
            p.Events.Dispatch(made, EventTarget.Of(b));
            Assert.True(p.TryGetEventPseudoElement(e.Inner, out PseudoElementTarget got, out _));
            Assert.Equal(PseudoElementTarget.Before, got);
        });

        p.HandlePointer(Ix.Down(50, 20, 1));
        p.HandlePointer(Ix.Up(50, 20, 2));

        Assert.NotNull(kept);
        Assert.False(p.TryGetEventPseudoElement(kept.Inner, out PseudoElementTarget after, out _));
        Assert.Equal(PseudoElementTarget.None, after);
    }

    [Fact]
    public void AListenerOutsideTheShadowTreeHasNone()
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse(Ix.Head + "<div id=host><template shadowrootmode=open><style>#in::before{content:'x';display:block;height:40px}</style><div id=in></div></template></div></body></html>"),
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var seen = new List<PseudoElementTarget>();
        void Note(DomEvent e)
        {
            p.TryGetEventPseudoElement(e.Inner, out PseudoElementTarget got, out _);
            seen.Add(got);
        }

        Node host = Ix.Id(p, "host");
        Node inner = host.ShadowRoot.FirstChild.NextSibling;
        p.Events.AddEventListener(EventTarget.Of(inner), "click", Note);
        p.Events.AddEventListener(EventTarget.Of(host), "click", Note);
        p.HandlePointer(Ix.Down(10, 10, 1));
        p.HandlePointer(Ix.Up(10, 10, 2));

        Assert.Equal([PseudoElementTarget.Before, PseudoElementTarget.None], seen);
    }

    [Fact]
    public void MovesOverAPseudoElementAllocateNothing()
    {
        InteractivePage p = Open();
        int named = 0;
        p.Events.AddEventListener(EventTarget.Window, "mousemove", e =>
        {
            if (p.TryGetEventPseudoElement(e.Inner, out _, out _))
            {
                named++;
            }
        });

        double x = 10;
        void Moves(int from, int count)
        {
            for (int i = 0; i < count; i++)
            {
                x = x > 90 ? 10 : x + 1;
                p.HandlePointer(Ix.Move(x, 20, from + i));
            }
        }

        Moves(1, 300);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Moves(400, 200);

        // Two consecutive windows: a late JIT compile may land on one, never on both.
        long first = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        Moves(700, 200);
        long second = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, Math.Min(first, second));
        Assert.True(named >= 600);
    }
}
