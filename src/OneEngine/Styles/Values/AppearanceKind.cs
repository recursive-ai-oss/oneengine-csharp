using System;
using System.Collections.Generic;
using System.Threading;
namespace OneRender.Style;

/// <summary>The <c>appearance</c> property (CSS UI 4 §6.1).</summary>
public enum AppearanceKind : byte
{
    /// <summary><c>auto</c> and the compatibility keywords: the control is drawn natively and sized by its widget rules.</summary>
    Auto,

    /// <summary><c>none</c>: the element is an ordinary box with its CSS border and background.</summary>
    None,

    /// <summary>
    /// <c>menulist-button</c>: native like <see cref="Auto"/>, except that a drop-down select keeps its computed background (the button face)
    /// instead of the field colour (CSS UI 4 §6.1.2: "CSS properties such as color, background-color, and border should not be disregarded").
    /// </summary>
    MenulistButton,

    /// <summary>
    /// <c>base</c> (CSS Forms 1, base appearance): native like <see cref="Auto"/> for the controls that have no base style yet; a button, text field,
    /// text area or color input takes the plain base style (no native look), which author declarations still override.
    /// </summary>
    Base,

    /// <summary>
    /// <c>base-select</c> (CSS Forms 1; HTML rendering of the select element): a select has its base appearance, an ordinary box with a picker that
    /// pops out of it. Other elements treat it as <see cref="Auto"/>.
    /// </summary>
    BaseSelect
}
