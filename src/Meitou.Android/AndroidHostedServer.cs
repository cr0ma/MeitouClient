using System.Diagnostics;
using Android.App;
using Android.Content;
using Android.OS;
using Meitou.Game.Multiplayer;

namespace Meitou.Android;

/// <summary>
/// A hosted server on the phone (docs/android.md "Multiplayer"): <see cref="ServerService"/> in the app's <c>:server</c> process, started and
/// bound by the game (<see cref="GameRelaunch.ServerStarter"/>), seen through the process list and the exit code the service writes.
/// </summary>
sealed class AndroidHostedServer : IHostedServer
{
    /// <summary>
    /// How long a started server's process has to appear before the server counts as ended.
    /// </summary>
    static readonly TimeSpan AppearTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The app's context.
    /// </summary>
    readonly Context _context;

    /// <summary>
    /// The server's exit code file (<see cref="ServerService.ExitFile"/>).
    /// </summary>
    readonly string _exitFile;

    /// <summary>
    /// When the server was started.
    /// </summary>
    readonly long _startedAt = Stopwatch.GetTimestamp();

    /// <summary>
    /// Whether the server's process has been seen running.
    /// </summary>
    bool _seen;

    /// <summary>
    /// The game's binding to the service; null when it holds none.
    /// </summary>
    ServerConnection? _connection;

    /// <summary>
    /// A server of the app with context <paramref name="context"/> writing its exit code to <paramref name="exitFile"/>.
    /// </summary>
    AndroidHostedServer(Context context, string exitFile)
    {
        _context = context;
        _exitFile = exitFile;
    }

    /// <summary>
    /// Starts <see cref="ServerService"/> with <paramref name="arguments"/> and <paramref name="environment"/>, with Kenshi's install and Meitou's
    /// data folder of this process, after ending a server process an earlier Host left behind; the server, or null when it could not be started.
    /// </summary>
    public static IHostedServer? Start(Context context, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string?> environment)
    {
        EndProcess(context);
        string dataFolder = Meitou.Content.DataFolder.Root;
        var server = new AndroidHostedServer(context, ServerService.ExitFile(dataFolder));
        File.Delete(server._exitFile);
        var intent = ServiceIntent(context, arguments, environment, dataFolder);
        if (context.StartService(intent) is null) return null;

        var connection = new ServerConnection();
        if (context.BindService(intent, connection, Bind.Important)) server._connection = connection;
        return server;
    }

    /// <summary>
    /// The intent that starts the server: its command line, its environment with this process's <c>KENSHI_PATH</c>, and the data folder.
    /// </summary>
    static Intent ServiceIntent(Context context, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string?> environment,
        string dataFolder)
    {
        var set = environment.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value!);
        set["KENSHI_PATH"] = System.Environment.GetEnvironmentVariable("KENSHI_PATH") ?? "";
        var intent = new Intent(context, typeof(ServerService));
        intent.PutExtra(ServerService.ArgumentsExtra, arguments.ToArray());
        intent.PutExtra(ServerService.NamesExtra, set.Keys.ToArray());
        intent.PutExtra(ServerService.ValuesExtra, set.Values.ToArray());
        intent.PutExtra(ServerService.RemovedExtra, environment.Where(pair => pair.Value is null).Select(pair => pair.Key).ToArray());
        intent.PutExtra(ServerService.DataFolderExtra, dataFolder);
        return intent;
    }

    /// <inheritdoc/>
    public bool HasExited
    {
        get
        {
            if (File.Exists(_exitFile)) return true;

            bool running = ProcessId(_context) is not null;
            _seen |= running;
            return _seen ? !running : Stopwatch.GetElapsedTime(_startedAt) > AppearTimeout;
        }
    }

    /// <inheritdoc/>
    public int ExitCode
    {
        get
        {
            try
            {
                return int.TryParse(File.ReadAllText(_exitFile), out int code) ? code : -1;
            }
            catch (IOException)
            {
                return -1;   // ended without writing it: killed
            }
        }
    }

    /// <inheritdoc/>
    public bool WaitForExit(TimeSpan timeout)
    {
        long start = Stopwatch.GetTimestamp();
        while (!HasExited)
        {
            if (Stopwatch.GetElapsedTime(start) > timeout) return false;

            Thread.Sleep(200);
        }

        return true;
    }

    /// <inheritdoc/>
    public void Kill() => EndProcess(_context);

    /// <summary>
    /// Lets go of the service: the server's process keeps the importance of a started service until it ends.
    /// </summary>
    public void Dispose()
    {
        if (_connection is null) return;

        _context.UnbindService(_connection);
        _connection.Dispose();
        _connection = null;
    }

    /// <summary>
    /// Ends the app's server process, if one runs.
    /// </summary>
    static void EndProcess(Context context)
    {
        if (ProcessId(context) is { } pid) global::Android.OS.Process.KillProcess(pid);
    }

    /// <summary>
    /// The process id of the app's <c>:server</c> process, or null when none runs.
    /// </summary>
    static int? ProcessId(Context context)
    {
        string name = context.PackageName + ":server";
        var manager = context.GetSystemService(Context.ActivityService) as ActivityManager;
        return manager?.RunningAppProcesses?.FirstOrDefault(process => process.ProcessName == name)?.Pid;
    }
}

/// <summary>
/// The game's binding to <see cref="ServerService"/>, which only keeps the server's process as important to the system as the game's.
/// </summary>
sealed class ServerConnection : Java.Lang.Object, IServiceConnection
{
    /// <summary>
    /// Nothing: the binding is all.
    /// </summary>
    public void OnServiceConnected(ComponentName? name, IBinder? service)
    {
    }

    /// <summary>
    /// Nothing: <see cref="AndroidHostedServer.HasExited"/> sees the process end.
    /// </summary>
    public void OnServiceDisconnected(ComponentName? name)
    {
    }
}
