namespace OneRender.Painting;

/// <summary>
/// The depth of one plane of a set of crossing planes: at the point (x, y) of the coordinates its group is pushed in, the plane lies at
/// <c>A·x + B·y + C</c>, larger being nearer the viewer. Depths less than a sixteenth apart count as the same.
/// </summary>
/// <param name="A">The change of depth for one unit of x.</param>
/// <param name="B">The change of depth for one unit of y.</param>
/// <param name="C">The depth at the origin.</param>
/// <param name="Set">Which set the plane belongs to; planes of different sets are not compared. 0 to 16,777,215.</param>
/// <param name="Rank">The plane's place in painting order within its set: at the same depth the higher rank is on top. 0 to 16,777,215.</param>
public readonly record struct PlaneDepth(float A, float B, float C, int Set, int Rank)
{
    internal const int MaxIndex = (1 << 24) - 1;
}
