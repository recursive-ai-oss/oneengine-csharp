using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A renderer's own default sheets are gathered and indexed once, with the user-agent sheet's, for every document.</summary>
public sealed class SharedEngineSheetTests
{
    private static Stylesheet Engine(string css)
    {
        Stylesheet sheet = Stylesheet.Parse(css);
        sheet.EngineOwned = true;
        return sheet;
    }

    private static readonly Stylesheet Own = Engine("body { margin: 3px; color: blue } @media print { body { margin: 5px } } p::before { content: 'x' }");

    private static DocumentStyles Styles(string html, params Stylesheet[] sheets) =>
        DocumentStyles.Create(Document.Parse(html), null, new StyleSourceOptions { UserSheets = sheets });

    private static string Body(DocumentStyles styles, string property) =>
        styles.GetStyle(styles.Document.Root.QuerySelector("body")).GetPropertyValue(property);

    [Fact]
    public void DocumentsShareTheRulesAndTheHostsSheetsStillFollowThem()
    {
        DocumentStyles first = Styles("<!doctype html><p>a", Own);
        DocumentStyles second = Styles("<!doctype html><p>b", Own, Stylesheet.Parse("body { color: red }"));
        Assert.NotNull(first.Database.Shared);
        Assert.Same(first.Database.Shared, second.Database.Shared);
        Assert.Equal("3px", Body(first, "margin-top"));
        Assert.Equal("blue", Body(first, "color"));
        Assert.Equal("red", Body(second, "color"));
        Assert.Equal(first.Sheets.Count + 1, second.Sheets.Count);
        Assert.NotSame(first.Database.Shared, Styles("<p>quirks", Own).Database.Shared);
    }

    [Fact]
    public void AMediaConditionOfASharedSheetIsAnsweredForEachDocument()
    {
        DocumentStyles screen = Styles("<!doctype html><p>a", Own);
        DocumentStyles print = screen.WithContext(screen.Context with { Media = screen.Context.Media with { Type = MediaType.Print } });
        Assert.Equal("5px", Body(print, "margin-top"));
        Assert.Equal("3px", Body(print.WithContext(screen.Context), "margin-top"));
        Assert.Equal("3px", Body(Styles("<!doctype html><p>c", Own), "margin-top"));
    }
}
