using Xunit;

namespace OneRender.Pdf.Tests;

/// <summary>-webkit-text-stroke in PDF output: the text is written once by the run that shows it.</summary>
public class TextStrokePdfTests
{
    [Theory]
    [InlineData("color:blue")]
    [InlineData("-webkit-text-fill-color:transparent")]
    public void StrokedTextStaysExtractable(string fill)
    {
        byte[] pdf = HtmlPdf.ToPdf("<p style='font-size:40px;-webkit-text-stroke:2px red;" + fill + "'>Stroked</p>");
        Assert.Contains("Stroked", Support.AllText(pdf), StringComparison.Ordinal);
    }
}
