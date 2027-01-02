using System.Collections.Generic;
using System.Text;
using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>A link is fetched when it is inserted (HTML, the link element): one ahead of the first base element resolves against the document's address.</summary>
public class LinkAheadOfBaseTests
{
    [Theory]
    [InlineData("<link rel=stylesheet href=s.css><base href='http://b.test/x/'>", "http://a.test/d/s.css")]
    [InlineData("<link rel=stylesheet href=s.css><base href='sub/'>", "http://a.test/d/s.css")]
    [InlineData("<base href='http://b.test/x/'><link rel=stylesheet href=s.css>", "http://b.test/x/s.css")]
    [InlineData("<base href='sub/'><link rel=stylesheet href=s.css>", "http://a.test/d/sub/s.css")]
    public void TheSheetIsAskedForWhereTheLinkWasInserted(string head, string expected)
    {
        var asked = new List<string>();
        HtmlRender.ToImage("<!DOCTYPE html>" + head + "<p>x</p>", new HtmlRenderOptions
        {
            Width = 100,
            Height = 100,
            BaseUrl = "http://a.test/d/page",
            Resources = url =>
            {
                asked.Add(url);
                return Encoding.UTF8.GetBytes("p{color:red}");
            },
        });
        Assert.Equal([expected], asked);
    }
}
