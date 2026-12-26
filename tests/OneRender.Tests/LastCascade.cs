using OneRender.Image;
using OneRender.Interaction;

namespace OneRender.Tests;

// The cascade keeps, per thread, what it last styled, and a change that styles nothing again leaves that in place. A test that asks
// whether a page lets go of a document styles another one first, so that only the page's own references are left.
internal static class LastCascade
{
    public static void Replace() =>
        InteractivePage.Create("<!DOCTYPE html><p>x", new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 }).Dispose();
}
