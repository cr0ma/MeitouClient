using System.Collections.Concurrent;
using Silk.NET.Input;
using SilkKey = Silk.NET.Input.Key;

namespace Meitou.Game.Host.Input;

/// <summary>
/// One step of a platform's on-screen keyboard: a typed character, or a key (erase, Enter, the caret's arrows) with no character.
/// </summary>
readonly record struct KeyboardStep(char? Text, SilkKey? Key);

/// <summary>
/// A platform's on-screen keyboard on its way to the game loop (docs/android.md "Typing"): the platform's interface thread adds what is typed, the
/// loop plays it at each frame through the keyboard's own path (<c>GameLoop.StepKeyboard</c>) and says whether a text field takes the keys, so the
/// platform shows the keyboard or hides it.
/// </summary>
static class KeyboardFeed
{
    /// <summary>
    /// The steps not yet played, oldest first.
    /// </summary>
    static readonly ConcurrentQueue<KeyboardStep> Steps = new();

    /// <summary>
    /// Whether a text field took the keys at the last frame; written by the game loop, read by the platform.
    /// </summary>
    static volatile bool s_textWanted;

    /// <summary>
    /// Whether a text field took the keys at the last frame (the platform shows its keyboard while it does).
    /// </summary>
    public static bool TextWanted
    {
        get => s_textWanted;
        internal set => s_textWanted = value;
    }

    /// <summary>
    /// How much of the screen's bottom the on-screen keyboard covers, in screen pixels; 0 while it is hidden. Written by the platform.
    /// </summary>
    public static float CoveredHeight { get; set; }

    /// <summary>
    /// Adds typed text, one step a character; any thread.
    /// </summary>
    public static void Type(string text)
    {
        foreach (char c in text) Steps.Enqueue(new(c, null));
    }

    /// <summary>
    /// Adds a key with no character (<see cref="SilkKey.Backspace"/>, <see cref="SilkKey.Enter"/>, an arrow); any thread.
    /// </summary>
    public static void Press(SilkKey key) => Steps.Enqueue(new(null, key));

    /// <summary>
    /// Takes the oldest step.
    /// </summary>
    internal static bool TryTake(out KeyboardStep step) => Steps.TryDequeue(out step);
}

/// <summary>
/// The keyboard an on-screen keyboard's key goes through the game loop's key path as: no key held, no modifier, no clipboard.
/// </summary>
sealed class OnScreenKeyboard : IKeyboard
{
    /// <summary>
    /// The one instance.
    /// </summary>
    public static readonly OnScreenKeyboard Instance = new();

    /// <inheritdoc/>
    public string Name => "on-screen keyboard";

    /// <inheritdoc/>
    public int Index => 0;

    /// <inheritdoc/>
    public bool IsConnected => true;

    /// <inheritdoc/>
    public IReadOnlyList<SilkKey> SupportedKeys => [];

    /// <inheritdoc/>
    public string ClipboardText { get => ""; set { } }

    /// <inheritdoc/>
    public event Action<IKeyboard, SilkKey, int>? KeyDown { add { } remove { } }

    /// <inheritdoc/>
    public event Action<IKeyboard, SilkKey, int>? KeyUp { add { } remove { } }

    /// <inheritdoc/>
    public event Action<IKeyboard, char>? KeyChar { add { } remove { } }

    /// <inheritdoc/>
    public bool IsKeyPressed(SilkKey key) => false;

    /// <inheritdoc/>
    public bool IsScancodePressed(int scancode) => false;

    /// <inheritdoc/>
    public void BeginInput()
    {
    }

    /// <inheritdoc/>
    public void EndInput()
    {
    }
}
