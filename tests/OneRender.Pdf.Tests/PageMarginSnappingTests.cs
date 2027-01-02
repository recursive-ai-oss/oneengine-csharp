using System.Text;
using OneRender.Pdf;
using OnePdf;

namespace OneRender.Pdf.Tests;

public class PageMarginSnappingTests
{
    private static byte[] Render(string html) =>
        HtmlPdf.ToPdf(html, new HtmlPdfOptions { Output = new PdfOutputOptions { Compress = false } });

    private static string Content(PdfDocument doc, int page) =>
        string.Concat(doc.Pages[page].ContentStreams.Select(c => Encoding.Latin1.GetString(c.GetDecodedBytes().Span)));

    // Where the 38 x 38 px square of a page stands on the sheet, in points: the page's matrix applied to the fill's rectangle.
    private static (double X, double Y) Square(string content)
    {
        string[] t = content.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        double N(int i) => double.Parse(t[i], System.Globalization.CultureInfo.InvariantCulture);
        int cm = Array.IndexOf(t, "cm");
        int re = Enumerable.Range(0, t.Length).First(i => t[i] == "re" && t[i - 1] == "38" && t[i - 2] == "38");
        return (N(cm - 2) + (0.75 * N(re - 4)), N(cm - 1) - (0.75 * N(re - 3)));
    }

    [Theory]
    [InlineData("1cm")]
    [InlineData("2cm")]
    [InlineData("3cm")]
    public void ABoxBehindAFractionalPageMarginLandsWhereTheSameOffsetAsPaddingPutsIt(string length)
    {
        const string Square38 = "<div style='width:38px;height:38px;background:red'></div>";
        byte[] margins = Render("<style>@page{size:600px 400px;margin:" + length + "}@page second{margin:0}body{margin:0}</style>"
            + Square38 + "<div style='page:second;padding:" + length + "'>" + Square38 + "</div>");
        byte[] padding = Render("<style>@page{size:600px 400px;margin:0}body{margin:0}</style><div style='padding:" + length + "'>" + Square38 + "</div>");

        using PdfDocument a = PdfDocument.Open(margins);
        using PdfDocument b = PdfDocument.Open(padding);
        (double X, double Y) expected = Square(Content(b, 0));
        Assert.Equal(expected.X, Square(Content(a, 0)).X, 3);
        Assert.Equal(expected.Y, Square(Content(a, 0)).Y, 3);
        Assert.Equal(expected.X, Square(Content(a, 1)).X, 3);
        Assert.Equal(expected.Y, Square(Content(a, 1)).Y, 3);
    }
}
