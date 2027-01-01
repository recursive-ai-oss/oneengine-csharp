using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using OneImage.Svg;
using OneImage.Text;
using RecursiveAI.OneHtml.Css;
using OneRender.Painting;
using OneRender.Text;
using IntersectionRule = OneImage.Drawing.IntersectionRule;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Image;

// Inline SVG: the document is rendered by OneImage.Svg at the size it will be drawn and placed like an image.
internal sealed partial class Rasterizer
{
    internal static SvgLimits SvgBoundsLimits => SvgBounds;

    internal static SvgLimits SvgNestingLimits => SvgNestingBounds;

    private static readonly SvgLimits SvgBounds = Bounds(instances: 20_000);

    // A document that nests SVG pictures builds each of them under one shared instance budget, which is smaller for it.
    private static readonly SvgLimits SvgNestingBounds = Bounds(instances: 2_000);

    // The options for documents that nest SVG pictures, beside the ones they go with.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OneImage.LoadOptions, OneImage.LoadOptions> s_nesting = [];

    private static SvgLimits Bounds(int instances) => new()
    {
        MaxDocumentBytes = 2 * 1024 * 1024,
        MaxElements = 20_000,
        MaxDepth = 64,
        MaxInstances = instances,
        MaxReferenceDepth = 8,
        MaxLayerDepth = 8,
        MaxPatternTilePixels = 4 * 1024 * 1024,
        MaxPathSegments = 200_000,
        MaxCssBytes = 128 * 1024,
        MaxCssRules = 2_000,
        MaxCssMatchSteps = 2_000_000,
        // Pictures within pictures: the bytes of all of them are bounded below.
        MaxImageDepth = 3,
        MaxImageBytes = 4 * 1024 * 1024,
        MaxTotalImageBytes = 8 * 1024 * 1024,
        MaxFilterPixels = 4 * 1024 * 1024,
        MaxFilterPrimitives = 32,
        MaxFilterDepth = 2,
        MaxTextCharacters = 20_000,
    };

    private static readonly Lock s_svgLock = new();
    private static OneImage.LoadOptions? s_svgLoad;
    private static int s_svgLoadVersion = -1;

    private static readonly OneImage.LoadOptions s_svgTextless = TextLoadOptions(new SvgFontOptions { UseSystemFonts = false });

    // Handing the fonts to the SVG engine reads and parses every packaged file (tens of megabytes with the opt-in packages), and most
    // documents, icons above all, have no text: only one that may have text gets them.
    internal static OneImage.LoadOptions LoadOptionsFor(ReadOnlySpan<byte> document) => MayHaveText(document) ? SvgLoadOptions : s_svgTextless;

    // The same for an SVG picture of a page whose host has installed fonts: text the packaged fonts cannot show is drawn with those.
    internal static OneImage.LoadOptions LoadOptionsFor(ReadOnlySpan<byte> document, string markup, ISystemFontProvider? systemFonts)
    {
        SvgSystemFonts.Face[] faces = SvgSystemFonts.Find(systemFonts, markup);
        if (SvgDocumentFonts.Read(markup) is { Count: > 0 } own)
        {
            return TextLoadOptions(BuildSvgTextFonts(null, null, null, faces, faces.Length > 0, own));
        }

        return faces.Length == 0 ? LoadOptionsFor(document) : SvgSystemFonts.Options(false, faces, static f =>
        {
            return TextLoadOptions(MakeSvgFonts(f));
        });
    }

    private static OneImage.LoadOptions TextLoadOptions(SvgFontOptions fonts)
    {
        OneImage.LoadOptions options = Options(SvgBounds, fonts);
        s_nesting.Add(options, Options(SvgNestingBounds, fonts));
        return options;
    }

    private static OneImage.LoadOptions Options(SvgLimits bounds, SvgFontOptions fonts) => new()
    {
        Configuration = new OneImage.ImageConfiguration().Add(new SvgFormat(bounds, null, fonts)),
        Limits = new OneImage.ImageLimits { MaxPixelsPerFrame = 1L << 24, MaxDimension = DisplayListRasterizer.MaxDimension },
    };

    // The options to load a document with: those given, with the smaller instance budget where it may nest SVG pictures.
    internal static OneImage.LoadOptions Bounded(OneImage.LoadOptions options, ReadOnlySpan<byte> document) =>
        SvgNesting.MayNest(document) && s_nesting.TryGetValue(options, out OneImage.LoadOptions? nesting) ? nesting : options;

