using System;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>What a host sees of the input ahead of a script it waits for (<see cref="IncrementalParser.GetUnreadInput"/>).</summary>
public class UnreadInputTests
{
    private static (string Text, int Written, long Offset) Unread(IncrementalParser parser)
    {
        ReadOnlySpan<char> span = parser.GetUnreadInput(out int written, out long offset);
        return (span.ToString(), written, offset);
    }

    private const string Head = "<script></script>";

    [Fact]
    public void It_is_what_follows_the_script_and_grows_with_what_is_fed_while_the_script_blocks()
    {
        var p = new IncrementalParser();
        Assert.Equal(("", 0, 0L), Unread(p));
        Assert.Equal(ParserStatus.ScriptReady, p.Feed((Head + "<img><p").AsSpan()).Status);
        Assert.Equal(("<img><p", 0, 17L), Unread(p));
        p.PendingParsingBlockingScript = true;
        p.Feed(">more".AsSpan());
        Assert.Equal(("<img><p>more", 0, 17L), Unread(p));
        p.Resume();
        Assert.Equal(("", 0, 29L), Unread(p));
    }

    [Fact]
    public void Input_fed_while_a_script_blocks_is_read_even_when_the_end_follows()
    {
        var p = new IncrementalParser();
        p.Feed((Head + "<img>").AsSpan());
        p.PendingParsingBlockingScript = true;
        p.Feed("<p>last".AsSpan());
        p.Resume();
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        Assert.Contains("\"last\"", ParserDriver.Dump(p));
    }

    [Fact]
    public void Newlines_are_counted_once_however_the_input_was_split()
    {
        var p = new IncrementalParser();
        p.Feed("a\r".AsSpan());
        p.Feed(("\nb\r\n" + Head + "c\r").AsSpan());
        p.Feed("\nd".AsSpan());

        // "a\nb\n" and the script come before.
        Assert.Equal(("c\nd", 0, 21L), Unread(p));
    }

    [Fact]
    public void Bytes_in_small_pieces_give_decoded_text_without_the_byte_order_mark()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Head + "é€𝄞<br>")];
        var p = new IncrementalParser();
        foreach (byte b in bytes)
        {
            p.Feed([b]);
        }

        Assert.Equal(("é€𝄞<br>", 0, 17L), Unread(p));
    }

    [Fact]
    public void The_offset_holds_when_the_buffer_drops_what_was_read()
    {
        var p = new IncrementalParser();
        long fed = 0;
        void Feed(string text)
        {
            fed += text.Length;
            p.Feed(text.AsSpan());
        }

        for (int i = 0; i < 200; i++)
        {
            Feed("<p>" + new string('x', 100) + "</p>");
        }

        Feed(Head + "<i>");
        for (int i = 0; i < 100; i++)
        {
            Feed(new string('y', 997));
        }

        (string text, int written, long offset) = Unread(p);
        Assert.Equal(0, written);
        Assert.Equal(fed, offset + text.Length);
        Assert.Equal(3 + 99_700, text.Length);
    }

    [Fact]
    public void Written_text_comes_first_also_when_writes_are_nested()
    {
        var p = new IncrementalParser();
        p.Feed((Head + "<img>").AsSpan());

        // The first script writes a second one, which writes in turn.
        Assert.Equal(ParserStatus.ScriptReady, p.Write("<script></script><b>").Status);
        Assert.Equal(("<b><img>", 3, 17L), Unread(p));
        p.Write("<i>");
        Assert.Equal(("<b><img>", 3, 17L), Unread(p));
        p.PendingParsingBlockingScript = true;
        p.Write("<u>");
        Assert.Equal(("<u><b><img>", 6, 17L), Unread(p));
        p.Resume();
        p.Resume();
        Assert.Equal(("", 0, 22L), Unread(p));
    }

    [Fact]
    public void A_document_a_script_created_has_written_text_only()
    {
        var document = MutableDocument.CreateHtmlDocument();
        var input = new DocumentInput(document);
        input.Write("<script></script><img>");
        Assert.Equal(("<img>", 5, 0L), Unread(input.ActiveParser!));
    }

    [Fact]
    public void It_is_empty_after_the_end_and_after_abort()
    {
        var ended = new IncrementalParser();
        ended.Feed("<p>".AsSpan());
        Assert.Equal(ParserStatus.EndOfDocument, ended.End().Status);
        Assert.Equal(("", 0), (Unread(ended).Text, Unread(ended).Written));

        var aborted = new IncrementalParser();
        aborted.Feed((Head + "<img>").AsSpan());
        aborted.Abort();
        Assert.Equal(("", 0), (Unread(aborted).Text, Unread(aborted).Written));
    }
}
