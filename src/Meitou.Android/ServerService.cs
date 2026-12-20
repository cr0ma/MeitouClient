using Android.App;
using Android.Content;
using Android.OS;
using Meitou.Android.Patching;
using Meitou.Game.Host;

namespace Meitou.Android;

/// <summary>
/// A server the Multiplayer window's Host starts on the phone (docs/android.md "Multiplayer"), in a process of the app's own (<c>:server</c>), as the
/// desktop starts the game's executable again: the game's <c>Program.Run</c> with the server's command line and environment from the start's intent.
/// When the run ends it writes its exit code to <see cref="ExitFile"/> and ends its process, so the next Host starts a new one.
/// </summary>
[Service(Process = ":server", Exported = false)]
public sealed class ServerService : Service
{
    /// <summary>
    /// The intent's extras: the command line, the environment's set names and values, the names it removes, and Meitou's data folder.
    /// </summary>
    internal const string ArgumentsExtra = "arguments", NamesExtra = "env-names", ValuesExtra = "env-values", RemovedExtra = "env-removed",
        DataFolderExtra = "data-folder";

    /// <summary>
    /// The server's stack, as the game thread's (<see cref="AndroidGame"/>).
    /// </summary>
    const int StackBytes = 16 << 20;

    /// <summary>
    /// The file the server writes its exit code to, in Meitou's data folder.
    /// </summary>
    internal static string ExitFile(string dataFolder) => Path.Combine(dataFolder, "server.exit");

    /// <summary>
    /// Whether this process has started its server (a process runs one).
    /// </summary>
    bool _started;

    /// <summary>
    /// Starts the server of the intent once; the service is not started again if its process ends.
    /// </summary>
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (_started || intent?.GetStringArrayExtra(ArgumentsExtra) is not { } arguments) return StartCommandResult.NotSticky;

        _started = true;
        string dataFolder = intent.GetStringExtra(DataFolderExtra) ?? "";
        UseEnvironment(intent);
        var thread = new Thread(() => Run(arguments, dataFolder), StackBytes) { Name = "meitou-server", IsBackground = true };
        thread.Start();
        return StartCommandResult.NotSticky;
    }

    /// <summary>
    /// The game binds the service while it hosts, so the server's process is as important to the system as the game's.
    /// </summary>
    public override IBinder? OnBind(Intent? intent) => new Binder();

    /// <summary>
    /// The environment the intent names: its variables set, then the ones it removes.
    /// </summary>
    static void UseEnvironment(Intent intent)
    {
        string[] names = intent.GetStringArrayExtra(NamesExtra) ?? [];
        string[] values = intent.GetStringArrayExtra(ValuesExtra) ?? [];
        for (int i = 0; i < names.Length && i < values.Length; i++) System.Environment.SetEnvironmentVariable(names[i], values[i]);
        foreach (string name in intent.GetStringArrayExtra(RemovedExtra) ?? []) System.Environment.SetEnvironmentVariable(name, null);
    }

    /// <summary>
    /// The server thread: the data folder and Harmony's platform set up as the game's process has them, the run, its exit code written, and the
    /// process ended.
    /// </summary>
    static void Run(string[] arguments, string dataFolder)
    {
        int exitCode = -1;
        try
        {
            Meitou.Content.DataFolder.Use(dataFolder);
            AndroidHarmony.Install();
            Console.WriteLine("android   server arguments: " + string.Join(' ', arguments));
            exitCode = Program.Run(arguments);
        }
        catch (Exception e)
        {
            Console.WriteLine("android   server failed: " + e);
        }

        WriteExitCode(dataFolder, exitCode);
        Process.KillProcess(Process.MyPid());
    }

    /// <summary>
    /// Writes <paramref name="exitCode"/> to <see cref="ExitFile"/>.
    /// </summary>
    static void WriteExitCode(string dataFolder, int exitCode)
    {
        try
        {
            File.WriteAllText(ExitFile(dataFolder), exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (IOException e)
        {
            Console.WriteLine("android   server exit code not written: " + e.Message);
        }
    }
}
