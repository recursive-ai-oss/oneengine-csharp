using System;

namespace OneRender.Layout;

[Flags]
internal enum OperatorTraits : byte
{
    None = 0,
    Stretchy = 1,
    Symmetric = 2,
    LargeOp = 4,
    MovableLimits = 8,
}

internal enum OperatorForm : byte
{
    Infix,
    Prefix,
    Postfix,
}

/// <summary>The operator dictionary of MathML Core (appendix B): the default spacing and properties of an operator by its text and form.</summary>
internal static partial class MathOperators
{
    // The two-character ASCII operators, in the order that numbers them from U+0320.
    private static readonly string[] AsciiPairs = ["!!", "!=", "&&", "**", "*=", "++", "+=", "--", "-=", "->", "//", "/=", ":=", "<=", "<>", "==", ">=", "||"];

    /// <summary>Spacing before and after, in eighteenths of an em, and the properties of an operator.</summary>
    public readonly record struct Entry(int LeftSpace, int RightSpace, OperatorTraits Traits);

    /// <summary>Whether an operator made of this character stretches along the line rather than across it.</summary>
    public static bool StretchesInline(int codePoint) => Array.BinarySearch(InlineStretch, codePoint) >= 0;

    /// <summary>
    /// The entry of an operator in a form; when <paramref name="anyForm"/> is set and the form has none, the infix, postfix and prefix
    /// forms are tried in turn.
    /// </summary>
    public static Entry Find(ReadOnlySpan<char> content, OperatorForm form, bool anyForm)
    {
        char category = Category(content, form);
        if (category == '\0' && anyForm)
        {
            category = Category(content, OperatorForm.Infix);
            category = category != '\0' ? category : Category(content, OperatorForm.Postfix);
            category = category != '\0' ? category : Category(content, OperatorForm.Prefix);
        }

        return category switch
        {
            'A' => new Entry(5, 5, OperatorTraits.Stretchy),
            'B' => new Entry(4, 4, OperatorTraits.None),
            'C' => new Entry(3, 3, OperatorTraits.None),
            'D' or 'E' or 'K' => new Entry(0, 0, OperatorTraits.None),
            'F' or 'G' => new Entry(0, 0, OperatorTraits.Stretchy | OperatorTraits.Symmetric),
            'H' => new Entry(3, 3, OperatorTraits.Symmetric | OperatorTraits.LargeOp),
            'I' => new Entry(0, 0, OperatorTraits.Stretchy),
            'J' => new Entry(3, 3, OperatorTraits.Symmetric | OperatorTraits.LargeOp | OperatorTraits.MovableLimits),
            'L' => new Entry(3, 0, OperatorTraits.None),
            'M' => new Entry(0, 3, OperatorTraits.None),
            _ => new Entry(5, 5, OperatorTraits.None),
        };
    }

    // The category letter of appendix B, or '\0' for the default category. U+007C and U+223C in infix form take the default one and
    // no other form is tried for them ('*' stands for that).
    private static char Category(ReadOnlySpan<char> content, OperatorForm form)
    {
        int code;
        if (content.Length == 1)
        {
            code = content[0];
            if (code is >= 0x320 and <= 0x3FF)
            {
                return '\0';
            }
        }
        else if (content.Length == 2 && char.IsSurrogatePair(content[0], content[1]))
        {
            code = char.ConvertToUtf32(content[0], content[1]);
            if (code is 0x1EEF0 or 0x1EEF1)
            {
                return form == OperatorForm.Postfix ? 'I' : '\0';
            }

            return '\0';
        }
        else if (content.Length == 2 && content[1] is '\u0338' or '\u20D2')
        {
            code = content[0];
        }
        else if (content.Length == 2)
        {
            int at = -1;
            for (int i = 0; i < AsciiPairs.Length && at < 0; i++)
            {
                at = content.SequenceEqual(AsciiPairs[i]) ? i : -1;
            }

            if (at < 0)
            {
                return '\0';
            }

            code = 0x320 + at;
        }
        else
        {
            return '\0';
        }

        if (form == OperatorForm.Infix && content.Length == 1 && code == '/')
        {
            return 'B'; // as the reference browser and WPT's copy of the dictionary have it
        }

        if (form == OperatorForm.Infix && code is 0x7C or 0x223C)
        {
            return '*';
        }

        (int First, int Last, char Category)[] table = form switch { OperatorForm.Prefix => PrefixTable, OperatorForm.Postfix => PostfixTable, _ => InfixTable };
        int lo = 0, hi = table.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (code < table[mid].First)
            {
                hi = mid - 1;
            }
            else if (code > table[mid].Last)
            {
                lo = mid + 1;
            }
            else
            {
                return table[mid].Category;
            }
        }

        return '\0';
    }
}
