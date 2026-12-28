using Xunit;

namespace RecursiveAI.OneEngine.Tests;

public class ChangeRecordTests
{
    private static Change Text(int slot) => new(ChangeKind.Text, new NodeId(slot, 1));

    [Fact]
    public void EachReaderReadsOnFromItsOwnCursor()
    {
        var record = new ChangeRecord();
        long early = record.Version;
        record.Append(Text(1));
        long late = record.Version;
        record.Append(Text(2));

        Assert.Equal(ChangeRead.Entry, record.Read(ref early, out Change c));
        Assert.Equal(1, c.Node.Slot);
        Assert.Equal(ChangeRead.Entry, record.Read(ref late, out c));
        Assert.Equal(2, c.Node.Slot);
        Assert.Equal(ChangeRead.End, record.Read(ref late, out _));
        Assert.Equal(ChangeRead.Entry, record.Read(ref early, out c));
        Assert.Equal(2, c.Node.Slot);
        Assert.Equal(record.Version, early);
    }

    [Fact]
    public void OldValuesTellAbsentFromEmpty()
    {
        var record = new ChangeRecord();
        long cursor = record.Version;
        record.Append(new Change(ChangeKind.Attribute, default), "before", existed: true);
        record.Append(new Change(ChangeKind.Attribute, default), "", existed: true);
        record.Append(new Change(ChangeKind.Attribute, default));

        record.Read(ref cursor, out Change c);
        Assert.Equal("before", record.OldValue(cursor, c).ToString());
        record.Read(ref cursor, out c);
        Assert.Equal(0, c.OldLength);
        record.Read(ref cursor, out c);
        Assert.Equal(-1, c.OldLength);
    }

    // Segments are reused: every entry still held reads back as written, and a reader further behind is told it lost some.
    [Fact]
    public void AReaderTooFarBehindIsToldAndOthersReadWhatWasWritten()
    {
        var record = new ChangeRecord();
        long sleeper = record.Version;
        long keeper = record.Version;
        for (int i = 0; i < 100_000; i++)
        {
            string old = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            record.Append(new Change(ChangeKind.Attribute, new NodeId(i, 1)), old, existed: true);
            if (i % 1000 == 999)
            {
                while (record.Read(ref keeper, out Change c) == ChangeRead.Entry)
                {
                    Assert.Equal(c.Node.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture), record.OldValue(keeper, c).ToString());
                }

                Assert.Equal(i + 1, keeper);
            }
        }

        Assert.Equal(ChangeRead.Lost, record.Read(ref sleeper, out _));
        Assert.Equal(record.Version, sleeper);
        Assert.Equal(ChangeRead.End, record.Read(ref sleeper, out _));
    }
}
