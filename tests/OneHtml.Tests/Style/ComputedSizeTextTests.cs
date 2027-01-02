using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Computed sizes, gradients and resolutions as <c>getComputedStyle</c> writes them, at a font size of 40px.</summary>
public class ComputedSizeTextTests
{
    [Theory]
    [InlineData("border-radius:5em / 1px 2% 3px 4%", "border-top-left-radius", "200px 1px")]
    [InlineData("border-radius:5em / 1px 2% 3px 4%", "border-radius", "200px / 1px 2% 3px 4%")]
    [InlineData("border-top-left-radius:calc(-0.5em + 10px) 1em", "border-top-left-radius", "0px 40px")]
    [InlineData("border-image-outset:0 calc(0.5em + 10px) 3 calc(-0.5em + 10px)", "border-image-outset", "0 30px 3 0px")]
    [InlineData("background-size:calc(10px + 0.5em) calc(10px - 0.5em)", "background-size", "30px 0px")]
    [InlineData("background-size:2em 3%", "background-size", "80px 3%")]
    [InlineData("background-image:radial-gradient(circle calc(-0.5em + 10px) at calc(-1em + 10px) calc(-2em + 10px), red, blue)", "background-image", "radial-gradient(0px at -30px -70px, rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("background-image:radial-gradient(ellipse 50% 40em, red, blue)", "background-image", "radial-gradient(50% 1600px, rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("background-image:radial-gradient(circle, red, blue)", "background-image", "radial-gradient(circle, rgb(255, 0, 0), rgb(0, 0, 255))")]
    [InlineData("border-image-source:conic-gradient(from 2rad at 50% 50%, red, blue calc(270deg - 20deg))", "border-image-source", "conic-gradient(from 114.592deg, rgb(255, 0, 0), rgb(0, 0, 255) 250deg)")]
    [InlineData("background-image:image-set(linear-gradient(black, white) 1x)", "background-image", "image-set(linear-gradient(rgb(0, 0, 0), rgb(255, 255, 255)) 1dppx)")]
    [InlineData("animation-range-start:COVER 100%", "animation-range-start", "cover 100%")]
    public void IsTheAbsoluteValue(string declaration, string property, string computed)
    {
        Document document = Document.Parse("<!DOCTYPE html><div id=a style=\"font-size:40px;" + declaration + "\"></div>");
        Assert.Equal(computed, DocumentStyles.Create(document).GetStyle(document.GetElementById("a")).GetComputedValue(property));
    }
}
