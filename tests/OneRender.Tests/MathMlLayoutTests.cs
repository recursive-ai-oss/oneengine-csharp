using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>MathML Core layout, and the styles a MathML element's children have by their place.</summary>
public class MathMlLayoutTests
{
    // What is asked holds with any font, so no font with a MATH table is needed.
    private static InteractivePage Math(string markup) => Ix.Page("<math display=block style='font-size:100px'>" + markup + "</math>", 600, 400);

    private static (InteractivePage, MutableDocument) Live(string markup)
    {
        MutableDocument document = MutableDocument.Parse(Ix.Head + "<math display=block style='font-size:100px'>" + markup + "</math></body></html>");
        return (InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 }), document);
    }

    private static Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    private static double Bottom(InteractivePage p, string id) => Box(p, id).Y + Box(p, id).Height;

    [Fact]
    public void ANumeratorIsAboveItsDenominator()
    {
        InteractivePage p = Math("<mfrac><mn id=a>1</mn><mn id=b>2</mn></mfrac>");

        Assert.True(Bottom(p, "a") <= Box(p, "b").Y);
    }

    [Fact]
    public void ASuperscriptIsSmallerRaisedAndAfterItsBase()
    {
        InteractivePage p = Math("<msup><mn id=a>1</mn><mn id=b>1</mn></msup>");
        Rect a = Box(p, "a"), b = Box(p, "b");

        Assert.True(b.Height < a.Height);
        Assert.True(b.Y < a.Y + ((a.Height - b.Height) / 2));
        Assert.True(b.X >= a.X + a.Width);
    }

    [Fact]
    public void AnUnderscriptIsBelowItsBaseAndAnOverscriptAbove()
    {
        InteractivePage p = Math("<munderover><mn id=a>1</mn><mn id=b>2</mn><mn id=c>3</mn></munderover>");

        Assert.True(Box(p, "b").Y >= Bottom(p, "a"));
        Assert.True(Bottom(p, "c") <= Box(p, "a").Y);
    }

    [Fact]
    public void TableCellsAreLaidOutInRowsAndColumns()
    {
        InteractivePage p = Math("<mtable><mtr><mtd id=a><mn>1</mn></mtd><mtd id=b><mn>2</mn></mtd></mtr><mtr><mtd id=c><mn>3</mn></mtd></mtr></mtable>");

        Assert.Equal(Box(p, "a").Y, Box(p, "b").Y);
        Assert.Equal(Box(p, "a").X, Box(p, "c").X);
        Assert.True(Box(p, "c").Y >= Bottom(p, "a"));
    }

    [Fact]
    public void AnAnnotationOfSemanticsIsNotShown()
    {
        InteractivePage p = Math("<semantics><mn>1</mn><annotation id=a>x^1</annotation></semantics>");

        Assert.Equal(0, Box(p, "a").Width);
    }

    [Fact]
    public void AnAccentSetLaterGivesTheScriptTheSizeOfTheBase()
    {
        (InteractivePage p, MutableDocument d) = Live("<mover id=o><mn id=a>1</mn><mn id=b>1</mn></mover>");
        Assert.True(Box(p, "b").Height < Box(p, "a").Height);

        d.Root.QuerySelector("#o")!.SetAttribute("accent", "true");

        Assert.Equal(Box(p, "a").Height, Box(p, "b").Height);
    }

    [Fact]
    public void AChildThatChangesPlaceTakesTheStylesOfTheNewOne()
    {
        (InteractivePage p, MutableDocument d) = Live("<msup id=o><mn id=a>1</mn><mn id=b>1</mn></msup>");
        double full = Box(p, "a").Height, script = Box(p, "b").Height;
        Assert.True(script < full);

        d.Root.QuerySelector("#o")!.RemoveChild(d.Root.QuerySelector("#a")!);

        Assert.Equal(full, Box(p, "b").Height);
    }

    [Fact]
    public void AnElementMathMlDoesNotKnowIsLaidOutAsARow()
    {
        InteractivePage p = Math("<mfenced><mn id=a>1</mn><mn id=b>1</mn></mfenced>");

        Assert.Equal(Box(p, "a").Y, Box(p, "b").Y);
        Assert.True(Box(p, "b").X >= Box(p, "a").X + Box(p, "a").Width);
    }

    [Fact]
    public void ATableCellLaysItsChildrenOutAsARow()
    {
        InteractivePage p = Math("<mtable><mtr><mtd><mn id=a>1</mn><mn id=b>1</mn></mtd></mtr></mtable>");

        Assert.Equal(Box(p, "a").Y, Box(p, "b").Y);
        Assert.True(Box(p, "b").X >= Box(p, "a").X + Box(p, "a").Width);
    }

    [Fact]
    public void DisplayContentsMakesNoBox()
    {
        InteractivePage p = Math("<mrow id=a style='display:contents'><mn>1</mn></mrow>");

        Assert.Equal(0, Box(p, "a").Width);
    }

    [Fact]
    public void AMathTableOfAnyBytesIsReadWithoutAFault()
    {
        var random = new System.Random(1);
        for (int round = 0; round < 3000; round++)
        {
            byte[] table = new byte[random.Next(0, 400)];
            random.NextBytes(table);

            // Small numbers, so that offsets and counts often point inside the table.
            for (int i = 0; round % 3 != 0 && i < table.Length; i += 2)
            {
                table[i] = 0;
            }

            if (table.Length > 1 && round % 2 == 0)
            {
                (table[0], table[1]) = (0, 1);
            }

            MathFont font = MathFont.Read(table);
            foreach (MathConstant constant in System.Enum.GetValues<MathConstant>())
            {
                font.TryGet(constant, out _);
            }

            for (int glyph = 0; glyph < 64; glyph++)
            {
                font.TryGetItalicsCorrection(glyph, out _);
                font.TryGetTopAccent(glyph, out _);
                font.Construction(glyph, vertical: true);
                font.Construction(glyph, vertical: false);
            }

            _ = font.MinConnectorOverlap;
        }
    }

    [Fact]
    public void AVariableShowsWhenNoFontHasItsItalicLetter()
    {
        InteractivePage p = Math("<mi id=a>x</mi>");

        Assert.True(Box(p, "a").Height > 20);
        Assert.True(Box(p, "a").Width > 20);
    }

    // MathML Core: float and clear have no effect on the children of a math element, but work where its display is block.
    [Theory]
    [InlineData("<mrow><mi id=a style='float:right'>a</mi><mi id=b style='clear:both'>b</mi></mrow>")]
    [InlineData("<mrow><mtext><span id=a style='float:right'>a</span></mtext><mi id=b>b</mi></mrow>")]
    [InlineData("<mfrac><mi id=a style='float:left'>a</mi><mi id=b style='float:right'>b</mi></mfrac>")]
    public void FloatAndClearDoNothingToTheChildrenOfMathElements(string markup)
    {
        InteractivePage floated = Math(markup);
        InteractivePage plain = Math(markup.Replace("style='float:right'", "").Replace("style='float:left'", "").Replace("style='clear:both'", ""));
        Assert.Equal(Box(plain, "a"), Box(floated, "a"));
        Assert.Equal(Box(plain, "b"), Box(floated, "b"));
    }

    [Fact]
    public void FloatWorksInAMathMlElementWithDisplayBlock()
    {
        InteractivePage p = Math("<mrow style='display:block'><mspace id=a style='display:inline-block;width:50px;height:50px'/><mspace id=b style='float:left;display:inline-block;width:100px;height:100px'/></mrow>");
        Assert.True(Box(p, "b").X < Box(p, "a").X);
    }
}
