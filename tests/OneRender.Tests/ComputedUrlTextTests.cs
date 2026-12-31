using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A computed <c>url()</c> is a CSS string (CSSOM "serialize a URL"): a quote in the address is escaped, not percent encoded.</summary>
public class ComputedUrlTextTests
{
    [Theory]
    [InlineData("background-image")]
    [InlineData("list-style-image")]
    [InlineData("filter")]
    public void AQuoteInAnAddressIsEscaped(string property)
    {
        using InteractivePage page = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><style>#a{" + property + ":url('data:image/svg+xml,<svg a=\"b\"/>')}</style><div id=a></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));

        Assert.Equal("url(\"data:image/svg+xml,<svg a=\\\"b\\\"/>\")", page.GetResolvedValue(page.MutableDocument!.GetElementById("a"), property));
    }
}
