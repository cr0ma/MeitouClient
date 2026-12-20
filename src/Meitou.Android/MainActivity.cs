using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Meitou.Game.Rendering.Display;
using Meitou.Game.Rendering.Gpu.Core;

namespace Meitou.Android;

/// <summary>
/// The prototype's one screen (docs/android.md): a full-screen <see cref="SurfaceView"/> the game's Vulkan device draws into, landscape, kept on.
/// The platform checks run at start and once the device is made; the game starts when Kenshi's files are on the phone (<see cref="AndroidGame"/>).
/// </summary>
[Activity(Label = "MeitouClient", MainLauncher = true, Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard)]
public sealed class MainActivity : Activity, ISurfaceHolderCallback
{
    /// <summary>
    /// The command line the game starts with on a phone: the desktop's low-end preset and the lowest texture quality, as the agents' runs use
    /// (CLAUDE.md "Running the game"), at the render scale that holds the game's 30 frames a second on a Pixel 9 (docs/android.md, "The window").
    /// </summary>
    internal static readonly string[] LaunchArguments = ["--low-end", "--texture-quality", "4", "--render-scale", "0.67"];

    /// <summary>
    /// How long the game has to give its surface back: under Android's limit for a callback on the interface thread (5 s).
    /// </summary>
    static readonly TimeSpan SurfaceHandBack = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The checks' results, kept across surfaces.
    /// </summary>
    readonly PlatformChecks _checks = new();
    /// <summary>
    /// The window of the surface now; null without one.
    /// </summary>
    AndroidWindow? _window;
    /// <summary>
    /// The checks' display drawing into <see cref="_window"/>; null without one, or while the game draws there.
    /// </summary>
    AndroidDisplay? _display;
    /// <summary>
    /// The game, when Kenshi's files are on the phone; null otherwise.
    /// </summary>
    AndroidGame? _game;

    /// <summary>
    /// Shows the surface view and runs the checks that need no device.
    /// </summary>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        var view = new GameView(this);
        view.Holder?.AddCallback(this);
        var gestures = new TouchGestures(view);
        view.Touch += (_, e) =>
        {
            if (e.Event is { } touch) gestures.Touch(touch);
            if (e.Event?.ActionMasked == MotionEventActions.Up) view.Touched();
            e.Handled = true;
        };
        SetContentView(view);
        UseServerProcess();
        AskLocalNetwork();
        UseWholeScreen();
        OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackGesture());
        UseDataFolder();
        _checks.RunRuntimeChecks(LaunchArguments);
        FindGame();
        if (_game is { DrawsToWindow: false }) _game.Start(LaunchArguments);
    }

    /// <summary>
    /// The Multiplayer window's Host starts its server in the app's own <c>:server</c> process (<see cref="AndroidHostedServer"/>): Android starts no
    /// executable of the app's.
    /// </summary>
    void UseServerProcess()
    {
        var context = ApplicationContext ?? this;
        Meitou.Game.Multiplayer.GameRelaunch.ServerStarter = (arguments, environment) => AndroidHostedServer.Start(context, arguments, environment);
    }

    /// <summary>
    /// The local network permission (Android 17), without which a server or player on the same Wi-Fi cannot be reached: asked once at start
    /// while not granted.
    /// </summary>
    void AskLocalNetwork()
    {
        const string permission = "android.permission.ACCESS_LOCAL_NETWORK";
        if (Build.VERSION.SdkInt < (BuildVersionCodes)37 || CheckSelfPermission(permission) == Permission.Granted) return;

        RequestPermissions([permission], 1);
    }

    /// <summary>
    /// Hides the status and navigation bars (a swipe from the edge shows them for a moment) and draws beside the camera cutout too.
    /// </summary>
    void UseWholeScreen()
    {
        if (Window is not { } window) return;

        if (window.Attributes is { } attributes)
        {
            attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Always;
            window.Attributes = attributes;
        }

        if (window.InsetsController is not { } insets) return;

        insets.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
        insets.Hide(WindowInsets.Type.SystemBars());
    }

    /// <summary>
    /// Meitou's data folder (settings, saves, logs) in the external files folder, where it can be reached over USB; set before anything reads it,
    /// as the first read keeps it (<see cref="Meitou.Content.DataFolder.Root"/>).
    /// </summary>
    void UseDataFolder()
    {
        if (GetExternalFilesDir(null)?.AbsolutePath is not { } files) return;

        Meitou.Content.DataFolder.Use(Path.Combine(files, "Meitou"));
    }

    /// <summary>
    /// The game, when Kenshi's files have been copied to the phone (<see cref="AndroidGame.InstallFolder"/>).
    /// </summary>
    void FindGame()
    {
        if (GetExternalFilesDir(null)?.AbsolutePath is not { } files) return;

        var game = new AndroidGame(files);
        _checks.Line(game.HasInstall, $"kenshi install {(game.HasInstall ? "found" : "missing")} at {game.InstallFolder}");
        if (game.HasInstall) _game = game;
    }

    /// <summary>
    /// A new surface: its native window, and the game drawing into it (started now, once there is a surface), else the checks' display.
    /// </summary>
    public void SurfaceCreated(ISurfaceHolder holder)
    {
        if (holder.Surface is not { } surface) return;

        _window = new AndroidWindow(surface);
        if (_game is { DrawsToWindow: true, Started: false })
        {
            _game.Start(LaunchArguments, _window);
            return;
        }

        if (_game is { DrawsToWindow: true })
        {
            AndroidGame.Resume(_window);
            return;
        }

        _display = new AndroidDisplay(_window, _checks.StatusColour, DeviceReady);
        _display.Start();
    }

    /// <summary>
    /// Nothing: the display reads the window's size every frame and remakes the swapchain when it changed.
    /// </summary>
    public void SurfaceChanged(ISurfaceHolder holder, global::Android.Graphics.Format format, int width, int height)
    {
    }

    /// <summary>
    /// The surface is going: whoever draws on it lets go (the checks' display stops; the game gives its Vulkan surface back and draws nothing
    /// until the next one) before its native window is released, as Android requires. A game that does not let go in time (a long load
    /// step holds its frame thread, or its display is not made yet) ends with the app.
    /// </summary>
    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        if (_game is { DrawsToWindow: true, Started: true } && !ExternalSurfaceGate.TakeAway(SurfaceHandBack))
        {
            SaveReport();
            Java.Lang.JavaSystem.Exit(0);
        }

        _display?.Stop();
        _display = null;
        _window?.Dispose();
        _window = null;
        SaveReport();
    }

    /// <summary>
    /// The device is made (on the frame thread): its checks, then the report saved.
    /// </summary>
    void DeviceReady(VulkanDevice device)
    {
        _checks.RunDeviceChecks(device);
        SaveReport();
    }

    /// <summary>
    /// Writes the checks' report to <c>checks.txt</c> in the app's external files folder (Android/data/&lt;app&gt;/files, reachable over USB).
    /// </summary>
    void SaveReport()
    {
        if (GetExternalFilesDir(null)?.AbsolutePath is not { } folder) return;

        File.WriteAllText(Path.Combine(folder, "checks.txt"), _checks.Report);
    }
}
