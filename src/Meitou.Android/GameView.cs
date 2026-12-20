using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Meitou.Game.Host.Input;
using SilkKey = Silk.NET.Input.Key;

namespace Meitou.Android;

/// <summary>
/// The surface view the game draws into, which also takes the system's on-screen keyboard (docs/android.md "Typing"): while a text field of the game
/// takes the keys (<see cref="KeyboardFeed.TextWanted"/>) the keyboard is shown, and what is typed goes to the game loop through
/// <see cref="KeyboardFeed"/>; a hardware keyboard's keys go the same way.
/// </summary>
sealed class GameView : SurfaceView
{
    /// <summary>
    /// How often the view asks whether the game wants text.
    /// </summary>
    const int PollMilliseconds = 150;

    /// <summary>
    /// Whether the view has asked for the keyboard to be shown (and not since for it to be hidden).
    /// </summary>
    bool _keyboardShown;

    /// <summary>
    /// A view that can take the keyboard's focus.
    /// </summary>
    public GameView(Context context) : base(context)
    {
        Focusable = true;
        FocusableInTouchMode = true;
    }

    /// <summary>
    /// The view takes text: the system offers it its keyboard.
    /// </summary>
    public override bool OnCheckIsTextEditor() => true;

    /// <summary>
    /// The keyboard's connection: plain text without suggestions or a composing word (the visible-password variant makes keyboards commit each
    /// character as it is typed), no full-screen extract editor in landscape, and Done as Enter.
    /// </summary>
    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
    {
        if (outAttrs is not null)
        {
            outAttrs.InputType = InputTypes.ClassText | InputTypes.TextVariationVisiblePassword | InputTypes.TextFlagNoSuggestions;
            outAttrs.ImeOptions = ImeFlags.NoExtractUi | ImeFlags.NoFullscreen | (ImeFlags)ImeAction.Done;
        }

        return new GameInputConnection(this);
    }

    /// <summary>
    /// Starts asking the game, while the view is shown, whether a text field takes the keys.
    /// </summary>
    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        PostDelayed(FollowTextFocus, PollMilliseconds);
    }

    /// <summary>
    /// A hardware keyboard's key, or one an on-screen keyboard sends as a key: an erase, Enter, an arrow or a character; the system keeps the others
    /// (Back is the game's Escape through <see cref="BackGesture"/>).
    /// </summary>
    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (GameKey(keyCode) is { } key)
        {
            KeyboardFeed.Press(key);
            return true;
        }

        if (e is not null && e.UnicodeChar is var unicode and > 0 && !char.IsControl((char)unicode))
        {
            KeyboardFeed.Type(char.ConvertFromUtf32(unicode));
            return true;
        }

        return base.OnKeyDown(keyCode, e);
    }

    /// <summary>
    /// The game's key for Android's <paramref name="keyCode"/>, for the keys a text field uses; null for the others.
    /// </summary>
    internal static SilkKey? GameKey(Keycode keyCode) => keyCode switch
    {
        Keycode.Del => SilkKey.Backspace,
        Keycode.ForwardDel => SilkKey.Delete,
        Keycode.Enter or Keycode.NumpadEnter => SilkKey.Enter,
        Keycode.DpadLeft => SilkKey.Left,
        Keycode.DpadRight => SilkKey.Right,
        Keycode.MoveHome => SilkKey.Home,
        Keycode.MoveEnd => SilkKey.End,
        Keycode.Tab => SilkKey.Tab,
        _ => null,
    };

    /// <summary>
    /// A finger was lifted from the view: the keyboard comes back if it was closed (Back) while a text field still takes the keys.
    /// </summary>
    internal void Touched()
    {
        if (KeyboardFeed.TextWanted) ShowKeyboard(true);
    }

    /// <summary>
    /// Shows the keyboard when a text field of the game has taken the keys, hides it when none has, and asks again later.
    /// </summary>
    void FollowTextFocus()
    {
        if (!IsAttachedToWindow) return;

        bool wanted = KeyboardFeed.TextWanted;
        if (wanted != _keyboardShown) ShowKeyboard(wanted);
        KeyboardFeed.CoveredHeight = KeyboardHeight();
        PostDelayed(FollowTextFocus, PollMilliseconds);
    }

    /// <summary>
    /// How much of the view's bottom the keyboard covers now, in pixels (the view fills the screen, as the game's surface does).
    /// </summary>
    float KeyboardHeight() => RootWindowInsets?.GetInsets(WindowInsets.Type.Ime()).Bottom ?? 0;

    /// <summary>
    /// Shows or hides the system's keyboard for this view.
    /// </summary>
    void ShowKeyboard(bool show)
    {
        if (Context?.GetSystemService(Context.InputMethodService) is not InputMethodManager keyboard) return;

        _keyboardShown = show;
        if (!show)
        {
            keyboard.HideSoftInputFromWindow(WindowToken, HideSoftInputFlags.None);
            return;
        }

        RequestFocus();
        keyboard.RestartInput(this);
        keyboard.ShowSoftInput(this, ShowFlags.Implicit);
    }
}

/// <summary>
/// The on-screen keyboard's connection to <see cref="GameView"/>: committed text, erases and Done go to <see cref="KeyboardFeed"/>.
/// </summary>
sealed class GameInputConnection(GameView view) : BaseInputConnection(view, false)
{
    /// <summary>
    /// Typed text.
    /// </summary>
    public override bool CommitText(Java.Lang.ICharSequence? text, int newCursorPosition)
    {
        if (text?.ToString() is { Length: > 0 } typed) KeyboardFeed.Type(typed);
        return true;
    }

    /// <summary>
    /// An erase: <paramref name="beforeLength"/> characters before the caret and <paramref name="afterLength"/> after it.
    /// </summary>
    public override bool DeleteSurroundingText(int beforeLength, int afterLength)
    {
        for (int i = 0; i < beforeLength; i++) KeyboardFeed.Press(SilkKey.Backspace);
        for (int i = 0; i < afterLength; i++) KeyboardFeed.Press(SilkKey.Delete);
        return true;
    }

    /// <summary>
    /// The keyboard's action key (Done): Enter.
    /// </summary>
    public override bool PerformEditorAction(ImeAction actionCode)
    {
        KeyboardFeed.Press(SilkKey.Enter);
        return true;
    }
}
