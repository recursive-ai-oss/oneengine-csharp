using System;
using System.Buffers.Binary;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Text;
using OneFont;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An <c>@font-face</c> rule loads one face of a font collection (CSS Fonts 4 section 4.3.2).</summary>
public class FontCollectionWebFontTests
{
    [Fact]
    public void TheUrlFragmentNamesTheFace()
    {
        byte[] sans = Face("Liberation Sans"), mono = Face("Liberation Mono");
        byte[] collection = Collection(sans, mono);
        string monoName = FontFace.Load(mono, 0).PostScriptName!;
        string css = "@font-face{font-family:first;src:url(c.ttc) format('collection')}"
            + "@font-face{font-family:named;src:url(c.ttc#" + monoName + ")}"
            + "@font-face{font-family:missing;src:url(c.ttc#NoSuchFace)}"
            + "span{font-size:20px}";
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { BaseUrl = "https://example.test/", StylesheetBytes = _ => collection };
        var document = MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style>"
            + "<span id=a style='font-family:first'>iiiii</span><br><span id=b style='font-family:named'>iiiii</span><br>"
            + "<span id=c style='font-family:missing, monospace'>iiiii</span>");
        InteractivePage page = InteractivePage.Create(document, options);
        double Width(string id) => page.Layout.GetBoundingClientRect(Ix.Id(page, id)).Width;

        Assert.InRange(Width("a"), 20, 25);   // the first face, proportional
        Assert.InRange(Width("b"), 59, 61);   // the named face, 0.6em a letter
        Assert.InRange(Width("c"), 59, 61);   // no such face: the next family
    }

    private static byte[] Face(string family) => OneRender.Fonts.DefaultFonts.Faces.First(f => f.Family == family).ReadAllBytes();

    // A version 1.0 collection: the header, then each font whole, its table offsets moved to where it now starts.
    private static byte[] Collection(params byte[][] fonts)
    {
        int header = 12 + 4 * fonts.Length;
        var result = new byte[header + fonts.Sum(f => (f.Length + 3) & ~3)];
        "ttcf"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), fonts.Length);
        int at = header;
        for (int i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 4 * i), at);
            fonts[i].CopyTo(result, at);
            int tables = BinaryPrimitives.ReadUInt16BigEndian(fonts[i].AsSpan(4));
            for (int t = 0; t < tables; t++)
            {
                Span<byte> offset = result.AsSpan(at + 12 + 16 * t + 8, 4);
                BinaryPrimitives.WriteInt32BigEndian(offset, BinaryPrimitives.ReadInt32BigEndian(offset) + at);
            }

            at += (fonts[i].Length + 3) & ~3;
        }

        return result;
    }
}
