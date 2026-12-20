using System.Collections.Concurrent;
using System.Numerics;

namespace Meitou.Game.Host.Input;

/// <summary>
/// What a <see cref="TouchStep"/> does.
/// </summary>
enum TouchStepKind
{
    /// <summary>
    /// The pointer moves to the step's point.
    /// </summary>
    Move,

    /// <summary>
    /// The step's button goes down at its point.
    /// </summary>
    Press,

    /// <summary>
    /// The step's button comes up at its point.
    /// </summary>
    Release,

    /// <summary>
    /// The wheel turns at the step's point by the notches in the amount's X (positive away from the user: zooms in).
    /// </summary>
    Wheel,

    /// <summary>
    /// The ground under the fingers follows them by the amount, in screen pixels.
    /// </summary>
    Pan,

    /// <summary>
    /// The view turns about the vertical by the radians in the amount's X (positive to the left).
    /// </summary>
    Turn,

    /// <summary>
    /// The platform's back gesture: Escape to the game's interface (the open window closes, else the game menu opens).
    /// </summary>
    Back,
}

/// <summary>
/// One step of a touch screen's gestures, in screen pixels (docs/android.md "Touch").
/// </summary>
readonly record struct TouchStep(TouchStepKind Kind, MouseButton Button, Vector2 At, Vector2 Amount);

/// <summary>
/// The touch screen's gestures on their way to the game loop: the platform's interface thread adds steps as they happen, the loop plays them at
/// each frame through the pointer's own path (<c>GameLoop.StepTouch</c>).
/// </summary>
static class TouchFeed
{
    /// <summary>
    /// The steps not yet played, oldest first.
    /// </summary>
    static readonly ConcurrentQueue<TouchStep> Steps = new();

    /// <summary>
    /// Adds a step; any thread.
    /// </summary>
    public static void Add(TouchStep step) => Steps.Enqueue(step);

    /// <summary>
    /// The oldest step, left in the queue.
    /// </summary>
    internal static bool TryPeek(out TouchStep step) => Steps.TryPeek(out step);

    /// <summary>
    /// Drops the oldest step.
    /// </summary>
    internal static void Drop() => Steps.TryDequeue(out _);
}
