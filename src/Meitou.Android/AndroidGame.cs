using Meitou.Content;
using Meitou.Game.Host;

namespace Meitou.Android;

/// <summary>
/// The game itself on the phone (docs/android.md "Running the game"): Kenshi's files copied from a PC install into the app's external files
/// folder, Meitou's data folder beside them, and the desktop's <c>Program.Run</c> on a thread of its own. For now the game runs without a GPU
/// (<c>--no-gpu</c>): the simulation, its loading and the control channel, while the renderers wait for the texture work.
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
    /// Kenshi's files are there.
    /// </summary>
    public bool HasInstall => GameInstall.IsValid(InstallFolder);

    /// <summary>
    /// Why the game ended: its exit code, or the exception; null while it runs or before <see cref="Start"/>.
    /// </summary>
    public string? Ended { get; private set; }

    /// <summary>
    /// Starts the game on its own thread with <paramref name="launchArguments"/>, a new game, no GPU and the control channel.
    /// </summary>
    public void Start(string[] launchArguments)
    {
        Environment.SetEnvironmentVariable("KENSHI_PATH", InstallFolder);
        Environment.SetEnvironmentVariable(DataFolder.EnvironmentVariable, Path.Combine(_files, "Meitou"));
        Directory.CreateDirectory(ControlFolder);
        string[] arguments = [.. launchArguments, "--no-gpu", "--new-game", "--control-dir", ControlFolder];
        var thread = new Thread(() => Run(arguments), StackBytes) { Name = "meitou-game", IsBackground = true };
        thread.Start();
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
