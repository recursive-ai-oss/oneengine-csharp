using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Counter style names are tree-scoped (CSS Counter Styles 3 section 3, CSS Scoping 1).</summary>
public class CounterStyleScopeTests
{
    private const string Foo = "@counter-style foo{system:cyclic;symbols:A B C}";

    private static byte[] Render(string html) =>
        HtmlRender.ToImage("<!DOCTYPE html><style>li{list-style-position:inside}</style>" + html, new HtmlRenderOptions { Width = 200, Height = 120 }).Pixels;

    private static string Shadow(string style, string type) =>
        "<div><template shadowrootmode=open><style>" + style + "li{list-style-position:inside}</style><ol style='list-style-type:" + type + "'><li></li><li></li></ol></template></div>";

    [Theory]
    // The tree's own rule shadows the one around it; a rule of the document is still seen, and falls back to the document's names.
    [InlineData("@counter-style foo{system:cyclic;symbols:X Y}", "foo", "XY")]
    [InlineData("@counter-style foo{system:cyclic;symbols:X Y}", "bar", "AB")]
    [InlineData("@counter-style foo{system:cyclic;symbols:X Y}@counter-style baz{system:fixed 4;symbols:G;fallback:foo}", "baz", "XY")]
    [InlineData("@counter-style mine{system:cyclic;symbols:M N}", "mine", "MN")]
    public void AShadowTreeSeesItsOwnCounterStylesFirst(string style, string type, string symbols)
    {
        string document = "<style>" + Foo + "@counter-style bar{system:fixed 4;symbols:D;fallback:foo}</style>";
        string expected = "<ol><li style='list-style-type:\"" + symbols[0] + ". \"'></li><li style='list-style-type:\"" + symbols[1] + ". \"'></li></ol>";
        Assert.Equal(Render(expected), Render(document + Shadow(style, type)));
    }

    // A name is looked up from the tree that wrote it (CSS Scoping 1 section 3.4): the document's ::part() rule names the document's style.
    [Fact]
    public void AStyleNamedByAPartRuleIsTheOneOfTheRulesTree()
    {
        string document = "<style>" + Foo + "div::part(list){list-style-type:foo}</style>";
        string shadow = "<div><template shadowrootmode=open><style>@counter-style foo{system:cyclic;symbols:X Y}li{list-style-position:inside}</style><ol part=list><li></li><li></li></ol></template></div>";
        string expected = "<ol><li style='list-style-type:\"A. \"'></li><li style='list-style-type:\"B. \"'></li></ol>";
        Assert.Equal(Render(expected), Render(document + shadow));
    }

    [Fact]
    public void ALivePageKeepsTheStylesOfAShadowTreeThroughChanges()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{font:14px Liberation Sans}li{list-style-position:inside}" + Foo + "</style><ol id=list style='list-style-type:foo'><li></li></ol>"
            + Shadow("@counter-style foo{system:cyclic;symbols:X Y}", "foo"));
        InteractivePage page = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        StructuralEditEqualityTests.AssertSameAsFresh(page, md, "load");
        StructuralEditEqualityTests.Find(md, "list").AppendChild(md.CreateElement("li"));
        StructuralEditEqualityTests.AssertSameAsFresh(page, md, "item added");
    }
}
