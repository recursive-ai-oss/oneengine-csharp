using System;
using System.Collections.Generic;
using OneRender.Image;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A host with lookups of its own is not asked for a dangling address, whatever attribute or style names it.</summary>
public class DanglingHostTests
{
    // Records what it is asked for. As a host does, it takes an img element's source from its srcset.
    private sealed class Host : IImageSource, IResourceResolver
    {
        public readonly List<string> Asked = [];

        private bool Note(ReadOnlySpan<char> address)
        {
            Asked.Add(address.ToString());
            return false;
        }

        public bool TryGetImage(string address, out ImageInfo image)
        {
            image = default;
            return Note(address);
        }

        public bool TryGetImageRatio(string address, out double ratio)
        {
            ratio = 0;
            return Note(address);
        }

        public bool TryGetElementSource(Node element, out string address)
        {
            string? srcset = element.LocalName == "img" ? element.GetAttribute("srcset") : null;
            address = srcset is null ? string.Empty : srcset[..srcset.LastIndexOf(' ')];
            return srcset is not null;
        }

        public bool AllowsEmbeddedResource(Node element, string address)
        {
            Note(address);
            return true;
        }

        public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
        {
            width = height = 0;
            return Note(source);
        }

        public bool TryGetNaturalRatio(ReplacedKind kind, ReadOnlySpan<char> source, out double ratio)
        {
            ratio = 0;
            return Note(source);
        }

        public bool TryGetImageAlpha(ReadOnlySpan<char> address, out int width, out int height, out ReadOnlyMemory<byte> alpha)
        {
            width = height = 0;
            alpha = default;
            return Note(address);
        }

        public bool TryGetSvg(string address, out string? svg)
        {
            svg = null;
            return Note(address);
        }

        public bool TryGetDocument(string address, out string? html)
        {
            html = null;
            return Note(address);
        }
    }

    private static List<string> Asked(string html)
    {
        var host = new Host();
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html>" + html, new HtmlPageOptions(FontProviders.CreateDefault())
        {
            ViewportWidth = 200,
            ViewportHeight = 200,
            BaseUrl = "http://a.test/page",
            Images = host,
            Replaced = host,
        });
        page.Paint(new DisplayList());
        return host.Asked;
    }

    // X stands where the address goes.
    [Theory]
    [InlineData("<img src='X'>")]
    [InlineData("<img src='X' width=10 height=10 style='image-orientation:none'>")]
    [InlineData("<img srcset='X 1x'>")]
    [InlineData("<video poster='X'></video>")]
    [InlineData("<input type=image src='X'>")]
    [InlineData("<object data='X'></object>")]
    [InlineData("<embed src='X'>")]
    [InlineData("<embed src='X' type=image/png width=10 height=10>")]
    [InlineData("<iframe src='X'></iframe>")]
    [InlineData("<svg width=10 height=10><image width=5 height=5 href='X'/></svg>")]
    [InlineData("<svg width=10 height=10><use href='X#f'/></svg>")]
    [InlineData("<svg width=10 height=10><mask id=m><image width=5 height=5 href='X'/></mask><rect width=5 height=5 mask='url(#m)'/></svg>")]
    [InlineData("<style>div{width:10px;height:10px;mask-image:url('X')}</style><div>x</div>")]
    [InlineData("<style>div::before{content:url('X')}</style><div></div>")]
    public void AMarkupAddressDoesNotReachTheHost(string html)
    {
        string bare = html.Contains("<style>", StringComparison.Ordinal) ? "/i?\\a <y" : "/i?\n<y";
        Assert.DoesNotContain(Asked(html.Replace("X", bare, StringComparison.Ordinal)), a => a.Contains('<') || a.Contains("%3C", StringComparison.Ordinal));

        // The same place does ask for an address without the line break.
        Assert.Contains(Asked(html.Replace("X", "/plain", StringComparison.Ordinal)), a => a.EndsWith("/plain", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\n\t/a<b\r\n", false)]
    [InlineData(" \t<\n", false)]
    [InlineData("/a&NewLine;&lt;b", false)]
    [InlineData("/a\n<b\n", true)]
    public void LineBreaksAtTheEndsAreNotPartOfTheAddress(string written, bool dangling) =>
        Assert.Equal(dangling, ResourceAddress.IsDangling(written, "http://a.test/"));

    [Theory]
    [InlineData("/a&NewLine;&lt;b")]
    [InlineData("/a&Tab;&lt;b")]
    [InlineData("/a&#10;&#60;b")]
    public void ReferencesAreReadInMarkup(string value) => Assert.True(ResourceAddress.IsDanglingInMarkup(value, "http://a.test/"));
}