    // XML element names are written out, so a text element shows as "<text" or "<prefix:text". A compressed or UTF-16 document, or one
    // that declares entities, can hide it and is taken to have text.
    internal static bool MayHaveText(ReadOnlySpan<byte> document) =>
        document.IndexOf("<text"u8) >= 0 || document.IndexOf(":text"u8) >= 0 || document.IndexOf((byte)0) >= 0
        || document.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]) || document.IndexOf("<!ENTITY"u8) >= 0;

    /// <summary>
    /// How inline SVG documents are loaded. Text in them is drawn with the packaged fonts and those of every opt-in fonts package
    /// registered when the options were made (the generic families map to Liberation Sans, Serif and Mono); the machine's own fonts are never used,
    /// so output does not depend on where it is made. The options are made again when a fonts package registers later.
    /// </summary>
    internal static OneImage.LoadOptions SvgLoadOptions
    {
        get
        {
            lock (s_svgLock)
            {
                int version = OneRender.Fonts.OptionalFonts.Version;
                if (s_svgLoad is null || s_svgLoadVersion != version)
                {
                    s_svgLoad = TextLoadOptions(MakeSvgFonts([]));
                    s_svgLoadVersion = version;
                }

                return s_svgLoad;
            }
        }
    }

    private static SvgFontOptions MakeSvgFonts(SvgSystemFonts.Face[] system)
    {
        var fonts = new SvgFontOptions { UseSystemFonts = false };
        var families = new List<string>();
        foreach (OneRender.Fonts.FontFaceInfo info in OneRender.Fonts.DefaultFonts.Faces)
        {
            AddSharedFont(fonts, info, families);
        }

        fonts.SetGenericFamily("sans-serif", "Liberation Sans");
        fonts.SetGenericFamily("serif", "Liberation Serif");
        fonts.SetGenericFamily("monospace", "Liberation Mono");
        fonts.SetGenericFamily("cursive", "Liberation Serif");
        fonts.SetGenericFamily("fantasy", "Liberation Serif");

        // The names the packaged fonts stand in for (Arial, Times New Roman and so on) stand for them here too, as in the page's text.
        fonts.FamilyAlias = static name => OneRender.Fonts.DefaultFonts.TryResolveFamily(name, out string? family) ? family : null;

        AddFurtherFonts(fonts, families);
        SvgSystemFonts.Add(fonts, system);
        FallBackTo(fonts, "Liberation Serif", families);
        return fonts;
    }

    // What the packaged fonts have beyond the default faces.
    private static void AddFurtherFonts(SvgFontOptions fonts, List<string> families)
    {
        // Opt-in packages supply characters the default fonts lack, so they come after the default faces; a collection file is read once.
        foreach (OneRender.Fonts.OptionalFontPackage package in OneRender.Fonts.OptionalFonts.Packages)
        {
            string? lastFile = null;
            foreach (OneRender.Fonts.FontFaceInfo info in package.Faces)
            {
                if (string.Equals(lastFile, info.FileName, StringComparison.Ordinal))
                {
                    continue;
                }

                lastFile = info.FileName;
                AddSharedFont(fonts, info, families);
            }
        }

        foreach (OneRender.Fonts.FontFaceInfo info in OneRender.Fonts.DefaultFonts.FallbackFaces)
        {
            AddSharedFont(fonts, info, families);
        }
    }

    // Adds a packaged file as faces over the bytes the page's text reads, so the font is held once. The families are collected because a
    // face added this way draws the characters other fonts lack only when it is named as a fallback. A face given another name is not one.
    private static void AddSharedFont(SvgFontOptions fonts, OneRender.Fonts.FontFaceInfo info, List<string> families, string? name = null)
    {
        try
        {
            var faces = SharedFonts.Faces(SharedFonts.Bytes(info));
            foreach (FontFamily family in faces)
            {
                foreach (FontStyle style in family.GetAvailableStyles())
                {
                    fonts.AddFace(name ?? family.Name, family.CreateFont(12, style), style is FontStyle.Bold or FontStyle.BoldItalic ? 700 : 400, style is FontStyle.Italic or FontStyle.BoldItalic);
                }

                if (name is null && !families.Contains(family.Name))
                {
                    families.Add(family.Name);
                }
            }
        }
        catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
        {
            // A file the SVG text engine cannot read is skipped: the other faces still draw.
        }
    }

    // A page's @font-face file that is a plain TrueType or OpenType font is read where it is; a packed one (WOFF) has to be unpacked into a
    // copy anyway.
    private static void AddWebFont(SvgFontOptions fonts, WebFontFile web)
    {
        if (web.Bytes is { Length: >= 4 } bytes
            && (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 1, 0, 0]) || bytes.AsSpan().StartsWith("OTTO"u8) || bytes.AsSpan().StartsWith("true"u8)))
        {
            foreach (FontFamily family in SharedFonts.Faces(bytes))
            {
                foreach (FontStyle style in family.GetAvailableStyles())
                {
                    fonts.AddFace(web.Family, family.CreateFont(12, style), web.Weight, web.Italic);
                    return;
                }
            }
        }

        fonts.AddFace(web.Family, web.Data, web.Weight, web.Italic);
    }

    // The fallback order for characters a font-family list cannot show: the generic serif family, then every added font in turn.
    private static void FallBackTo(SvgFontOptions fonts, string serif, List<string> families)
    {
        fonts.FallbackFamilies.Add(serif);
        foreach (string family in families)
        {
            fonts.FallbackFamilies.Add(family);
        }
    }

    private static Lazy<OneImage.LoadOptions> s_svgTextOptions = NewSvgTextOptions();

    private static Lazy<OneImage.LoadOptions> NewSvgTextOptions() => new(() => BuildSvgTextOptions(null, null, null, [], false), LazyThreadSafetyMode.ExecutionAndPublication);

    // Lets go of the load options that hold parsed fonts.
    internal static void ReleaseSvgFonts()
    {
        lock (s_svgLock)
        {
            s_svgLoad = null;
        }

        Volatile.Write(ref s_svgTextOptions, NewSvgTextOptions());
    }

    private const int MaxSvgTextOptions = 32;
    private Dictionary<string, OneImage.LoadOptions>? _svgTextOptions;

    // Inline SVG text is drawn with the fonts package's default faces, the host's files and the page's own @font-face files, and for
    // characters beyond ASCII also with the opt-in packages and the host's installed fonts; the document itself loads no fonts. The options (which parse every file) are built only for a document that has text, and the default set once for
    // the process.
    private OneImage.LoadOptions SvgOptionsFor(string markup, ReadOnlySpan<byte> document)
    {
        if (!markup.Contains("<text", StringComparison.Ordinal))
        {
            return LoadOptionsFor(document);
        }

        IReadOnlyList<ReadOnlyMemory<byte>>? files = _options.SvgFontFiles is { Count: > 0 } f ? f : null;
        FontCatalog? catalog = _options.SvgFontCatalog ?? _list.PageFonts;
        SvgSystemFonts.Face[] system = SvgSystemFonts.Find(_list.SystemFonts ?? catalog?.SystemFonts, markup);
        bool further = system.Length > 0 || (OneRender.Fonts.OptionalFonts.Packages.Count > 0 && SvgSystemFonts.BeyondAscii(markup));
        if (files is null && !UsesWebFont(catalog, markup))
        {
            return further ? SvgSystemFonts.Options(true, system, static f => BuildSvgTextOptions(null, null, null, f, true)) : Volatile.Read(ref s_svgTextOptions).Value;
        }

        _svgTextOptions ??= new Dictionary<string, OneImage.LoadOptions>(StringComparer.Ordinal);
        if (!_svgTextOptions.TryGetValue(markup, out OneImage.LoadOptions? options))
        {
            if (_svgTextOptions.Count >= MaxSvgTextOptions)
            {
                _svgTextOptions.Clear();
            }

            options = BuildSvgTextOptions(files, catalog, markup, system, further);
            _svgTextOptions[markup] = options;
        }

        return options;
    }

    // Whether the page loaded an @font-face file whose family the document names: only then does it need fonts of its own.
    private static bool UsesWebFont(FontCatalog? catalog, string markup)
    {
        return catalog is not null && catalog.NamesLoadedWebFont(markup);
    }

    // The family a generic keyword stands for in the page's text, so SVG text in sans-serif is the face HTML text in sans-serif is.
    private static string GenericFamily(FontCatalog? catalog, string keyword, string fallback) =>
        Resolve(catalog, keyword.AsSpan(), out string? family) ? family : fallback;

    // The page's aliases when it has a catalog; the packaged fonts' own (Arial to Liberation Sans, and so on) otherwise.
    private static bool Resolve(FontCatalog? catalog, ReadOnlySpan<char> name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? family)
    {
        if (catalog is null)
        {
            return OneRender.Fonts.DefaultFonts.TryResolveFamily(name, out family);
        }

        if (catalog.Aliases is { } aliases)
        {
            return aliases.TryResolve(name, out family);
        }

        family = null;
        return false;
    }

    private static OneImage.LoadOptions BuildSvgTextOptions(IReadOnlyList<ReadOnlyMemory<byte>>? extra, FontCatalog? catalog, string? markup, SvgSystemFonts.Face[] system, bool further) =>
        TextLoadOptions(BuildSvgTextFonts(extra, catalog, markup, system, further));

    internal static SvgFormat BuildSvgTextFormat(IReadOnlyList<ReadOnlyMemory<byte>>? extra, FontCatalog? catalog, string? markup, bool nesting = false) =>
        new(nesting ? SvgNestingBounds : SvgBounds, null, BuildSvgTextFonts(extra, catalog, markup, null, false));

    private static SvgFontOptions BuildSvgTextFonts(IReadOnlyList<ReadOnlyMemory<byte>>? extra, FontCatalog? catalog, string? markup, SvgSystemFonts.Face[]? system = null, bool further = false, List<SvgDocumentFonts.Face>? own = null)
    {
        var fonts = new SvgFontOptions { UseSystemFonts = false };
        var families = new List<string>();
        if (extra is not null)
        {
            foreach (ReadOnlyMemory<byte> file in extra)
            {
                try
                {
                    families.AddRange(fonts.AddFont(file));
                }
                catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException)
                {
                    // A file that is not a usable font is skipped; the text falls back to the default faces.
                }
            }
        }

        // A page's @font-face may take the name of a packaged family. It answers to text that names it, not to text the packaged face
        // stands in for (Arial, sans-serif), so that face then goes by a name no page writes.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        WebFontFile[] named = catalog is null || markup is null ? [] : [.. System.Linq.Enumerable.Where(catalog.GetLoadedWebFonts(), web => markup.Contains(web.Family, StringComparison.OrdinalIgnoreCase))];
        foreach (WebFontFile web in named)
        {
            if (!OneRender.Fonts.DefaultFonts.GetFaces(web.Family).IsEmpty)
            {
                taken.Add(web.Family);
            }
        }

        string StandIn(string family) => taken.Contains(family) ? "onerender built-in " + family : family;

        foreach (OneRender.Fonts.FontFaceInfo face in OneRender.Fonts.DefaultFonts.Faces)
        {
            AddSharedFont(fonts, face, families, taken.Contains(face.Family) ? StandIn(face.Family) : null);
        }

        if (further)
        {
            AddFurtherFonts(fonts, families);
        }

        SvgSystemFonts.Add(fonts, system ?? []);

        // The generic families are the same faces the page's text uses (CSS Fonts 4 section 2.1.1).
        fonts.SetGenericFamily("sans-serif", StandIn(GenericFamily(catalog, "sans-serif", "Liberation Sans")));
        fonts.SetGenericFamily("serif", StandIn(GenericFamily(catalog, "serif", "Liberation Serif")));
        fonts.SetGenericFamily("monospace", StandIn(GenericFamily(catalog, "monospace", "Liberation Mono")));
        fonts.SetGenericFamily("cursive", StandIn(GenericFamily(catalog, "cursive", "Liberation Serif")));
        fonts.SetGenericFamily("fantasy", StandIn(GenericFamily(catalog, "fantasy", "Liberation Serif")));

        FallBackTo(fonts, StandIn(GenericFamily(catalog, "serif", "Liberation Serif")), families);

        // A name the page maps to a packaged family (Arial to Liberation Sans) maps the same way inside the SVG.
        fonts.FamilyAlias = name => !taken.Contains(name) && Resolve(catalog, name.AsSpan(), out string? family) ? StandIn(family) : null;
        // @font-face files the page loaded, for the families the SVG names. A family is matched by name anywhere in the document, which
        // can only add a face the text never asks for.
        foreach (WebFontFile web in named)
        {
            try
            {
                AddWebFont(fonts, web);
            }
            catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
            {
                // A file the SVG text engine cannot read is skipped.
            }
        }

        foreach (SvgDocumentFonts.Face face in own ?? [])
        {
            try
            {
                fonts.AddFace(face.Family, face.Data, face.Weight, face.Italic);
            }
            catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
            {
                // As above.
            }
        }

        return fonts;
    }

    // The part of a rectangle, in local coordinates, that can reach the surface; null when the transform cannot be undone.
    private RectF? ShownPart(RectF local)
    {
        if (!Matrix3x2.Invert(_ctm, out Matrix3x2 inverse))
        {
            return null;
        }

        Vector2 a = Vector2.Transform(new Vector2(_off.X, _off.Y), inverse), b = Vector2.Transform(new Vector2(_off.X + _width, _off.Y), inverse);
        Vector2 c = Vector2.Transform(new Vector2(_off.X, _off.Y + _height), inverse), d = Vector2.Transform(new Vector2(_off.X + _width, _off.Y + _height), inverse);
        Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)), max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        float x = Math.Max(local.X, min.X), y = Math.Max(local.Y, min.Y);
        float w = Math.Min(local.X + local.Width, max.X) - x, h = Math.Min(local.Y + local.Height, max.Y) - y;
        return w > 0 && h > 0 ? new RectF(x, y, w, h) : null;
    }

    private const int MaxReusedSvgPixels = 4 << 20;

    [ThreadStatic]
    private static byte[]? s_svgPixels;

    private void DrawSvg(in DisplayItem it)
    {
        string? markup = it.SvgMarkup;
        RectF dst = it.Rect;
        if (markup is null || dst.IsEmpty)
        {
            return;
        }

        if (_options.Images is ImageStore store)
        {
            markup = store.EmbedSvgImages(markup);
        }
        else if (_options.Images is { } pictures)
        {
            var handles = new ImageHandle?[it.SvgImageCount];
            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = it.GetSvgImage(i);
            }

            markup = SvgResolvedImages.Embed(markup, handles, pictures);
        }

        if (markup.Contains(SvgOutlines.Mark, StringComparison.Ordinal))
        {
            var geometry = new SvgElementGeometry(_options.SvgFontCatalog ?? _list.PageFonts, _options.SvgFontFiles);
            markup = SvgOutlines.Expand(markup, geometry, dst.Width, dst.Height);
        }

        float s = ScaleOf(_ctm);
        long pw = (long)Math.Ceiling(dst.Width * s), ph = (long)Math.Ceiling(dst.Height * s);
        if (pw < 1 || ph < 1 || pw > 8192 || ph > 8192 || pw * ph > (1L << 24))
        {
            _diagnostics?.Add(DiagnosticKind.LimitExceeded, "inline svg: the drawn size is larger than the renderer's limit, so it is not drawn");
            return;
        }

        // A filtered SVG costs its pixels once for each filter primitive; one the effect budget cannot pay for is not drawn.
        if (markup.Contains("<filter", StringComparison.Ordinal) && !_budget.TryCharge(pw * ph, EffectBudget.SvgPrimitive * (long)EffectBudget.Primitives(markup), _diagnostics))
        {
            return;
        }

        SvgFailures.Key failure = default;
        try
        {
            if (_svgWork.Fit(markup, dst.Width, dst.Height, _diagnostics) is not { } fitted)
            {
                return;
            }

            failure = new SvgFailures.Key(dst.Width, dst.Height, (int)pw, (int)ph, it.SvgColor, fitted.Length);

            // An icon is drawn again for every strip of a scroll and every repaint: its pixels are kept. They follow from the markup, the size
            // and the colour alone, except for text (the fonts are the call's) and for what was cut down to fit the work allowed.
            bool keep = pw * ph <= SvgTiles.MaxPixels && ReferenceEquals(fitted, markup) && !markup.Contains("<text", StringComparison.Ordinal);
            var key = new SvgTiles.Key(dst.Width, dst.Height, (int)pw, (int)ph, it.SvgColor);
            if (!keep || !SvgTiles.TryGet(markup, key, out RgbaImage? img))
            {
                string sized = SvgNonScalingStroke.Rewrite(SvgMarkup.WithSize(fitted, dst.Width, dst.Height, it.SvgColor));
                if (SvgFailures.Contains(markup, failure, out bool overLimit))
                {
                    ReportSvgFailure(overLimit);
                    return;
                }

                byte[] bytes = Encoding.UTF8.GetBytes(sized);
                SvgFailures.Decodes++;
                OneImage.Image image = OneImage.Image.Load(bytes, Bounded(SvgOptionsFor(markup, bytes), bytes), _ct).Resize((int)pw, (int)ph, OneImage.Fit.Stretch);
                // Pixels that are not kept are drawn below and then done with, so the next drawing of that size takes the same array: an
                // animated chart is drawn again for every frame.
                int length = checked((int)(pw * ph) * 4);
                byte[] raw = !keep && s_svgPixels is { } last && last.Length == length ? last : new byte[length];
                if (!keep && length <= MaxReusedSvgPixels)
                {
                    s_svgPixels = raw;
                }

                image.CopyPixelsTo(raw, new OneImage.ImageRect(0, 0, (int)pw, (int)ph), 0, _ct);
                img = new RgbaImage((int)pw, (int)ph, raw);
                if (keep)
                {
                    SvgTiles.Add(markup, key, img);
                }
            }

            float kx = dst.Width / pw, ky = dst.Height / ph;
            var toLocal = new Matrix3x2(kx, 0, 0, ky, dst.X, dst.Y);
            OneImage.Drawing.Brush brush = new ImageSamplerBrush(img, default, ToSurface(toLocal * _ctm), true, _off);
            DrawPath(brush, Shapes.Rect(dst), IntersectionRule.NonZero);
        }
        catch (OneImage.ImageLimitException)
        {
            SvgFailures.Add(markup, failure, true);
            ReportSvgFailure(true);
        }
        catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException)
        {
            SvgFailures.Add(markup, failure, false);
            ReportSvgFailure(false);
        }
    }

    private void ReportSvgFailure(bool overLimit)
    {
        if (overLimit)
        {
            _diagnostics?.Add(DiagnosticKind.LimitExceeded, "inline svg: drawing it takes more than a limit of the SVG renderer allows, so it is not drawn");
        }
        else
        {
            _diagnostics?.Add(DiagnosticKind.InvalidValue, "inline svg: the document could not be rendered");
        }
    }
}

