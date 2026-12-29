using System.Globalization;
using System.Numerics;
using System.Text;
using OneRender.Painting;

namespace OneRender.Interaction;

/// <summary>Where a view transition is in its life (CSS View Transitions 1 section 6.2).</summary>
public enum ViewTransitionPhase
{
    /// <summary>Started; the old state is taken at the next <see cref="InteractivePage.RunViewTransitionSteps"/>.</summary>
    PendingCapture,

    /// <summary>The old state is taken and the host was asked to run the update callback.</summary>
    UpdateCallbackCalled,

    /// <summary>The pseudo-elements are shown and animate.</summary>
    Animating,

    /// <summary>Finished or skipped.</summary>
    Done,
}

/// <summary>What a view transition asks of the host, or tells it.</summary>
public enum ViewTransitionEventKind
{
    /// <summary>Run the update callback now, then call <see cref="ViewTransition.UpdateCallbackSettled"/>. Raised for every transition, skipped ones too.</summary>
    CallUpdateCallback,

    /// <summary>The pseudo-element tree exists and its animations start: the <c>ready</c> promise resolves.</summary>
    Ready,

    /// <summary>The <c>ready</c> promise rejects; <see cref="ViewTransitionEvent.Error"/> says why.</summary>
    ReadyRejected,

    /// <summary>The transition is over: the <c>finished</c> promise follows the update callback's outcome.</summary>
    Finished,
}

/// <summary>Why a view transition was skipped.</summary>
public enum ViewTransitionError
{
    /// <summary>No error.</summary>
    None,

    /// <summary>Skipped by <see cref="ViewTransition.Skip"/> or by a newer transition (<c>AbortError</c>).</summary>
    Skipped,

    /// <summary>The state could not be captured: two elements with one name, or the viewport changed size (<c>InvalidStateError</c>).</summary>
    InvalidState,

    /// <summary>The update callback failed; its reason is the host's.</summary>
    UpdateFailed,
}

/// <summary>One thing a view transition asks or tells the host.</summary>
/// <param name="Transition">The transition.</param>
/// <param name="Kind">What it asks or tells.</param>
/// <param name="Error">For <see cref="ViewTransitionEventKind.ReadyRejected"/>, why; otherwise none.</param>
public readonly record struct ViewTransitionEvent(ViewTransition Transition, ViewTransitionEventKind Kind, ViewTransitionError Error = ViewTransitionError.None);

/// <summary>The types of a view transition (CSS View Transitions 2), which <c>:active-view-transition-type()</c> matches. A set in insertion order.</summary>
public sealed class ViewTransitionTypeSet : IReadOnlyCollection<string>
{
    private const int Max = 1024;
    private readonly List<string> _types = [];
    private readonly Action _changed;

    internal ViewTransitionTypeSet(IReadOnlyList<string>? types, Action changed)
    {
        foreach (string type in types ?? [])
        {
            if (_types.Count < Max && !_types.Contains(type))
            {
                _types.Add(type);
            }
        }

        _changed = changed;
    }

    /// <summary>The number of types.</summary>
    public int Count => _types.Count;

    /// <summary>Whether the set holds the type, compared character for character.</summary>
    public bool Contains(string type) => _types.Contains(type);

    /// <summary>Adds a type; at most 1,024 are held.</summary>
    public void Add(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_types.Count < Max && !_types.Contains(type))
        {
            _types.Add(type);
            _changed();
        }
    }

    /// <summary>Removes a type.</summary>
    /// <returns>Whether it was there.</returns>
    public bool Remove(string type)
    {
        if (!_types.Remove(type))
        {
            return false;
        }

        _changed();
        return true;
    }

    /// <summary>Removes every type.</summary>
    public void Clear()
    {
        if (_types.Count > 0)
        {
            _types.Clear();
            _changed();
        }
    }

    /// <inheritdoc/>
    public IEnumerator<string> GetEnumerator() => _types.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A view transition of a page (CSS View Transitions 1 and 2, same-document), as <see cref="InteractivePage.StartViewTransition(IReadOnlyList{string}?)"/> makes
/// it. The engine holds no promises and calls no script: it says through <see cref="InteractivePage.TryDequeueViewTransitionEvent"/>
/// when to run the update callback and when the promises settle.
/// </summary>
public sealed class ViewTransition
{
    private readonly InteractivePage _page;

    internal ViewTransition(InteractivePage page, IReadOnlyList<string>? types)
    {
        _page = page;
        Types = new ViewTransitionTypeSet(types, () => page.ViewTransitionTypesChanged(this));
    }

    /// <summary>Where the transition is.</summary>
    public ViewTransitionPhase Phase { get; internal set; }

    /// <summary>The transition's types; changes restyle the page while the transition is active.</summary>
    public ViewTransitionTypeSet Types { get; }

    /// <summary>Why the transition was skipped; none while it runs and when it finished.</summary>
    public ViewTransitionError Error { get; internal set; }

    /// <summary>
    /// For the inbound side of a cross-document transition, once the new state is taken: the address of each picture of the old state that
    /// this page's image source did not have, which the transition shows without it. An empty string stands for pictures that have no
    /// address (a canvas, a video frame, a picture inside a nested document). Empty otherwise.
    /// </summary>
    public IReadOnlyList<string> UnresolvedImages => (IReadOnlyList<string>?)Unresolved ?? [];

