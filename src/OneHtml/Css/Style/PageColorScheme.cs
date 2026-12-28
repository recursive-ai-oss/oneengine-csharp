using System;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The page's supported color schemes (HTML Standard, <c>meta name=color-scheme</c>): the schemes an element whose <c>color-scheme</c> is
/// <c>normal</c> uses (CSS Color Adjust 1 section 2). The first <c>meta</c> in tree order of the document tree with a valid value decides.
/// </summary>
internal static class PageColorScheme
{
    public const byte Light = 1;
    public const byte Dark = 2;

    /// <summary>The schemes the page names, as <see cref="Light"/> and <see cref="Dark"/> bits; 0 when it names neither.</summary>
    public static byte Of(Document document)
    {
        // The name array is searched for `meta`, so a page is not walked unless it has more than one.
        ReadOnlySpan<int> names = document.Arena.Name.AsSpan(0, document.NodeCount);
        Node only = default;
        for (int at = 0; at < names.Length; at++)
        {
            int found = names[at..].IndexOf(N.Meta);
            if (found < 0)
            {
                break;
            }

            at += found;
            Node node = document.GetNode(at);
            if (Read(node) is null || node.GetRootNode() != document.Root)
            {
                continue;
            }

            if (!only.IsNull)
            {
                foreach (Node e in document.Root.DescendantElements)
                {
                    if (Read(e) is { } first)
                    {
                        return first;
                    }
                }
            }

            only = node;
        }

        return only.IsNull ? (byte)0 : Read(only)!.Value;
    }

    // The schemes of an HTML meta element named color-scheme with a valid value; null for any other node.
    private static byte? Read(Node node) =>
        node.IsElement && node.Namespace == ElementNamespace.Html && node.LocalName.Equals("meta", StringComparison.Ordinal)
        && string.Equals(node.GetAttribute("name"), "color-scheme", StringComparison.OrdinalIgnoreCase)
        && node.GetAttribute("content") is { } content
            ? Parse(content)
            : null;

    // normal | [ light | dark | <custom-ident> ]+ && only?
    private static byte? Parse(string content)
    {
        string[] words = content.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries);
        byte schemes = 0;
        for (int i = 0; i < words.Length; i++)
        {
            string word = words[i];
            if (!IsIdentifier(word))
            {
                return null;
            }

            if (word.Equals("light", StringComparison.OrdinalIgnoreCase))
            {
                schemes |= Light;
            }
            else if (word.Equals("dark", StringComparison.OrdinalIgnoreCase))
            {
                schemes |= Dark;
            }
            else if (word.Equals("only", StringComparison.OrdinalIgnoreCase))
            {
                if (words.Length == 1 || (i != 0 && i != words.Length - 1) || Array.FindAll(words, static w => w.Equals("only", StringComparison.OrdinalIgnoreCase)).Length > 1)
                {
                    return null;
                }
            }
            else if ((words.Length > 1 && word.Equals("normal", StringComparison.OrdinalIgnoreCase))
                || word.ToLowerInvariant() is "inherit" or "initial" or "unset" or "revert" or "revert-layer" or "default")
            {
                return null;
            }
        }

        return words.Length == 0 ? null : schemes;
    }

    private static bool IsIdentifier(string word)
    {
        if (char.IsAsciiDigit(word[0]) || (word.Length > 1 && word[0] == '-' && char.IsAsciiDigit(word[1])) || word == "-")
        {
            return false;
        }

        foreach (char c in word)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c >= 0x80))
            {
                return false;
            }
        }

        return true;
    }
}