// The pixels of small inline SVG images, shared by all drawings and threads. An entry goes with the markup string it was drawn from (the list
// or document holding it); past the budget everything is dropped and drawn again when next needed.
internal static class SvgTiles
{
    public const int MaxPixels = 128 * 128;
    private const long Budget = 8 << 20;
    private const int PerMarkup = 8;

    public readonly record struct Key(float Width, float Height, int PixelWidth, int PixelHeight, PaintColor Color);

    private static readonly ConditionalWeakTable<string, List<(Key Key, RgbaImage Image)>> s_tiles = [];
    private static readonly Lock s_gate = new();
    private static long s_bytes;

    public static bool TryGet(string markup, in Key key, [NotNullWhen(true)] out RgbaImage? image)
    {
        lock (s_gate)
        {
            if (s_tiles.TryGetValue(markup, out var list))
            {
                foreach ((Key k, RgbaImage kept) in list)
                {
                    if (k == key)
                    {
                        image = kept;
                        return true;
                    }
                }
            }
        }

        image = null;
        return false;
    }

    public static void Add(string markup, in Key key, RgbaImage image)
    {
        lock (s_gate)
        {
            if (s_bytes + image.Pixels.Length > Budget)
            {
                s_tiles.Clear();
                s_bytes = 0;
            }

            var list = s_tiles.GetValue(markup, static _ => []);
            if (list.Count < PerMarkup)
            {
                list.Add((key, image));
                s_bytes += image.Pixels.Length;
            }
        }
    }
}

