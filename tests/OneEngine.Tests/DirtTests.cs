using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneEngine.Tests;

public class DirtTests
{
    private const Dirt All = Dirt.Style | Dirt.StyleSubtree | Dirt.Boxes | Dirt.Layout | Dirt.Paint | Dirt.Accessibility;

    private readonly NodeStore _store = new();

    private int Add(int parent)
    {
        int node = _store.NewSlot(1, 0, default);
        _store.AppendChild(parent, node);
        return node;
    }

    // What a stage does when it is done with everything.
    private void CleanAll()
    {
        for (int slot = 0; slot < _store.SlotCapacity; slot++)
        {
            _store.Clean(slot, All);
            _store.CleanBelow(slot, All);
        }
    }

    private IEnumerable<int> Marked() =>
        Enumerable.Range(0, _store.SlotCapacity).Where(s => _store.DirtOf(s) != 0 || _store.DirtBelow(s) != 0);

    private List<(ChangeKind, int, int)> Read(ref long cursor)
    {
        var all = new List<(ChangeKind, int, int)>();
        while (_store.Changes.Read(ref cursor, out Change c) == ChangeRead.Entry)
        {
            all.Add((c.Kind, c.Node.Slot, c.Parent));
        }

        return all;
    }

    [Fact]
    public void AChangeToOneNodeMarksOnlyItsPath()
    {
        int root = Add(0);
        int branch = Add(root);
        int leaf = Add(branch);
        int other = Add(root);
        Add(other);
        for (int i = 0; i < 1000; i++)
        {
            Add(branch);
        }

        CleanAll();
        long cursor = _store.Changes.Version;
        _store.NoteText(leaf);

        Assert.Equal([0, root, branch, leaf], Marked());
        Assert.Equal(Dirt.Layout, _store.DirtOf(leaf));
        Assert.Equal(Dirt.None, _store.DirtOf(branch));
        Assert.Equal(Dirt.Layout, _store.DirtBelow(0));
        Assert.Equal([(ChangeKind.Text, leaf, -1)], Read(ref cursor));
    }

    // A subtree outside the tree keeps its dirt; putting it in (the second half of a move) shows it to the new ancestors.
    [Fact]
    public void AnInsertedSubtreeCarriesItsDirtToTheNewAncestors()
    {
        int to = Add(Add(0));
        int moved = _store.NewSlot(1, 0, default);
        int inner = Add(moved);
        CleanAll();
        _store.Invalidate(inner, Dirt.Paint);
        _store.Invalidate(moved, Dirt.Accessibility);
        long cursor = _store.Changes.Version;

        _store.AppendChild(to, moved);

        Assert.Equal([(ChangeKind.Inserted, moved, to)], Read(ref cursor));
        Assert.Equal(Dirt.Boxes, _store.DirtOf(to));
        Dirt carried = Dirt.Paint | Dirt.Accessibility | Dirt.StyleSubtree;
        Assert.Equal(carried, _store.DirtBelow(to) & carried);
        Assert.Equal(carried, _store.DirtBelow(0) & carried);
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
