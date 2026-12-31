namespace OneRender.Layout;

// A ruby column is measured and laid out for the place it takes in a line: the fragment of its bases it holds and where its tab stops
// count from (CSS Ruby 1 section 3.4, CSS Text 3 section 4.2). Nothing measured that way is true anywhere else.
public sealed partial class BlockLayoutEngine : IRubyColumnHost
{
    private readonly List<RubyColumnContext> _rubyColumns = [];

    RubyColumnContext? IRubyColumnHost.RubyColumn => _rubyColumns.Count > 0 ? _rubyColumns[^1] : null;

    void IRubyColumnHost.EnterRubyColumn(RubyColumnContext context)
    {
        _rubyColumns.Add(context);
        _trialNesting++; // table rows are not kept or recalled
        ForgetSizesBelow(context.Column);
    }

    void IRubyColumnHost.LeaveRubyColumn()
    {
        ForgetSizesBelow(_rubyColumns[^1].Column);
        _trialNesting--;
        _rubyColumns.RemoveAt(_rubyColumns.Count - 1);
    }

    private void ForgetSizesBelow(int top)
    {
        int b = top, seen = 0;
        while (b >= 0)
        {
            if ((++seen & 255) == 0)
            {
                _token.ThrowIfCancellationRequested();
            }

            if (b < _minContent.Length)
            {
                _minContent[b] = _maxContent[b] = _textMin[b] = double.NaN;
                if (b < _minInner.Length)
                {
                    _minInner[b] = _maxInner[b] = double.NaN;
                }
            }

            int next = _boxes.FirstChildOf(b);
            while (next < 0 && b != top)
            {
                next = _boxes.NextSiblingOf(b);
                if (next < 0)
                {
                    b = _boxes.ParentOf(b);
                }
            }

            b = next;
        }
    }
}