/// <summary>Renders an SVG document to pixels at a given size.</summary>
internal static class SvgRaster
{
    /// <summary>
    /// Renders <paramref name="markup"/> into a bitmap of <paramref name="width"/> by <paramref name="height"/> CSS px at <paramref name="scale"/> device
    /// pixels per CSS px (CSS Images 3 §5.3: the concrete object size is the viewport; <c>preserveAspectRatio</c> places the drawing in it).
    /// Returns null when the size is empty or over the renderer's limit, or the document cannot be rendered.
    /// </summary>
    public static RgbaImage? Render(string markup, float width, float height, PaintColor color, float scale) =>
        Render(markup, width, height, color, scale, default(CancellationToken));

    // The renderer works when its pixels are asked for, and notices the token then.
    internal static RgbaImage? Render(string markup, float width, float height, PaintColor color, float scale, CancellationToken cancellationToken, ImageStore? store = null) =>
        Render(markup, width, height, color, scale, new SvgWork(SvgWork.Default), null, cancellationToken, store);

    internal static RgbaImage? Render(string markup, float width, float height, PaintColor color, float scale, SvgWork work, DiagnosticBag? diagnostics, CancellationToken ct, ImageStore? store = null, ISystemFontProvider? systemFonts = null, RectF? window = null)
    {
        // With a window, width and height are the whole drawing's size and only the window of it, in the same units, is made into pixels.
        float seenWidth = window?.Width ?? width, seenHeight = window?.Height ?? height;
        long pw = (long)Math.Ceiling((seenWidth * scale) - 1e-3), ph = (long)Math.Ceiling((seenHeight * scale) - 1e-3);
        if (pw < 1 || ph < 1 || pw > DisplayListRasterizer.MaxDimension || ph > DisplayListRasterizer.MaxDimension || pw * ph > (1L << 24))
        {
            return null;
        }

        if (work.Fit(markup, width, height, diagnostics) is not { } fitted)
        {
            return null;
        }

        var failure = new SvgFailures.Key(width, height, (int)pw, (int)ph, color, fitted.Length, window);
        if (SvgFailures.Contains(markup, failure, out _))
        {
            return null;
        }

        try
        {
            string sized = SvgNonScalingStroke.Rewrite(window is { } w
                ? SvgMarkup.Window(SvgMarkup.WithSize(fitted, width, height, color), -w.X, -w.Y, (float)(pw / (double)scale), (float)(ph / (double)scale))
                : SvgMarkup.WithSize(fitted, (float)(pw / (double)scale), (float)(ph / (double)scale), color, width, height, 1f / scale));
            if (window is null && SvgForeignImage.Applies(sized))
            {
                return SvgForeignImage.Render(sized, (float)(pw / (double)scale), (float)(ph / (double)scale), (int)pw, (int)ph, ct);
            }

            byte[] bytes = Encoding.UTF8.GetBytes(sized);
            SvgFailures.Decodes++;
            OneImage.Image image = OneImage.Image.Load(bytes, Rasterizer.Bounded(Rasterizer.LoadOptionsFor(bytes, markup, systemFonts ?? store?.SystemFonts), bytes), ct).Resize((int)pw, (int)ph, OneImage.Fit.Stretch);
            int count = (int)(pw * ph);
            byte[] raw = store?.Rent(count * 4) ?? new byte[count * 4];
            image.CopyPixelsTo(raw, new OneImage.ImageRect(0, 0, (int)pw, (int)ph), 0, ct);
            image.ReleaseDecodedPixels();

            if (SvgMarkup.RootBackground(markup, out float br, out float bg, out float bb, out float ba))
            {
                // CSS Backgrounds 3 section 2.11.2 applies to the root element of an SVG document too: its background fills the whole
                // image, under the drawing (source-over, so a translucent drawing shows it through).
                for (int i = 0; i < raw.Length; i += 4)
                {
                    float a = raw[i + 3] / 255f;
                    float outA = a + (ba * (1f - a));
                    if (outA <= 0f)
                    {
                        continue;
                    }

                    raw[i] = (byte)Math.Clamp(MathF.Round(((raw[i] / 255f * a) + (br * ba * (1f - a))) / outA * 255f), 0f, 255f);
                    raw[i + 1] = (byte)Math.Clamp(MathF.Round(((raw[i + 1] / 255f * a) + (bg * ba * (1f - a))) / outA * 255f), 0f, 255f);
                    raw[i + 2] = (byte)Math.Clamp(MathF.Round(((raw[i + 2] / 255f * a) + (bb * ba * (1f - a))) / outA * 255f), 0f, 255f);
                    raw[i + 3] = (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f);
                }
            }

            return new RgbaImage((int)pw, (int)ph, raw);
        }
        catch (Exception ex) when (ex is OneImage.ImageException or ArgumentException or InvalidOperationException or FormatException)
        {
            SvgFailures.Add(markup, failure, ex is OneImage.ImageLimitException);
            return null;
        }
    }
}

