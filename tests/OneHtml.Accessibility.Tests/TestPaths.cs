using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>Finds the repository's <c>testdata</c> folder from the location of this source file.</summary>
internal static class TestPaths
{
    public static string TestData { get; } = Path.GetFullPath(Path.Combine(ThisDirectory(), "..", "..", "testdata"));

    // testdata/ also holds OneRender's folders, which the sweeps over all of OneHtml's test data leave out.
    private static readonly string[] s_renderFolders = ["bevel", "chrome-probes", "env", "flex-nowrap", "fonts", "forms", "forms-probes", "forms-themed", "fuzz", "game-ui", "geomdiff", "grid-lab", "inline-lab", "interaction", "kit-order-direction", "logical-rtl", "media", "range-parts", "raster", "resize", "rtl-controls", "ruby-under", "scroll-controls", "selection", "spelling", "tailwind", "templates", "text-block", "wpt-results"];

    public static IEnumerable<string> HtmlTestDataFiles(string pattern) => Directory.EnumerateFiles(TestData, pattern, SearchOption.AllDirectories)
        .Where(f => Array.IndexOf(s_renderFolders, Path.GetRelativePath(TestData, f).Split(Path.DirectorySeparatorChar)[0]) < 0);

    private static string ThisDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
