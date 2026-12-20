using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// A list scrolled by dragging a finger over it, on top of <see cref="KitInput.Scroll"/> (wheel and bar) under the same id. A press that
/// moves past <see cref="Slop"/> is a drag, and the row under it must not take the lift as a tap (<see cref="Dragged"/>).
/// </summary>
internal sealed class TouchDragScroll(ulong id)
{
    /// <summary>
    /// How far, in design units, a finger moves before its press counts as a drag.
    /// </summary>
    const float Slop = 14f;

    /// <summary>
    /// The scroll offset and the pointer's height when the finger went down.
    /// </summary>
    float _fromOffset, _fromY;

    /// <summary>
    /// The finger went down inside the list and is still down, or lifted this frame.
    /// </summary>
    bool _held;

    /// <summary>
    /// The current press scrolled the list; holds through the frame of the lift.
    /// </summary>
    public bool Dragged { get; private set; }

    /// <summary>
    /// Follows the finger over <paramref name="view"/> and returns the offset into a content of <paramref name="contentHeight"/>.
    /// </summary>
    public float Update(KitCanvas canvas, UiRect view, float contentHeight)
    {
        var input = canvas.Input;
        if (input.LeftJustPressed) Begin(input, view);
        else if (!input.LeftDown && !input.LeftJustReleased) _held = Dragged = false;

        if (_held && input.LeftDown) Follow(canvas, MathF.Max(0f, contentHeight - view.Height));

        return input.Scroll(id, view, contentHeight, stepPx: 60f * canvas.Scale);
    }

    /// <summary>
    /// Notes a press: where the list and the finger were.
    /// </summary>
    void Begin(KitInput input, UiRect view)
    {
        _held = !input.BlockedByWindow && input.PointerIn(view);
        _fromOffset = input.ScrollOffset(id);
        _fromY = input.Pointer.Y;
        Dragged = false;
    }

    /// <summary>
    /// Moves the list with the held finger once it has left the slop, up to <paramref name="maxOffset"/>.
    /// </summary>
    void Follow(KitCanvas canvas, float maxOffset)
    {
        float moved = canvas.Input.Pointer.Y - _fromY;
        if (MathF.Abs(moved) > Slop * canvas.Scale) Dragged = true;
        if (Dragged) canvas.Input.SetScroll(id, Math.Clamp(_fromOffset - moved, 0f, maxOffset));
    }
}
