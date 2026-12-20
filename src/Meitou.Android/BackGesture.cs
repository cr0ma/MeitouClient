using Android.Window;
using Meitou.Game.Host.Input;

namespace Meitou.Android;

/// <summary>
/// Takes Android's back gesture (a swipe from the screen's edge) as the game's Escape (<see cref="TouchStepKind.Back"/>): left to the system
/// it finishes the activity, and the game ends with it, unsaved (docs/android.md "Touch").
/// </summary>
sealed class BackGesture : Java.Lang.Object, IOnBackInvokedCallback
{
    /// <summary>
    /// The gesture was made.
    /// </summary>
    public void OnBackInvoked() => TouchFeed.Add(new TouchStep(TouchStepKind.Back, MouseButton.Left, default, default));
}
