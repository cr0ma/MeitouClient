using System.Numerics;
using Android.OS;
using Android.Views;
using Meitou.Game.Host.Input;
using EngineButton = Meitou.Game.Host.Input.MouseButton;

namespace Meitou.Android;

/// <summary>
/// Turns the view's touches into the mouse's steps the game plays (<see cref="TouchFeed"/>; docs/android.md "Touch"). One finger is the pointer:
/// a tap is a left click, a drag a left drag, a long press holds the right button until the finger lifts. Two fingers are the camera: a drag
/// pans, a pinch turns the wheel, a twist turns the view, and a tap of both is a right click between them.
/// </summary>
sealed class TouchGestures
{
    #region State

    /// <summary>
    /// How long a still finger rests before the right button goes down, and the longest a two-finger tap lasts.
    /// </summary>
    const int LongPressMs = 400;

    /// <summary>
    /// The pinch that makes one wheel notch, as a share of the screen's height.
    /// </summary>
    const float NotchSpan = 0.06f;

    /// <summary>
    /// The view touched (haptics, its height).
    /// </summary>
    readonly View _view;
    /// <summary>
    /// The movement, in pixels, under which a touch is still a tap.
    /// </summary>
    readonly float _slop;
    /// <summary>
    /// Runs <see cref="_longPress"/> on the interface thread.
    /// </summary>
    readonly Handler _handler = new(Looper.MainLooper!);
    /// <summary>
    /// The long press's timer callback, kept to cancel it.
    /// </summary>
    readonly Action _longPress;
    /// <summary>
    /// Where the first finger went down.
    /// </summary>
    Vector2 _start;
    /// <summary>
    /// The button a single finger holds down now; null while it holds none.
    /// </summary>
    EngineButton? _held;
    /// <summary>
    /// The touch has left its start by more than <see cref="_slop"/>.
    /// </summary>
    bool _moved;
    /// <summary>
    /// Two fingers are down and drive the camera; false again once one of them lifts.
    /// </summary>
    bool _camera;
    /// <summary>
    /// The gesture is over for the fingers still down (a camera gesture's last finger): nothing more until all are up.
    /// </summary>
    bool _spent;
    /// <summary>
    /// The two fingers' midpoint at the last event.
    /// </summary>
    Vector2 _middle;
    /// <summary>
    /// The two fingers' distance at the last event, in pixels.
    /// </summary>
    float _span;
    /// <summary>
    /// The angle of the line through the two fingers at the last event, radians.
    /// </summary>
    float _angle;
    /// <summary>
    /// When the second finger went down (<see cref="MotionEvent.EventTime"/>).
    /// </summary>
    long _cameraSince;

    #endregion

    #region Events

    /// <summary>
    /// Gestures on <paramref name="view"/>.
    /// </summary>
    public TouchGestures(View view)
    {
        _view = view;
        _slop = view.Context is { } context ? ViewConfiguration.Get(context)?.ScaledTouchSlop ?? 16 : 16;
        _longPress = OnLongPress;
    }

