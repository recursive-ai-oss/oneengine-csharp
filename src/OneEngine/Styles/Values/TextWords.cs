using System;
using System.Collections.Generic;
using System.Text;
namespace OneRender.Style;

// Keyword lists whose indices are computed values; layout and the computed style share them.
internal static class TextWords
{
    public static readonly string[] RubyAlign = ["space-around", "start", "center", "space-between"];
    public static readonly string[] RubyPosition = ["alternate", "alternate under", "over", "under", "inter-character"];
    public static readonly string[] RubyOverhang = ["auto", "none", "spaces"];
    public static readonly string[] RubyMerge = ["separate", "merge", "auto"];
}
