using OneRender.Style;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    /// <summary>
    /// The position option in use, as <c>anchored(fallback)</c> container queries compare it (CSS Anchor Positioning 2 §2.3.1): none, a
    /// <c>@position-try</c> name with its try tactics, or a position area compared as the part of the containing block it selects.
    /// </summary>
    internal sealed record AnchoredFallback : AppliedFallback
    {
        public static readonly AnchoredFallback None = new();

        private bool Applied { get; init; }

        private string? Name { get; init; }

        private int Tactics { get; init; }

        private bool IsArea { get; init; }

        private (int X0, int X1, int Y0, int Y1) Tracks { get; init; }

        private AreaFrames Frames { get; init; }

        /// <summary>The record for <paramref name="option"/> (null for none); <paramref name="had"/> itself when it says the same.</summary>
        public static AppliedFallback Of(AppliedFallback? had, TryOption? option, in AreaFrames frames)
        {
            if (option is null)
            {
                return None;
            }

            (int, int, int, int) tracks = default;
            if (option.IsArea)
            {
                AreaTracks(in option.Area, option.Tactics, in frames, out _, out int x0, out int x1, out int y0, out int y1);
                tracks = (x0, x1, y0, y1);
            }

            var now = new AnchoredFallback
            {
                Applied = true,
                Name = option.Name,
                Tactics = TryOption.Pack(option.Tactics),
                IsArea = option.IsArea,
                Tracks = tracks,
                Frames = option.IsArea ? frames : default,
            };
            return now.Equals(had) ? had! : now;
        }

        public override bool Matches(AnchoredQuery query)
        {
            if (query.Boolean || query.None)
            {
                return Applied == query.Boolean;
            }

            if (!query.Area.IsSet)
            {
                return Applied && !IsArea && Tactics == query.Tactics && string.Equals(Name, query.Name, StringComparison.Ordinal);
            }

            if (!IsArea)
            {
                return false;
            }

            // Logical keywords of the query are read in the same frames as those of the option.
            AreaFrames frames = Frames;
            PositionAreaSpec area = query.Area;
            AreaTracks(in area, [], in frames, out int first, out int x0, out int x1, out int y0, out int y1);

            // "first" is the axis (0 x, 1 y) the first keyword names; an "any" keyword matches whatever that axis holds.
            bool anyFirst = area.First.Pos == AreaKeyword.Any, anySecond = area.Second.Pos == AreaKeyword.Any;
            bool anyX = first == 0 ? anyFirst : anySecond, anyY = first == 0 ? anySecond : anyFirst;
            return (anyX || (x0 == Tracks.X0 && x1 == Tracks.X1)) && (anyY || (y0 == Tracks.Y0 && y1 == Tracks.Y1));
        }
    }
}