    internal List<string>? Unresolved { get; set; }

    internal bool Settled { get; set; }

    /// <summary><c>skipTransition()</c>: ends the transition now. The update callback still runs. Does nothing once done.</summary>
    public void Skip() => _page.SkipViewTransition(this, ViewTransitionError.Skipped);

    /// <summary>
    /// The update callback's promise settled (at once when there is no callback). A fulfilled one takes the new state and builds the
    /// pseudo-elements; a rejected one skips the transition. Call it once, after the <see cref="ViewTransitionEventKind.CallUpdateCallback"/> event.
    /// </summary>
    /// <param name="fulfilled">Whether the promise fulfilled.</param>
    public void UpdateCallbackSettled(bool fulfilled) => _page.ViewTransitionUpdateSettled(this, fulfilled);

    /// <summary>
    /// While true the transition does not finish when its animations end: its pseudo-elements stay, as <c>waitUntil()</c> asks (CSS
    /// View Transitions 2). The default is false. Once false again, the next <see cref="InteractivePage.RunViewTransitionSteps"/> finishes
    /// a transition whose animations are over. <see cref="Skip"/> ends it either way.
    /// </summary>
    public bool KeepsAlive { get; set; }
}

// The border box of a captured element as its group takes it over (section 7.9), with the properties copied from the element.
// BorderDeclarations and BorderStart are its border, which the box holding nested groups takes (CSS View Transitions 2).
internal readonly record struct ViewTransitionGeometry(float Width, float Height, Matrix3x2 Transform, string Properties,
    string BorderDeclarations, Vector2 BorderStart)
{
    // The transform instead of <see cref="Transform"/> when the element stands in 3D, flattened to the plane (a homography).
    public Matrix4x4? Spatial { get; init; }

    // An element scaled to nothing has no picture of itself.
    public bool IsDegenerate => Transform.GetDeterminant() == 0;

    // The declarations of a group, inside the group of the container where one holds it.
    public string Declarations(ViewTransitionGeometry? container = null)
    {
        var text = new StringBuilder("width: ").Append(Number(Width)).Append("px; height: ").Append(Number(Height)).Append("px; transform: ");
        if (container is null && Spatial is { } s)
        {
            text.Append("matrix3d(");
            ReadOnlySpan<float> entries = [s.M11, s.M12, s.M13, s.M14, s.M21, s.M22, s.M23, s.M24, s.M31, s.M32, s.M33, s.M34, s.M41, s.M42, s.M43, s.M44];
            for (int i = 0; i < entries.Length; i++)
            {
                // The perspective entries are small and move the far edge by pixels, so they keep more digits.
                text.Append(i == 0 ? "" : ", ").Append(entries[i].ToString("0.#########", CultureInfo.InvariantCulture));
            }

            return text.Append("); ").Append(Properties).ToString();
        }

        text.Append("matrix(");
        Matrix3x2 m = container is { } holder ? Within(holder) : Transform;
        text.Append(Number(m.M11)).Append(", ").Append(Number(m.M12)).Append(", ").Append(Number(m.M21)).Append(", ").Append(Number(m.M22))
            .Append(", ").Append(Number(m.M31)).Append(", ").Append(Number(m.M32)).Append("); ");
        return text.Append(Properties).ToString();
    }

    // The transform is about the middle of the box, so the whole map from the box to the page has the middle in it.
    private Matrix3x2 ToPage()
    {
        var middle = new Vector2(Width / 2, Height / 2);
        return Matrix3x2.CreateTranslation(-middle) * Transform * Matrix3x2.CreateTranslation(middle);
    }

    // The transform that shows the box where it is from inside the padding box of its container's group.
    private Matrix3x2 Within(ViewTransitionGeometry container)
    {
        if (!Matrix3x2.Invert(container.ToPage(), out Matrix3x2 inverse))
        {
            return Transform;
        }

        Matrix3x2 map = ToPage() * inverse * Matrix3x2.CreateTranslation(-container.BorderStart);
        var middle = new Vector2(Width / 2, Height / 2);
        map.Translation = Vector2.Transform(middle, map) - middle;
        return map;
    }

    private static string Number(float value) => (float.IsFinite(value) ? value : 0).ToString("0.###", CultureInfo.InvariantCulture);
}

// One view transition name of the active transition: a group of the pseudo-element tree.
internal sealed class ViewTransitionGroup(string name)
{
    public readonly string Name = name;
    public IReadOnlyList<string> Classes = [];
    public Picture? Old;
    public ViewTransitionGeometry OldGeometry;
    public Picture? New;
    public ViewTransitionGeometry NewGeometry;

    // The name of the group this one is nested in (CSS View Transitions 2 section 12.5.4), or null.
    public string? OldContainer;
    public string? NewContainer;
    public string? Container => New is null ? OldContainer : NewContainer;

    // For the element of a scoped transition: the axes it clips, which its nested groups are clipped on too (section 12.5.4.4).
    public bool ClipsX;
    public bool ClipsY;
}
