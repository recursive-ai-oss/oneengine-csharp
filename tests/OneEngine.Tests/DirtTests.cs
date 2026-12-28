using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneEngine.Tests;

// What the DOM reports to its node store: the change record and the dirty bits.
public class DirtTests
{
    private const Dirt All = Dirt.Style | Dirt.StyleSubtree | Dirt.Boxes | Dirt.Layout | Dirt.Paint | Dirt.Accessibility;

    private readonly MutableDocument _doc = MutableDocument.Parse(
        "<!DOCTYPE html><div id=root><div id=branch><p id=leaf class=a>x</p></div><div id=to></div><div id=host><b id=slotted></b></div></div>");

    private long _cursor;

    private NodeStore Store => _doc.Store;

    private MutableNode Id(string id) => _doc.GetElementById(id);

    // What a stage does when it is done with everything.
    private void CleanAll()
    {
        for (int slot = 0; slot < Store.SlotCapacity; slot++)
        {
            Store.Clean(slot, All);
            Store.CleanBelow(slot, All);
        }

        _cursor = Store.Changes.Version;
    }

    private IEnumerable<int> Marked() =>
        Enumerable.Range(0, Store.SlotCapacity).Where(s => Store.DirtOf(s) != 0 || Store.DirtBelow(s) != 0).Order();

    private IEnumerable<int> Path(MutableNode node)
    {
        var path = new List<int>();
        for (int s = node.Slot; s >= 0; s = Store.FlatParent(s))
        {
            path.Add(s);
        }

        return path.Order();
    }

    private List<(ChangeKind, int, string?)> Read()
    {
        var all = new List<(ChangeKind, int, string?)>();
        while (Store.Changes.Read(ref _cursor, out Change c) == ChangeRead.Entry)
        {
            all.Add((c.Kind, c.Node.Slot, c.OldLength < 0 ? null : Store.Changes.OldValue(_cursor, c).ToString()));
        }

        return all;
    }

    [Fact]
    public void ATextChangeMarksOnlyItsPath()
    {
        MutableNode text = Id("leaf").FirstChild;
        CleanAll();

        text.SetData("y");

        Assert.Equal(Path(text), Marked());
        Assert.Equal(Dirt.Layout, Store.DirtOf(text.Slot));
        Assert.Equal(Dirt.None, Store.DirtOf(Id("branch").Slot));
        Assert.Equal([(ChangeKind.Text, text.Slot, null)], Read());
    }

    [Fact]
    public void AttributeChangesKeepTheOldValueAndDirtyNothing()
    {
        MutableNode leaf = Id("leaf");
        CleanAll();

        leaf.SetAttribute("class", "b");
        leaf.SetAttribute("title", "t");
        leaf.RemoveAttribute("title");

        Assert.Empty(Marked());
        Assert.Equal([(ChangeKind.Attribute, leaf.Slot, "a"), (ChangeKind.Attribute, leaf.Slot, null), (ChangeKind.Attribute, leaf.Slot, "t")], Read());
    }

    [Fact]
    public void AMoveIsARemovalAndAnInsertionAndCarriesDirt()
    {
        MutableNode leaf = Id("leaf"), to = Id("to"), branch = Id("branch");
        CleanAll();
        Store.Invalidate(leaf.FirstChild.Slot, Dirt.Paint);

        to.AppendChild(leaf);

        Assert.Equal([(ChangeKind.Removed, leaf.Slot, null), (ChangeKind.Inserted, leaf.Slot, null)], Read());
        Assert.Equal(Dirt.Boxes, Store.DirtOf(branch.Slot));
        Assert.Equal(Dirt.Boxes, Store.DirtOf(to.Slot));
        Assert.True(Store.DirtBelow(to.Slot).HasFlag(Dirt.Paint | Dirt.StyleSubtree));
    }

    [Fact]
    public void SlotAssignmentMovesDirtInTheFlatTree()
    {
        MutableNode host = Id("host"), slotted = Id("slotted");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode slot = _doc.CreateElement("slot");
        CleanAll();

        root.AppendChild(slot);

        Assert.Equal(slot.Slot, Store.FlatParent(slotted.Slot));
        Assert.Equal(Dirt.StyleSubtree, Store.DirtOf(slotted.Slot) & Dirt.StyleSubtree);
        Assert.True(Store.DirtOf(slot.Slot).HasFlag(Dirt.Boxes));
        Assert.True(Store.DirtBelow(slot.Slot).HasFlag(Dirt.StyleSubtree));
    }
}

// A tree built straight on the store: what the DOM implementation does when it appends.
internal static class StoreTree
{
    public static int NewSlot(this NodeStore store, byte kind, byte ns, Atom name)
    {
        int s = store.AllocateSlot();
        store.Kinds[s] = kind;
        store.Namespaces[s] = ns;
        store.Names[s] = name.Value - 1;
        store.Parents[s] = store.Firsts[s] = store.Lasts[s] = store.Nexts[s] = store.Prevs[s] = store.Auxes[s] = store.Owners[s] = -1;
        return s;
    }

    public static void AppendChild(this NodeStore store, int parent, int child)
    {
        store.Parents[child] = parent;
        int last = store.Lasts[parent];
        store.Prevs[child] = last;
        if (last < 0)
        {
            store.Firsts[parent] = child;
        }
        else
        {
            store.Nexts[last] = child;
        }

        store.Lasts[parent] = child;
        store.NoteInserted(child);
    }
}
