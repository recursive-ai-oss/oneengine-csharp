using System.Text;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

public class LargeFeedTests
{
    // A document given whole is decoded in pieces: characters and newlines that lie over a piece's end come out as from the string.
    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16le")]
    public void BytesFedAtOnceParseAsTheTextDoes(string label)
    {
        var html = new StringBuilder("<!DOCTYPE html><body>");
        for (int i = 0; i < 6000; i++)
        {
            html.Append("<p title=\"\u00e9\u20ac\">\ud83d\ude00 a\u00fc\u4e2d\r\nb").Append(new string('x', i % 7)).Append("</p>\r\n");
        }

        string text = html.ToString();
        Encoding encoding = label == "utf-8" ? Encoding.UTF8 : Encoding.Unicode;
        for (int lead = 0; lead < 4; lead++)
        {
            string shifted = new string(' ', lead) + text;
            var fromText = new IncrementalParser(new IncrementalParserOptions { ScriptingEnabled = false });
            fromText.Feed(shifted);
            fromText.End();
            var fromBytes = new IncrementalParser(new IncrementalParserOptions { ScriptingEnabled = false, ContentType = "text/html; charset=" + label });
            fromBytes.Feed(encoding.GetBytes(shifted));
            fromBytes.End();
            Assert.Equal(fromText.Document.DocumentElement.SerializeToXml(), fromBytes.Document.DocumentElement.SerializeToXml());
        }
    }
}