/// <summary>Edits the root start tag of an SVG document so that it renders at a given size.</summary>
internal static class SvgMarkup
{
    /// <summary>
    /// The background color the root <c>svg</c> element's <c>style</c> attribute gives (the <c>background</c> shorthand with a
    /// plain color), as straight 0 to 1 components. False when there is none.
    /// </summary>
    public static bool RootBackground(string markup, out float r, out float g, out float b, out float a)
    {
        r = g = b = a = 0;
        int open = SvgTag(markup);
        int close = open < 0 ? -1 : markup.IndexOf('>', open);
        if (close < 0)
        {
            return false;
        }

        ReadOnlySpan<char> tag = markup.AsSpan(open, close - open);
        int at = tag.IndexOf(" style=", StringComparison.Ordinal);
        if (at < 0 || at + 7 >= tag.Length)
        {
            return false;
        }

        char quote = tag[at + 7];
        if (quote is not ('\'' or '"'))
        {
            return false;
        }

        ReadOnlySpan<char> rest = tag.Slice(at + 8);
        int end = rest.IndexOf(quote);
        if (end < 0)
        {
            return false;
        }

        ReadOnlySpan<char> decls = rest.Slice(0, end);
        bool found = false;
        while (!decls.IsEmpty)
        {
            int semi = decls.IndexOf(';');
            ReadOnlySpan<char> decl = semi < 0 ? decls : decls.Slice(0, semi);
            decls = semi < 0 ? default : decls.Slice(semi + 1);
            int colon = decl.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            ReadOnlySpan<char> name = decl.Slice(0, colon).Trim();
            // Only the shorthand: the SVG renderer already paints background-color on the root, and filling it again would composite a
            // translucent background twice (it matters to a float shape, which reads the image's alpha, CSS Shapes 1 section 6.2).
            if (!name.Equals("background", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string value = decl.Slice(colon + 1).Trim().ToString();
            if (CssColor.TryParse(CssTree.ParseComponentValueList(value).Values, out CssColor color, ColorParseOptions.Default) && !color.IsCurrentColor)
            {
                (double cr, double cg, double cb, double ca) = color.ToSrgb();
                r = (float)cr;
                g = (float)cg;
                b = (float)cb;
                a = (float)ca;
                found = a > 0f;
            }
        }

        return found;
    }

    /// <summary>
    /// True when the bytes are an SVG document: after a UTF-8 byte order mark, white space, an XML declaration, comments and a doctype
    /// comes an <c>svg</c> root element. The text <c>&lt;svg</c> anywhere else (the metadata of a photograph, an HTML page) does not count.
    /// </summary>
    /// <summary>The sized drawing seen through a window: a viewport of <paramref name="width"/> by <paramref name="height"/> with the drawing's origin at (x, y).</summary>
    public static string Window(string sized, float x, float y, float width, float height)
    {
        int open = SvgTag(sized);
        if (open < 0 || !sized.AsSpan(open).StartsWith("<svg", StringComparison.Ordinal))
        {
            return sized;
        }

        return string.Create(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\"><svg x=\"{x}\" y=\"{y}\"{sized.AsSpan(open + 4)}</svg>");
    }

    public static bool LooksLikeSvg(ReadOnlySpan<byte> bytes) => RootStart(bytes.StartsWith("\uFEFF"u8) ? bytes.Slice(3) : bytes) >= 0;

    // Where the root element's tag starts, when the root is svg; otherwise -1. One pass over the XML prolog (XML 1.0 section 2.8).
    private static int RootStart<T>(ReadOnlySpan<T> s)
        where T : unmanaged, IBinaryInteger<T>
    {
        int i = 0;
        while (i < s.Length)
        {
            int c = int.CreateTruncating(s[i]);
            if (c is ' ' or '\t' or '\r' or '\n' or 0xFEFF)
            {
                i++;
            }
            else if (Matches(s, i, "<?"))
            {
                i = After(s, i + 2, "?>");
            }
            else if (Matches(s, i, "<!--"))
            {
                i = After(s, i + 4, "-->");
            }
            else if (Matches(s, i, "<!DOCTYPE"))
            {
                i = AfterDoctype(s, i + 9);
            }
            else
            {
                if (!Matches(s, i, "<svg") || i + 4 >= s.Length)
                {
                    return -1;
                }

                return int.CreateTruncating(s[i + 4]) is ' ' or '\t' or '\r' or '\n' or '>' or '/' ? i : -1;
            }
        }

        return -1;
    }

    private static bool Matches<T>(ReadOnlySpan<T> s, int at, string text)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (s.Length - at < text.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (int.CreateTruncating(s[at + i]) != text[i])
            {
                return false;
            }
        }

        return true;
    }

    // The position after the next occurrence of end, or the length when there is none.
    private static int After<T>(ReadOnlySpan<T> s, int from, string end)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (int i = from; i < s.Length; i++)
        {
            if (Matches(s, i, end))
            {
                return i + end.Length;
            }
        }

        return s.Length;
    }

