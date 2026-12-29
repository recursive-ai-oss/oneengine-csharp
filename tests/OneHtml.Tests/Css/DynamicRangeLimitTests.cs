using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>dynamic-range-limit-mix() (CSS Color HDR 1 section 3).</summary>
public class DynamicRangeLimitTests
{
    private static bool Supported(string value) => DeclarationSupport.IsSupported("dynamic-range-limit", CssTree.ParseComponentValueList(value).Values);

    [Theory]
    [InlineData("standard")]
    [InlineData("constrained")]
    [InlineData("dynamic-range-limit-mix(no-limit 99%, standard 99%, constrained 10%)")]
    [InlineData("dynamic-range-limit-mix(dynamic-range-limit-mix(constrained 90%, no-limit 10%) 1%, no-limit 80%)")]
    [InlineData("dynamic-range-limit-mix(standard calc(50% * sign(10em - 1px)), constrained 50%)")]
    public void IsValid(string value) => Assert.True(Supported(value));

    [Theory]
    [InlineData("hdr")]
    [InlineData("dynamic-range-limit-mix(no-limit 80%, standard 20%, )")]
    [InlineData("dynamic-range-limit-mix(no-limit, standard 20%)")]
    [InlineData("dynamic-range-limit-mix(no-limit 1%)")]
    [InlineData("dynamic-range-limit-mix(no-limit 101%, standard 1%)")]
    [InlineData("dynamic-range-limit-mix(no-limit 0%, standard 0%)")]
    [InlineData("dynamic-range-limit-mix(dynamic-range-limit-mix(no-limit 1%, standard 2%) 3%, dynamic-range-limit-mix(constrained 0%, no-limit 0%) 6%)")]
    public void IsInvalid(string value) => Assert.False(Supported(value));

    [Fact]
    public void DeeplyNestedMixesAreRefused()
    {
        string value = "standard";
        for (int i = 0; i < 2000; i++)
        {
            value = "dynamic-range-limit-mix(" + value + " 1%, standard 1%)";
        }

        Assert.False(Supported(value));
    }

    [Theory]
    [InlineData("dynamic-range-limit-mix(no-limit 100%, standard 0%)", "no-limit")]
    [InlineData("dynamic-range-limit-mix(no-limit 80%, standard 60%, constrained 60%)", "dynamic-range-limit-mix(standard 30%, constrained 30%, no-limit 40%)")]
    [InlineData("dynamic-range-limit-mix(dynamic-range-limit-mix(standard 10%, no-limit 30%) 20%, standard 80%)", "dynamic-range-limit-mix(standard 85%, no-limit 15%)")]
    public void Computes(string value, string expected)
    {
        Assert.True(DynamicRangeLimit.TryParse(value, out DynamicRangeLimit limit));
        Assert.Equal(expected, limit.ToString());
    }
}
