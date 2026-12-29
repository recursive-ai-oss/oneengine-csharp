using System;
using OneRender.Style;

namespace OneRender.Layout;

/// <summary>The frames a position-area is resolved in: the containing block's and the positioned box's own.</summary>
internal readonly record struct AreaFrames(FlowFrame Frame, FlowFrame Self, bool SelfRtl, bool CbRtl);