    // The end of a doctype: the first > outside quotes, comments and the internal subset in brackets.
    private static int AfterDoctype<T>(ReadOnlySpan<T> s, int from)
        where T : unmanaged, IBinaryInteger<T>
    {
        bool subset = false;
        int quote = 0;
        for (int i = from; i < s.Length; i++)
        {
            int c = int.CreateTruncating(s[i]);
            if (quote != 0)
            {
                quote = c == quote ? 0 : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (subset && Matches(s, i, "<!--"))
            {
                i = After(s, i + 4, "-->") - 1;
            }
            else if (c is '[' or ']')
            {
                subset = c == '[';
            }
            else if (c == '>' && !subset)
            {
                return i + 1;
            }
        }

        return s.Length;
    }

    // The root tag of a document, past any mention of svg in the comments before it.
    private static int SvgTag(string markup)
    {
        int root = RootStart(markup.AsSpan());
        return root >= 0 ? root : markup.IndexOf("<svg", StringComparison.Ordinal);
    }

    /// <summary>
    /// The intrinsic size of an SVG document (SVG 2 §7.12 and CSS Images 3 §5.1): <c>width</c> and <c>height</c> in px when both are absolute; one of them
    /// with a <c>viewBox</c> gives the other by the viewBox ratio; a <c>viewBox</c> alone gives its own size as a stand-in for a bare ratio. An axis
    /// with nothing to go on is 0.
    /// </summary>
    public static bool Intrinsic(string markup, out double width, out double height) => Intrinsic(markup, out width, out height, out _);

    /// <summary>As above; <paramref name="ratioOnly"/> is true when the size came from a <c>viewBox</c> alone, which is a ratio and not a size.</summary>
    public static bool Intrinsic(string markup, out double width, out double height, out bool ratioOnly)
    {
        width = height = 0;
        ratioOnly = false;
        if (RootTag(markup) is not { } tag)
        {
            return false;
        }

        string? w = Attribute(tag, "width"), h = Attribute(tag, "height"), vb = Attribute(tag, "viewBox");
        bool hasW = TryNumber(w, out double iw) && iw > 0 && !(w!.Contains('%')), hasH = TryNumber(h, out double ih) && ih > 0 && !(h!.Contains('%'));

        // A drawing that says it is 0 by 0 has that natural size, and an image of no size shows nothing (CSS Images 3 §5.3).
        if (TryNumber(w, out double zw) && zw == 0 && TryNumber(h, out double zh) && zh == 0)
        {
            return false;
        }

        double vw = 0, vh = 0;
        if (vb is not null)
        {
            string[] parts = vb.Split(ViewBoxSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out vw) && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out vh))
            {
                // SVG 2 §7.8: a negative width or height is an error and zero disables rendering of the element.
                if (!(vw > 0) || !(vh > 0))
                {
                    // The image still has the size its width and height give it; it just shows nothing.
                    if (!(hasW && hasH))
                    {
                        return false;
                    }

                    vw = vh = 0;
                }
            }
            else
            {
                vw = vh = 0;
            }
        }

