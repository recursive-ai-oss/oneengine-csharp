using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary><see cref="MutableNode.ParserScriptText"/>: from trusted-types/HTMLScriptElement-internal-slot and SVGScriptElement-internal-slot.</summary>
public class ParserScriptTextTests
{
    [Theory]
    [InlineData("<script>", "</script><script>b();</script>")]
    [InlineData("<svg><script>", "</script><script>b();</script></svg>")]
    public void A_script_changed_while_open_keeps_the_parsers_text(string open, string close)
    {
        var p = new IncrementalParser();
        Assert.Equal(ParserStatus.ScriptReady, p.Feed("<body><script>w</script>").Status);
        Assert.Equal(ParserStatus.NeedMoreInput, p.Write(open + "a();").Status);
        MutableNode script = p.Document.Root.QuerySelectorAll("script")[1];
        script.AppendChild(p.Document.CreateTextNode("/*byapi*/"));

        ParserResult first = p.Write(close);
        Assert.Equal(ParserStatus.ScriptReady, first.Status);
        Assert.Equal(script, first.Script);
        Assert.Equal("a();", first.Script.ParserScriptText);
        Assert.Equal("a();/*byapi*/", first.Script.TextContent);

        ParserResult second = p.Resume();
        Assert.Equal(ParserStatus.ScriptReady, second.Status);
        Assert.Equal("b();", second.Script.TextContent);
        Assert.Null(second.Script.ParserScriptText);
    }
}
