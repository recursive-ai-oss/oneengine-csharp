using System.Collections.Generic;
using RecursiveAI.OneEngine;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    private System.Runtime.CompilerServices.StrongBox<RecursiveAI.OneEngine.ComputedStyle>? _typedValues;

    /// <summary>
    /// This style as typed computed values, computed from the cascaded declarations on first use. It holds the
    /// properties in <see cref="StyleProperties.All"/>; its values are those of CSS alone, with no font measured.
    /// </summary>
    public RecursiveAI.OneEngine.ComputedStyle TypedValues
    {
        get
        {
            if (_typedValues is { } done)
            {
                return done.Value;
            }

            // Ancestors first, without recursion: a tree can be very deep.
            var chain = new Stack<ComputedStyle>();
            for (ComputedStyle? s = this; s is not null && s._typedValues is null; s = s.Parent)
            {
                chain.Push(s);
            }

            var builder = new StyleBuilder();
            var environment = new StyleEnvironment { Lengths = Basis.BaseLength, PrefersDark = Basis.MediaDark };
            while (chain.TryPop(out ComputedStyle? style))
            {
                StyleEnvironment own = style.Parent is null ? environment
                    : environment with { Lengths = environment.Lengths with { RootFontSize = style.Root!._typedValues!.Value.Text.FontSize, RootLineHeight = style.Root!._typedValues!.Value.Text.UsedLineHeight } };
                builder.Start(style.Parent?._typedValues!.Value ?? RecursiveAI.OneEngine.ComputedStyle.Initial, style.Parent is null, own);
                // Inherited properties are held by their place among the inherited ones: the parent's value object is
                // the parent's value, anything else was declared here.
                foreach (StyleProperty property in StyleProperties.All)
                {
                    int slot = PropertyIds.InheritedSlot[property.Id];
                    if (slot < 0)
                    {
                        if (style.TryGetOwn(property.Id, out StyleValue declared))
                        {
                            builder.Declare(declared);
                        }
                    }
                    else if (style._inherited[slot] is { } value && !ReferenceEquals(value, style.Parent?._forChildren?[slot]))
                    {
                        builder.Declare(value);
                    }
                }

                style._typedValues = new(builder.Build());
            }

            return _typedValues!.Value;
        }
    }
}
