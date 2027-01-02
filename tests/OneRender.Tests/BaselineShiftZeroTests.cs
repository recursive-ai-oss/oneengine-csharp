using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Inline 3 section 4: baseline-shift moves a box from the baseline vertical-align chose; a shift of zero leaves it there.</summary>
public class BaselineShiftZeroTests
{
    [Theory]
    [InlineData("text-bottom")]
    [InlineData("text-top")]
    [InlineData("middle")]
    public void AZeroShiftKeepsTheAlignmentKeyword(string keyword)
    {
        string Box(string extra)
        {
            InteractivePage p = Ix.Page("<div style='font-size:40px'>x<span id=a style='display:inline-block;width:10px;height:10px;vertical-align:" + keyword + extra + "'></span></div>");
            return p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        Assert.Equal(Box(""), Box(";baseline-shift:0px"));
    }
}
