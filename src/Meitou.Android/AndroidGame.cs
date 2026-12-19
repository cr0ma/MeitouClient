using Meitou.Content;
using Meitou.Game.Host;
using Meitou.Game.Rendering.Gpu;

namespace Meitou.Android;

/// <summary>
/// The game itself on the phone (docs/android.md "Running the game"): Kenshi's files copied from a PC install into the app's external files
/// folder, Meitou's data folder beside them (<see cref="MainActivity"/> sets it), and the desktop's <c>Program.Run</c> on a thread of its own.
/// By default the game runs without a GPU (<c>--no-gpu</c>); <see cref="ArgumentsFile"/> picks another mode.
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
    /// The game's arguments after the launch preset when <see cref="ArgumentsFile"/> is missing: no GPU, a new game.
    /// </summary>
    static readonly string[] DefaultArguments = ["--no-gpu", "--new-game"];

    /// <summary>
    /// <c>args.txt</c> in the external files folder: the game's arguments after the launch preset, one per line, in place of
    /// <see cref="DefaultArguments"/> (pushed over adb to try a mode, e.g. <c>--headless</c>, without a new APK).
    /// </summary>
    public string ArgumentsFile => Path.Combine(_files, "args.txt");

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
    public void Start(string[] launchArguments)
    {
        Environment.SetEnvironmentVariable("KENSHI_PATH", InstallFolder);
        UseMaliRecording();
        Directory.CreateDirectory(ControlFolder);
        string[] arguments = [.. launchArguments, .. ModeArguments(), "--control-dir", ControlFolder];
        Console.WriteLine("android   game arguments: " + string.Join(' ', arguments));
        var thread = new Thread(() => Run(arguments), StackBytes) { Name = "meitou-game", IsBackground = true };
        thread.Start();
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
    /// The game thread: the desktop's entry, and how it ended.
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
    }
}
