using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>HTML section 3.2.6.2: a content-language meta element sets the language of every element without one of its own.</summary>
public class MetaLanguageFlushTests
{
    [Fact]
    public void AnEditOfTheLanguagePragmaRestylesByLanguage()
    {
        MutableDocument document = MutableDocument.Parse(
            "<!DOCTYPE html><head><meta http-equiv=content-language content=en><style>div{height:10px}div:lang(fr){height:50px}</style></head><body><div id=d></div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableNode meta = document.Root.GetElementsByTagName("meta")[0];
        MutableNode d = document.Root.GetElementsByTagName("div")[0];
        double Height() => page.Layout.GetBoundingClientRect(page.NodeOf(d)).Height;
        Assert.Equal(10, Height());

        meta.SetAttribute("content", "fr");
        Assert.Equal(50, Height());

        meta.SetAttribute("http-equiv", "x-other");
        Assert.Equal(10, Height());

        meta.SetAttribute("http-equiv", "content-language");
        Assert.Equal(50, Height());
    }
}