        if (hasW && hasH)
        {
            width = iw;
            height = ih;
        }
        else if (hasW && vw > 0)
        {
            width = iw;
            height = iw * vh / vw;
        }
        else if (hasH && vw > 0)
        {
            height = ih;
            width = ih * vw / vh;
        }
        else if (hasW)
        {
            width = iw;
        }
        else if (hasH)
        {
            height = ih;
        }
        else if (vw > 0)
        {
            width = vw;
            height = vh;
            ratioOnly = vw > 0;
        }

        return true;
    }

    // Whether the root states a width or a height of zero (not both: that image is not loaded at all).
    public static (bool Width, bool Height) StatedZero(string markup)
    {
        if (RootTag(markup) is not { } tag)
        {
            return default;
        }

        return (TryNumber(Attribute(tag, "width"), out double w) && w == 0, TryNumber(Attribute(tag, "height"), out double h) && h == 0);
    }

    // The attributes of the root svg start tag (the text after "<svg"), or null when there is none.
    private static string? RootTag(string markup)
    {
        int open = SvgTag(markup);
        if (open < 0)
        {
            return null;
        }

        int end = -1;
        char quote = '\0';
        for (int i = open + 4; i < markup.Length && i < open + 65536; i++)
        {
            char c = markup[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                end = i;
                break;
            }
        }

        if (end < 0)
        {
            return null;
        }

        return markup.Substring(open + 4, end - open - 4);
    }

    private static readonly char[] ViewBoxSeparators = [' ', ',', '\t', '\r', '\n'];

    // The value of one attribute of a start tag's text (the part after "<svg"), or null.
    private static string? Attribute(string tag, string name)
    {
        int p = 0;
        while (p < tag.Length)
        {
            while (p < tag.Length && char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            int ns = p;
            while (p < tag.Length && tag[p] != '=' && !char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            if (p == ns)
            {
                break;
            }

            string n = tag.Substring(ns, p - ns);
            while (p < tag.Length && char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            string? value = null;
            if (p < tag.Length && tag[p] == '=')
            {
                p++;
                while (p < tag.Length && char.IsWhiteSpace(tag[p]))
                {
                    p++;
                }

                if (p < tag.Length && tag[p] is '"' or '\'')
                {
                    char q = tag[p++];
                    int vs = p;
                    while (p < tag.Length && tag[p] != q)
                    {
                        p++;
                    }

                    value = tag.Substring(vs, p - vs);
                    p++;
                }
            }

            if (string.Equals(n, name, StringComparison.Ordinal))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the markup with the root's <c>width</c> and <c>height</c> set to the drawn size, a <c>viewBox</c> kept (or made from
    /// the old size) so <c>preserveAspectRatio</c> maps the drawing into the box, an <c>xmlns</c> and a <c>color</c> for <c>currentColor</c>.
    /// Only the first start tag is read, in one pass over at most 64 KiB of attributes.
    /// </summary>
    public static string WithSize(string markup, float width, float height, PaintColor color, float exactWidth = 0, float exactHeight = 0, float pixel = 0)
    {
        int open = SvgTag(markup);
        if (open < 0)
        {
            return markup;
        }

        int i = open + 4;
        int end = -1;
        char quote = '\0';
        for (; i < markup.Length && i < open + 65536; i++)
        {
            char c = markup[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                end = i;
                break;
            }
        }

        if (end < 0)
        {
            return markup;
        }

        string tag = markup.Substring(open + 4, end - open - 4);
        bool selfClose = tag.EndsWith('/');
        if (selfClose)
        {
            tag = tag.Substring(0, tag.Length - 1);
        }

        var sb = new StringBuilder(tag.Length + 128);
        string? oldW = null, oldH = null;
        string? viewBox = null;
        bool hasViewBox = false, hasXmlns = false, hasColor = false, hasAspect = false;
        int p = 0;
        while (p < tag.Length)
        {
            while (p < tag.Length && char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            int ns = p;
            while (p < tag.Length && tag[p] != '=' && !char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            if (p == ns)
            {
                break;
            }

            string name = tag.Substring(ns, p - ns);
            while (p < tag.Length && char.IsWhiteSpace(tag[p]))
            {
                p++;
            }

            string? value = null;
            if (p < tag.Length && tag[p] == '=')
            {
                p++;
                while (p < tag.Length && char.IsWhiteSpace(tag[p]))
                {
                    p++;
                }

                if (p < tag.Length && tag[p] is '"' or '\'')
                {
                    char q = tag[p++];
                    int vs = p;
                    while (p < tag.Length && tag[p] != q)
                    {
                        p++;
                    }

                    value = tag.Substring(vs, p - vs);
                    p++;
                }
            }

            if (name == "width")
            {
                oldW = value;
            }
            else if (name == "height")
            {
                oldH = value;
            }
            else
            {
                hasViewBox |= name == "viewBox";
                if (name == "viewBox")
                {
                    viewBox = value;
                }

                hasXmlns |= name == "xmlns";
                hasColor |= name == "color";
                hasAspect |= name == "preserveAspectRatio";
                sb.Append(' ').Append(name);
                if (value is not null)
                {
                    sb.Append("=\"").Append(value.Replace("\"", "&quot;", StringComparison.Ordinal)).Append('"');
                }
            }
        }

        if (!hasViewBox && TryNumber(oldW, out double ow) && TryNumber(oldH, out double oh) && ow > 0 && oh > 0)
        {
            sb.Append(" viewBox=\"0 0 ").Append(ow.ToString("0.####", CultureInfo.InvariantCulture)).Append(' ').Append(oh.ToString("0.####", CultureInfo.InvariantCulture)).Append('"');
            if (!hasAspect)
            {
                // With no viewBox the size is the whole coordinate system, and an image drawn at another aspect ratio (a cross-fade() argument
                // rescaled to the cross-fade's size, CSS Images 4 section 2.6.2, or background-size: 100% 100%) is stretched, not letterboxed.
                sb.Append(" preserveAspectRatio=\"none\"");
            }
        }

        if (pixel > 0 && hasViewBox && !hasAspect && viewBox is not null && TryViewBoxRatio(viewBox, out double vbr)
            && (Math.Abs(exactWidth - (exactHeight * vbr)) <= pixel || Math.Abs(exactHeight - (exactWidth / vbr)) <= pixel))
        {
            // The bitmap is the drawn size snapped or rounded up to whole pixels, less than a pixel off the viewport in its shorter direction. Fitting a drawing whose
            // ratio is the viewport's into it with letterboxing would leave a partly covered edge row and column, so it fills the bitmap.
            sb.Append(" preserveAspectRatio=\"none\"");
        }

        if (!hasXmlns)
        {
            sb.Append(" xmlns=\"http://www.w3.org/2000/svg\"");
        }

        if (!hasColor)
        {
            sb.Append(" color=\"rgb(").Append(PaintColor.ToByte(color.R)).Append(',').Append(PaintColor.ToByte(color.G)).Append(',').Append(PaintColor.ToByte(color.B)).Append(")\"");
        }

        sb.Append(" width=\"").Append(width.ToString("0.####", CultureInfo.InvariantCulture)).Append("\" height=\"").Append(height.ToString("0.####", CultureInfo.InvariantCulture)).Append('"');
        return string.Concat(markup.AsSpan(0, open + 4), sb.ToString(), selfClose ? "/" : string.Empty, markup.AsSpan(end));
    }

    private static bool TryViewBoxRatio(string viewBox, out double ratio)
    {
        ratio = 0;
        string[] parts = viewBox.Split(ViewBoxSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4 || !TryNumber(parts[2], out double w) || !TryNumber(parts[3], out double h) || !(w > 0) || !(h > 0))
        {
            return false;
        }

        ratio = w / h;
        return true;
    }

    private static bool TryNumber(string? s, out double v)
    {
        v = 0;
        if (s is null)
        {
            return false;
        }

        s = s.Trim();
        if (s.EndsWith("px", StringComparison.Ordinal))
        {
            s = s.Substring(0, s.Length - 2);
        }

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }
}