    /// <summary>
    /// One touch event of the view.
    /// </summary>
    public void Touch(MotionEvent e)
    {
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                FirstDown(Point(e, 0));
                break;
            case MotionEventActions.PointerDown when e.PointerCount == 2 && !_spent:
                SecondDown(e);
                break;
            case MotionEventActions.Move when _camera && e.PointerCount >= 2:
                MoveCamera(e);
                break;
            case MotionEventActions.Move when !_camera && !_spent:
                MoveFinger(Point(e, 0));
                break;
            case MotionEventActions.PointerUp when _camera:
                EndCamera(e);
                break;
            case MotionEventActions.Up:
                LastUp(Point(e, 0));
                break;
            case MotionEventActions.Cancel:
                Cancel();
                break;
        }
    }

    /// <summary>
    /// Finger <paramref name="index"/>'s point, in the view's pixels.
    /// </summary>
    static Vector2 Point(MotionEvent e, int index) => new(e.GetX(index), e.GetY(index));

    /// <summary>
    /// Adds a step of <paramref name="kind"/> to the game's feed.
    /// </summary>
    static void Add(TouchStepKind kind, Vector2 at, EngineButton button = EngineButton.Left, Vector2 amount = default) =>
        TouchFeed.Add(new TouchStep(kind, button, at, amount));

    #endregion

    #region One finger

    /// <summary>
    /// The first finger: the pointer goes there (hover), and the long press starts counting.
    /// </summary>
    void FirstDown(Vector2 at)
    {
        (_start, _held, _moved, _camera, _spent) = (at, null, false, false, false);
        Add(TouchStepKind.Move, at);
        _handler.PostDelayed(_longPress, LongPressMs);
    }

    /// <summary>
    /// The finger rested: the right button goes down where it is, until it lifts.
    /// </summary>
    void OnLongPress()
    {
        _held = EngineButton.Right;
        _view.PerformHapticFeedback(FeedbackConstants.LongPress);
        Add(TouchStepKind.Press, _start, EngineButton.Right);
    }

    /// <summary>
    /// The finger moved: past the slop without a button yet, the left one goes down at the start (a drag); the pointer follows.
    /// </summary>
    void MoveFinger(Vector2 at)
    {
        if (!_moved && Vector2.Distance(at, _start) <= _slop) return;

        _moved = true;
        _handler.RemoveCallbacks(_longPress);
        if (_held is null)
        {
            _held = EngineButton.Left;
            Add(TouchStepKind.Press, _start);
        }

        Add(TouchStepKind.Move, at);
    }

    /// <summary>
    /// The last finger lifted: the held button comes up there, or a still touch is a left click at its start.
    /// </summary>
    void LastUp(Vector2 at)
    {
        _handler.RemoveCallbacks(_longPress);
        if (_spent || _camera)
        {
            (_spent, _camera) = (false, false);
            return;
        }

        if (_held is { } held)
        {
            Add(TouchStepKind.Move, at);
            Add(TouchStepKind.Release, at, held);
        }
        else
        {
            Add(TouchStepKind.Press, _start);
            Add(TouchStepKind.Release, _start);
        }

        _held = null;
    }

    /// <summary>
    /// The system took the touch away: whatever is held comes up.
    /// </summary>
    void Cancel()
    {
        _handler.RemoveCallbacks(_longPress);
        ReleaseHeld();
        (_camera, _spent) = (false, false);
    }

    /// <summary>
    /// Lets go of the button the single finger holds, at its start.
    /// </summary>
    void ReleaseHeld()
    {
        if (_held is { } held) Add(TouchStepKind.Release, _start, held);
        _held = null;
    }

    #endregion

    #region Two fingers

    /// <summary>
    /// The second finger: the single finger's press ends and the two drive the camera.
    /// </summary>
    void SecondDown(MotionEvent e)
    {
        _handler.RemoveCallbacks(_longPress);
        ReleaseHeld();
        (_camera, _moved, _cameraSince) = (true, false, e.EventTime);
        (_middle, _span, _angle) = Measure(e);
        _start = _middle;
    }

    /// <summary>
    /// The two fingers' midpoint, distance and the angle of the line through them.
    /// </summary>
    static (Vector2 Middle, float Span, float Angle) Measure(MotionEvent e)
    {
        Vector2 a = Point(e, 0), b = Point(e, 1);
        var d = b - a;
        return ((a + b) / 2, d.Length(), MathF.Atan2(d.Y, d.X));
    }

    /// <summary>
    /// The two fingers moved: the midpoint's movement pans, the distance's change turns the wheel, the line's turn turns the view.
    /// </summary>
    void MoveCamera(MotionEvent e)
    {
        var (middle, span, angle) = Measure(e);
        float turn = MathF.IEEERemainder(angle - _angle, MathF.Tau);
        // A twist on the spot moves each finger along an arc of half the span.
        bool still = Vector2.Distance(middle, _start) <= _slop && MathF.Abs(span - _span) <= _slop && MathF.Abs(turn) * span / 2 <= _slop;
        if (!_moved && still) return;

        _moved = true;
        float notches = (span - _span) / (NotchSpan * Math.Max(_view.Height, 1));
        Add(TouchStepKind.Pan, middle, amount: middle - _middle);
        if (notches != 0) Add(TouchStepKind.Wheel, middle, amount: new Vector2(notches, 0));
        if (turn != 0) Add(TouchStepKind.Turn, middle, amount: new Vector2(turn, 0));
        (_middle, _span, _angle) = (middle, span, angle);
    }

    /// <summary>
    /// One of the two fingers lifted: a short still touch of both is a right click between them; the other finger does nothing more.
    /// </summary>
    void EndCamera(MotionEvent e)
    {
        (_camera, _spent) = (false, true);
        if (_moved || e.EventTime - _cameraSince > LongPressMs) return;

        Add(TouchStepKind.Move, _start);
        Add(TouchStepKind.Press, _start, EngineButton.Right);
        Add(TouchStepKind.Release, _start, EngineButton.Right);
    }

    #endregion
}
