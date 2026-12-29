namespace OneRender.Painting;

/// <summary>
/// The box of one element of an inline <c>&lt;svg&gt;</c>, as an <see cref="ISvgGeometry"/> measured it.
/// </summary>
/// <param name="Element">The element's place in the document, counting every element in document order with the root <c>svg</c> as 0.</param>
/// <param name="Name">The element's local name, which the engine checks against its own count before it trusts the box.</param>
/// <param name="X">Left edge in CSS px from the left of the svg's content box.</param>
/// <param name="Y">Top edge in CSS px from the top of the svg's content box.</param>
/// <param name="Width">Width in CSS px.</param>
/// <param name="Height">Height in CSS px.</param>
public readonly record struct SvgElementRect(int Element, string Name, double X, double Y, double Width, double Height);

/// <summary>
/// Where one addressable character of an svg text element was laid out, in the user space of its <c>text</c> element (SVG 2 section 11,
/// the values the text content methods of the SVG DOM report).
/// </summary>
/// <param name="StartX">Where the character's advance starts on its baseline, in reading order.</param>
/// <param name="StartY">The vertical position of that point.</param>
/// <param name="EndX">Where its advance ends.</param>
/// <param name="EndY">The vertical position of that point.</param>
/// <param name="Rotation">The clockwise rotation of the glyph in degrees.</param>
/// <param name="Ascent">The font's ascent above the baseline.</param>
/// <param name="Descent">The font's descent below the baseline.</param>
/// <param name="Rendered">False for a character that is not drawn, such as one past the end of its path.</param>
public readonly record struct SvgCharacterGeometry(
    double StartX, double StartY, double EndX, double EndY, double Rotation, double Ascent, double Descent, bool Rendered);

/// <summary>
/// Measures the elements of an inline <c>&lt;svg&gt;</c> with the same code that draws it, so a box the page reports for an element inside
/// an svg (<c>getBoundingClientRect</c>, <see cref="HtmlPage.ElementBoxes(System.Threading.CancellationToken)"/>) is the one the picture shows,
/// text included. The image package supplies one; without one the engine estimates the boxes from the shapes' geometry and the width
/// of text from the font size.
/// </summary>
public interface ISvgGeometry
{
    /// <summary>Measures the elements of an svg document drawn into a content box.</summary>
    /// <param name="markup">The svg document as the engine serializes it for drawing.</param>
    /// <param name="width">Width of the content box in CSS px.</param>
    /// <param name="height">Height of the content box in CSS px.</param>
    /// <param name="into">Receives the boxes of the elements that have one, in document order. Elements that draw nothing are left out.</param>
    /// <returns>False when the document could not be measured; <paramref name="into"/> is then ignored.</returns>
    bool TryMeasure(string markup, double width, double height, List<SvgElementRect> into);

    /// <summary>
    /// Lays out the characters of one text content element of an svg document drawn into a content box: one entry per UTF-16 code unit of its
    /// text after white-space processing, in logical order. The default measures no text.
    /// </summary>
    /// <param name="markup">The svg document as the engine serializes it for drawing.</param>
    /// <param name="width">Width of the content box in CSS px.</param>
    /// <param name="height">Height of the content box in CSS px.</param>
    /// <param name="element">The element's place in the document, counted as <see cref="SvgElementRect.Element"/> is.</param>
    /// <param name="into">Receives the characters.</param>
    /// <returns>False when the document could not be measured or the element lays out no text.</returns>
    bool TryMeasureText(string markup, double width, double height, int element, List<SvgCharacterGeometry> into) => false;
}
