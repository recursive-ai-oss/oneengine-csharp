namespace RecursiveAI.OneEngine.Layout;

/// <summary>A rectangle in CSS pixels.</summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    /// <summary>True if it covers nothing.</summary>
    public bool IsEmpty => !(Width > 0 && Height > 0);
}
