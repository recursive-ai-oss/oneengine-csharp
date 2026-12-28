using System.Runtime.CompilerServices;

namespace OneRender;

// The form-control colors derived from a system palette for a scheme; made once per palette, scheme and forced colors mode.
internal static class FormPalettes
{
    public static Painting.FormPalette Forms(this SystemColorPalette palette, bool dark, bool forced = false)
    {
        var cache = (Painting.FormPalette?[])(palette.Derived ??= new Painting.FormPalette?[4]);
        return cache[(dark ? 1 : 0) + (forced ? 2 : 0)] ??= forced ? Painting.FormPalette.Derive(palette, dark, true) : Painting.FormPalette.Derive(palette, dark);
    }
}
