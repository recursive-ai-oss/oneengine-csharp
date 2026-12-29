using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

public class DuplicateAttributeFlagTests
{
    private const string Page = "<!DOCTYPE html><p id=a x x nonce=n></p><p id=b nonce=n></p><div id=c A=1 a=2></div>";

    [Fact]
    public void AnElementKeepsThatItsStartTagNamedAnAttributeTwice()
    {
        Document parsed = Document.Parse(Page);
        Assert.True(parsed.GetElementById("a").HadDuplicateAttributes);
        Assert.False(parsed.GetElementById("b").HadDuplicateAttributes);

        var live = new IncrementalParser(new IncrementalParserOptions { ScriptingEnabled = false });
        live.Feed(Page);
        live.End();
        foreach (MutableDocument d in new[] { MutableDocument.Parse(Page), live.Document })
        {
            Assert.True(d.GetElementById("a").HadDuplicateAttributes);
            Assert.False(d.GetElementById("b").HadDuplicateAttributes);
            Assert.True(d.GetElementById("c").HadDuplicateAttributes);
        }

        // The flag travels to the snapshot a page renders from.
        MutableDocument drawn = MutableDocument.Parse(Page);
        WorkingSnapshot snapshot = drawn.Snapshot();
        Assert.True(snapshot.ToNode(drawn.GetElementById("a")).HadDuplicateAttributes);

        MutableDocument set = MutableDocument.Parse("<div id=h></div>");
        set.GetElementById("h").SetInnerHtml("<p id=p x x></p>");
        Assert.True(set.GetElementById("p").HadDuplicateAttributes);
        Assert.True(set.GetElementById("p").CloneNode(false).HadDuplicateAttributes);
    }
}
