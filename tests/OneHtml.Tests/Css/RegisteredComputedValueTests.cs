using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Computed values of registered properties whose declared value does not fit (Properties and Values API 1 sections 2.2 to 2.4).</summary>
public class RegisteredComputedValueTests
{
    // Registering does not affect the cascade: the later declaration wins at parse time and is invalid at computed-value time.
    [Theory]
    [InlineData("--c:rgb(2,2,2);--c:url(x)", "rgb(3, 3, 3)")]
    [InlineData("--c:rgb(2,2,2);--c:12px", "rgb(3, 3, 3)")]
    [InlineData("--c:12px;--c:rgb(2,2,2)", "rgb(2, 2, 2)")]
    public void AValueThatDoesNotMatchTheSyntaxStillWinsTheCascade(string declarations, string expected)
    {
        ComputedStyle style = Style("<style>@property --c{syntax:'<color>';initial-value:rgb(3,3,3);inherits:false}#t{"
            + declarations + ";color:var(--c)}</style><div id=t></div>");
        Assert.Equal(expected, style.GetComputedValue("color"));
        Assert.Equal(expected, style.GetComputedValue("--c"));
    }

    // With the universal syntax a failed var() leaves the guaranteed-invalid value, as for an unregistered property.
    [Theory]
    [InlineData("true", "--p:var(--undefined)")]
    [InlineData("false", "--p:var(--undefined)")]
    [InlineData("true", "--p:var(--q);--q:var(--p)")]
    public void AUniversalPropertyWithAFailedVarHasNoValue(string inherits, string declarations)
    {
        ComputedStyle style = Style("<style>@property --p{syntax:'*';initial-value:0px;inherits:" + inherits
            + "}</style><div style='--p:42px'><div id=t style='" + declarations + "'></div></div>");
        Assert.Equal(string.Empty, style.GetComputedValue("--p"));
    }

    private static ComputedStyle Style(string html)
    {
        Document doc = Document.Parse("<!DOCTYPE html>" + html);
        return DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions()).GetStyle(doc.GetElementById("t")!);
    }
}
