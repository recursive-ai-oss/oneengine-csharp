using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    /// <summary>The scale <see cref="SetSvgViewTransform"/> last gave the root <c>svg</c> element (SVG 2 <c>currentScale</c>); 1 until then.</summary>
    public float SvgCurrentScale => _options.SvgView.Scale == 0 ? 1 : _options.SvgView.Scale;

    /// <summary>The horizontal pan <see cref="SetSvgViewTransform"/> last gave, in CSS px (SVG 2 <c>currentTranslate.x</c>); 0 until then.</summary>
    public float SvgCurrentTranslateX => _options.SvgView.X;

    /// <summary>The vertical pan <see cref="SetSvgViewTransform"/> last gave, in CSS px (SVG 2 <c>currentTranslate.y</c>); 0 until then.</summary>
    public float SvgCurrentTranslateY => _options.SvgView.Y;

    /// <summary>
    /// Zooms and pans a document whose root element is <c>svg</c> (SVG 2 <c>currentScale</c> and <c>currentTranslate</c>): the root is
    /// drawn and hit tested scaled about its top left corner and then moved, and its layout does not change.
    /// </summary>
    /// <remarks>
    /// A root element with a CSS transform of its own is left as it is, though the values are still kept. The computed value of
    /// <c>transform</c> on the root shows the zoom and pan. The page is built again, with focus, form state and scroll positions carried
    /// over. Call on the thread that owns the page.
    /// </remarks>
    /// <param name="currentScale">The scale, finite and above 0.</param>
    /// <param name="translateX">The horizontal pan in CSS px, finite.</param>
    /// <param name="translateY">The vertical pan in CSS px, finite.</param>
    /// <param name="cancellationToken">Checked before any change is made; a change that has begun is finished.</param>
    /// <returns><see cref="InputOutcome.Relaid"/> when the page is to be painted again; <see cref="InputOutcome.None"/> when the values are
    /// those in force or the root element is not <c>svg</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite, or the scale is not above 0.</exception>
    /// <exception cref="OperationCanceledException">Cancelled before the change began; nothing changed.</exception>
    public InputOutcome SetSvgViewTransform(float currentScale, float translateX = 0, float translateY = 0, CancellationToken cancellationToken = default)
    {
        if (!(currentScale > 0 && float.IsFinite(currentScale)))
        {
            throw new ArgumentOutOfRangeException(nameof(currentScale), currentScale, "The scale must be finite and above 0.");
        }

        if (!float.IsFinite(translateX))
        {
            throw new ArgumentOutOfRangeException(nameof(translateX), translateX, "The translation must be finite.");
        }

        if (!float.IsFinite(translateY))
        {
            throw new ArgumentOutOfRangeException(nameof(translateY), translateY, "The translation must be finite.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        FlushPending();
        Node root = _page.Document.DocumentElement;
        (float Scale, float X, float Y) view = currentScale == 1 && translateX == 0 && translateY == 0 ? default : (currentScale, translateX, translateY);
        if (root.IsNull || root.Namespace != ElementNamespace.Svg || !root.LocalName.Equals("svg", StringComparison.Ordinal) || view == _options.SvgView)
        {
            return InputOutcome.None;
        }

        InputOutcome outcome = FlushStates(default);
        HtmlPageOptions options = _options.WithEnvironmentValues(_options.Environment);
        options.SvgView = view;
        _options = options;
        _page.Options = options;
        _page = Rebuilt(_page, CurrentView(), "svg view", default);
        _hits = NewHitTester(_page);
        _queries = new LayoutQueries(_page, _hits, this);
        _controlsVersion = -1;
        SettleContainers(default);
        _generation++;
        outcome |= InputOutcome.Relaid | ClampScrollPositions();
        RefreshHover();
        NoteFontFaces();
        return outcome | FlushStates(default);
    }
}
