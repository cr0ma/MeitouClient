using Meitou.Content;
using Meitou.Game.Host;
using Meitou.Game.Rendering.Display;
using Meitou.Game.Rendering.Gpu;
using Silk.NET.Maths;

namespace Meitou.Android;

/// <summary>
/// The game itself on the phone (docs/android.md "Running the game"): Kenshi's files copied from a PC install into the app's external files
/// folder, Meitou's data folder beside them (<see cref="MainActivity"/> sets it), and the desktop's <c>Program.Run</c> on a thread of its own.
/// By default the game draws into the app's window; <see cref="ArgumentsFile"/> picks another mode (<c>--no-gpu</c>: the simulation alone).
/// </summary>
sealed class AndroidGame
{
    /// <summary>
    /// The game thread's stack: the desktop's main thread has 8 MB, an Android thread 1 MB by default.
    /// </summary>
    const int StackBytes = 16 << 20;

    /// <summary>
    /// The app's external files folder.
    /// </summary>
    readonly string _files;

    /// <summary>
    /// A game for the app whose external files folder is <paramref name="files"/>.
    /// </summary>
    public AndroidGame(string files) => _files = files;

    /// <summary>
    /// Where Kenshi's install is copied to: <c>Kenshi/</c> in the external files folder, with <c>data/</c> and <c>mods/</c>.
    /// </summary>
    public string InstallFolder => Path.Combine(_files, "Kenshi");

    /// <summary>
    /// The control channel's folder (docs/agent-playtest.md), driven over adb.
    /// </summary>
    public string ControlFolder => Path.Combine(_files, "control");

    /// <summary>
    /// The game's arguments after the launch preset when <see cref="ArgumentsFile"/> is missing: a new game, drawn into the app's window (no window
    /// of the game's own, <c>--headless</c>, with the view's surface as <see cref="VulkanDisplay.External"/>).
    /// </summary>
    static readonly string[] DefaultArguments = ["--headless", "--new-game"];

    /// <summary>
    /// <c>args.txt</c> in the external files folder: the game's arguments after the launch preset, one per line, in place of
    /// <see cref="DefaultArguments"/> (pushed over adb to try a mode, e.g. <c>--headless</c>, without a new APK).
    /// </summary>
    public string ArgumentsFile => Path.Combine(_files, "args.txt");

    /// <summary>
    /// The game draws into the app's window (not <c>--no-gpu</c>), so it starts once the view has a surface.
    /// </summary>
    public bool DrawsToWindow => !ModeArguments().Contains("--no-gpu");

    /// <summary>
    /// <see cref="Start"/> ran.
    /// </summary>
    public bool Started { get; private set; }

    /// <summary>
    /// Kenshi's files are there.
    /// </summary>
    public bool HasInstall => GameInstall.IsValid(InstallFolder);

    /// <summary>
    /// Why the game ended: its exit code, or the exception; null while it runs or before <see cref="Start"/>.
    /// </summary>
    public string? Ended { get; private set; }

    /// <summary>
    /// Starts the game on its own thread with <paramref name="launchArguments"/>, then <see cref="ArgumentsFile"/>'s or
    /// <see cref="DefaultArguments"/>, and the control channel.
    /// </summary>
    public void Start(string[] launchArguments) => Start(launchArguments, null);

    /// <summary>
    /// <see cref="Start(string[])"/>, drawing into <paramref name="window"/> when given (<see cref="DrawsToWindow"/>).
    /// </summary>
    public void Start(string[] launchArguments, AndroidWindow? window)
    {
        Started = true;
        if (window is not null) VulkanDisplay.External = Surface(window);
        Environment.SetEnvironmentVariable("KENSHI_PATH", InstallFolder);
        UseMaliRecording();
        Directory.CreateDirectory(ControlFolder);
        string[] arguments = [.. launchArguments, .. ModeArguments(), "--control-dir", ControlFolder];
        Console.WriteLine("android   game arguments: " + string.Join(' ', arguments));
        var thread = new Thread(() => Run(arguments), StackBytes) { Name = "meitou-game", IsBackground = true };
        thread.Start();
    }

    /// <summary>
    /// The view has a surface again after <see cref="ExternalSurfaceGate.TakeAway"/>: the running game shows its frames on
    /// <paramref name="window"/>.
    /// </summary>
    public static void Resume(AndroidWindow window) => ExternalSurfaceGate.Give(Surface(window));

    /// <summary>
    /// <paramref name="window"/> as the display's surface: its instance extensions, its Vulkan surface and its size now.
    /// </summary>
    static ExternalSurface Surface(AndroidWindow window) => new(
        AndroidWindow.InstanceExtensions,
        instance => window.CreateSurface(Silk.NET.Vulkan.Vk.GetApi(), instance),
        () => new Vector2D<int>(window.Width, window.Height));

    /// <summary>
    /// Under this much memory the game's methods are compiled when first called, not all ahead (<c>--no-precompile</c>): the code of every
    /// method is memory a phone of 6 GB does not have (docs/android.md "Memory").
    /// </summary>
    const long PrecompileBytes = 8L << 30;

    /// <summary>
    /// The launch arguments a phone of <paramref name="totalBytes"/> of memory adds, and the video memory the game may count on: a quarter of
    /// the phone's, as the GPU shares it and the drivers report more than there is (9.4 GB on a 5.6 GB phone). Before the first device is made.
    /// </summary>
    public static string[] MemoryArguments(long totalBytes)
    {
        long budgetMb = Math.Max(totalBytes >> 22, 512);
        Environment.SetEnvironmentVariable("MEITOU_VRAM_BUDGET_MB", budgetMb.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.WriteLine($"android   memory {totalBytes >> 20} MB, video memory budget {budgetMb} MB");
        return totalBytes < PrecompileBytes ? ["--no-precompile"] : [];
    }

    /// <summary>
    /// How the commands are recorded on the Pixel 9's Mali-G715 (driver 54.3.0, docs/android.md "Drawing"): every segment inline in the frame's
    /// command buffer (<see cref="Recording.Mode"/> 0), and no GPU timestamps, which crash the driver inside a rendering instance.
    /// </summary>
    static void UseMaliRecording()
    {
        Recording.Mode = 0;
        Recording.Timestamps = false;
    }

    /// <summary>
    /// <see cref="ArgumentsFile"/>'s lines without blanks, or <see cref="DefaultArguments"/> without the file.
    /// </summary>
    string[] ModeArguments()
    {
        if (!File.Exists(ArgumentsFile)) return DefaultArguments;

        return File.ReadAllLines(ArgumentsFile)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
    }

    /// <summary>
    /// The game thread: the desktop's entry, and how it ended, kept in <c>last-exit.txt</c> of the data folder. The app ends with the game
    /// (Exit in the menu, an error): its view would show the last frame for good otherwise.
    /// </summary>
    void Run(string[] arguments)
    {
        try
        {
            int exitCode = Program.Run(arguments);
            Ended = "exit code " + exitCode;
        }
        catch (Exception e)
        {
            Ended = e.ToString();
        }

        Console.WriteLine("android   game ended: " + Ended);
        try
        {
            File.WriteAllText(Path.Combine(DataFolder.Root, "last-exit.txt"), Ended);
        }
        catch (IOException)
        {
            // The log line above has it.
        }

        Java.Lang.JavaSystem.Exit(0);
    }
}
