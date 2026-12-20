namespace Meitou.Game.Rendering.Display;

/// <summary>
/// Hands the display's external surface (<see cref="VulkanDisplay.External"/>) back to its owner and a new one in, while the game runs: the
/// owner's thread says the surface is going and waits for the display to let go of it; the display follows at its next frame
/// (<see cref="VulkanDisplay.BeginFrame"/>) and shows nothing until a new surface is given (docs/android.md "The window").
/// </summary>
public static class ExternalSurfaceGate
{
    /// <summary>
    /// Guards the fields below.
    /// </summary>
    static readonly Lock Gate = new();
    /// <summary>
    /// Set while the display holds no surface the owner still wants back.
    /// </summary>
    static readonly ManualResetEventSlim Released = new(true);
    /// <summary>
    /// The display made its device on an external surface and holds one now.
    /// </summary>
    static bool s_held;
    /// <summary>
    /// The owner took its surface away and has given no other yet.
    /// </summary>
    static bool s_away;
    /// <summary>
    /// The surface given after one was taken away, until the display takes it.
    /// </summary>
    static ExternalSurface? s_next;

    /// <summary>
    /// The owner's surface is going: waits up to <paramref name="wait"/> for the display to destroy its swapchain and Vulkan surface. False
    /// when it has not by then, or holds none yet (still starting): the owner must not release the surface under it.
    /// </summary>
    public static bool TakeAway(TimeSpan wait)
    {
        lock (Gate)
        {
            if (!s_held) return false;

            s_away = true;
            s_next = null;
            Released.Reset();
        }

        return Released.Wait(wait);
    }

    /// <summary>
    /// The owner has a surface again: the display shows its frames there from its next frame.
    /// </summary>
    public static void Give(ExternalSurface surface)
    {
        lock (Gate)
        {
            s_next = surface;
            s_away = false;
        }
    }

    /// <summary>
    /// The display holds its first surface.
    /// </summary>
    internal static void Hold()
    {
        lock (Gate) s_held = true;
    }

    /// <summary>
    /// Whether the owner wants the surface the display holds back.
    /// </summary>
    internal static bool Away
    {
        get
        {
            lock (Gate) return s_away;
        }
    }

    /// <summary>
    /// The display let go of its surface: the owner's wait ends.
    /// </summary>
    internal static void Release()
    {
        lock (Gate) s_held = false;
        Released.Set();
    }

    /// <summary>
    /// The surface given since the last was taken away, which the display now holds; null while none was.
    /// </summary>
    internal static ExternalSurface? TakeNext()
    {
        lock (Gate)
        {
            var next = s_next;
            s_next = null;
            if (next is not null) s_held = true;
            return next;
        }
    }
}
