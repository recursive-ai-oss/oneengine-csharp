using System.Collections.Generic;
using OneRender.Style;

namespace OneRender.Painting;

// CSS Image Animation 1 §2, image-animation. An element that does not animate draws a still frame under a handle of its own, so the
// frame changes of the same image elsewhere leave it alone. "running" plays on the image's shared timeline, like "normal".
public sealed partial class Painter
{
    // Which elements have drawn which image running (pausing one of these holds the frame it is at; any other shows the first), and the
    // frames held. Kept from paint to paint.
    private readonly HashSet<(int Node, string Address)> _played = [];
    private readonly Dictionary<(int Node, string Address), ImageHandle> _held = [];

    private ImageHandle Played(ImageAnimationKind play, int node, string address, ImageHandle shown)
    {
        if (_images is null)
        {
            return shown;
        }

        var key = (node, address);
        switch (play)
        {
            case ImageAnimationKind.Stopped:
                return _images.TryGetStillImage(shown, true, out ImageHandle first) ? first : shown;

            case ImageAnimationKind.Paused:
                // A held handle stops being known when the image is replaced; the new one is then held instead.
                if (_held.TryGetValue(key, out ImageHandle held) && _images.TryGetStillImage(held, false, out held))
                {
                    return held;
                }

                if (!_images.TryGetStillImage(shown, !_played.Contains(key), out ImageHandle still))
                {
                    return shown;
                }

                if (_held.Count < MaxAsked)
                {
                    _held[key] = still;
                }

                return still;

            default:
                if (_held.Count > 0)
                {
                    _held.Remove(key);
                }

                if (_played.Count < MaxAsked)
                {
                    _played.Add(key);
                }

                return shown;
        }
    }
}
