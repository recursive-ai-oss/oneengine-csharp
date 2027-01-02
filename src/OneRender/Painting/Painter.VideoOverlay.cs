using System.Numerics;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneEngine.Layout;

namespace OneRender.Painting;

public sealed partial class Painter
{
    // What the host draws over a video's picture (captions), as items of this list: blended onto the picture like any other content.
    // False for a patch, which gives up so that the page is painted in full: the items are not the fragment's own.
    private void PaintVideoOverlay(int f, Box box, in BoxGeometry g)
    {
        if (_form is null || !_form.TryGetVideoOverlay(box.Node.SourceIndex, out DisplayList? overlay))
        {
            return;
        }

        RectF cr = g.Content;
        if (cr.IsEmpty || _scopes + 2 > MaxScopes)
        {
            return;
        }

        if (!_running && !_repaintingFrames)
        {
            _frameMet = true;
            return;
        }

        if (g.Shape != 0)
        {
            PushShapeClip(f, in g, EdgeKind.Content, Id2(f, PartFrameClip, 2));
        }
        else if (g.ContentRadii.IsZero)
        {
            _list.PushClipRect(Id2(f, PartFrameClip, 2), cr);
        }
        else
        {
            _list.PushClipRoundedRect(Id2(f, PartFrameClip, 2), cr, g.ContentRadii);
        }

        _list.PushTransform(Id2(f, PartFrameOrigin, 2), Matrix3x2.CreateTranslation(cr.X, cr.Y));
        _list.Append(overlay, _list.IdSalt ^ ((ulong)(f + 1) * 0x9E3779B97F4A7C15UL));
        _list.PopTransform();
        _list.PopClip();
    }
}
