using System;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>
/// A script puts the common ancestor inside the furthest block before the adoption agency moves that block there (HTML 13.2.6.4.7).
/// The move would make a node its own host-including ancestor, so the block is taken from where it is and not inserted.
/// </summary>
public class AdoptionAgencyCycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_furthest_block_is_dropped(bool throughTemplateContents)
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><body>");
        var input = new DocumentInput(doc, new IncrementalParserOptions { ScriptingEnabled = true });
        input.Open();
        Assert.Equal(ParserStatus.ScriptReady, input.Write("<body><div id=ca><b><p id=fb><script></script>".AsSpan()).Status);
        MutableNode body = doc.Root.QuerySelector("body"), ca = doc.Root.QuerySelector("#ca"), fb = doc.Root.QuerySelector("#fb");
        body.AppendChild(fb);
        if (throughTemplateContents)
        {
            MutableNode template = doc.CreateElement("template");
            fb.AppendChild(template);
            template.TemplateContent.AppendChild(ca);
        }
        else
        {
            fb.AppendChild(ca);
        }

        input.ActiveParser!.Resume();
        input.Write("</b></div>".AsSpan());

        Assert.Equal(string.Empty, body.GetHtml());
        Assert.True(fb.Parent.IsNull);
    }
}
