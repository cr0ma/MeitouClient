using Meitou.Data.Ui;
using Meitou.Game.Host.Input;

namespace Meitou.Game.Ui.Kit;

/// <summary>
/// How far a window rises so that the box being edited stays above a platform's on-screen keyboard (docs/android.md "Typing"): one per window,
/// stepped each frame before the window is placed; 0 without a keyboard or an edited box.
/// </summary>
sealed class KeyboardLift
{
    /// <summary>
    /// The gap kept between the edited box and the keyboard, in screen pixels.
    /// </summary>
    const float Gap = 24f;

    /// <summary>
    /// The rise of the last frame, in screen pixels (the edited box was drawn that much higher).
    /// </summary>
    float _lift;

    /// <summary>
    /// The rise for this frame in a viewport <paramref name="viewportH"/> high: the edited box's bottom where it would be without a rise, raised
    /// above the keyboard's top with <see cref="Gap"/>.
    /// </summary>
    public float Step(KitInput input, float viewportH)
    {
        var box = input.EditRect;
        float covered = KeyboardFeed.CoveredHeight;
        if (covered <= 0 || box.Height <= 0)
        {
            _lift = 0;
            return 0;
        }

        float bottom = box.Y + box.Height + _lift;
        _lift = MathF.Max(0, bottom + Gap - (viewportH - covered));
        return _lift;
    }
}
