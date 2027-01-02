using OneRender.Paged;
using OneRender.Painting;

namespace OneRender.Pdf;

// Box edges snap to whole CSS px on the sheet, not in the page area: a page whose margins have a fraction (2 cm is 75.59 px) puts a
// box where the same box stands on a page with no margins and that much padding. The content is therefore painted with the fraction
// added before snapping, and placed at the whole px below the margin. Pages that share a fraction share one painted list.
internal sealed class PageShifts
{
    // Named and first pages may each have margins of their own. Past this many the content is painted once, snapped in the page area.
    private const int MaxShifts = 4;

    private readonly List<(double X, double Y)> _shifts = [];
    private DisplayList?[] _lists = [];
    private bool _whole;

    // The shift of the first page.
    public (double X, double Y) First => _shifts.Count > 0 ? _shifts[0] : default;

    public static PageShifts Of(PagedDocument doc)
    {
        var result = new PageShifts();
        for (int i = 0; i < doc.PageCount; i++)
        {
            (double, double) shift = ShiftOf(doc.GetPage(i).Geometry);
            if (!result._shifts.Contains(shift))
            {
                if (result._shifts.Count == MaxShifts)
                {
                    result._shifts.Clear();
                    result._whole = true;
                    break;
                }

                result._shifts.Add(shift);
            }
        }

        result._lists = new DisplayList?[result._shifts.Count];
        return result;
    }

    // The list for a page of this geometry; first is the list already painted with First.
    public DisplayList ListFor(PagedDocument doc, in PageGeometry g, DisplayList first, bool tags, CancellationToken cancellationToken)
    {
        int k = _whole ? 0 : _shifts.IndexOf(ShiftOf(g));
        if (k <= 0)
        {
            return first;
        }

        if (_lists[k] is not { } list)
        {
            _lists[k] = list = new DisplayList();
            doc.PaintContent(list, -_shifts[k].X, -_shifts[k].Y, null, tags, cancellationToken);
        }

        return list;
    }

    // The margins and the region of the list that put a painted px at the whole px below the margin plus its snapped place.
    public (PdfPageSetup Page, RectF Region) Place(in PageGeometry g, PdfPageSetup page, RectF region)
    {
        if (_whole)
        {
            return (page, region);
        }

        (double x, double y) = ShiftOf(g);
        double dx = x >= 0.5 ? 1 : 0, dy = y >= 0.5 ? 1 : 0;
        double left = x == 0 ? 0 : dx - x, top = y == 0 ? 0 : dy - y;
        PdfPageSetup placed = new PdfPageSetup(
            page.Width, page.Height, page.MarginTop + top, Math.Max(0, page.MarginRight - left), Math.Max(0, page.MarginBottom - top), page.MarginLeft + left) { Rotation = page.Rotation };
        return (placed, new RectF(region.X + (float)dx, region.Y + (float)dy, region.Width, region.Height));
    }

    // The fraction of a px by which the page area's corner misses the pixel grid.
    private static (double X, double Y) ShiftOf(in PageGeometry g) => (Fraction(g.MarginLeft), Fraction(g.MarginTop));

    private static double Fraction(double margin)
    {
        double f = margin - Math.Floor(margin);
        return f < 1.0 / 256 || f > 255.0 / 256 ? 0 : f;
    }
}
