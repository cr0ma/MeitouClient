using System.Diagnostics;

namespace Meitou.Game.Multiplayer;

/// <summary>
/// A server the Multiplayer window's Host started for this game (docs/replication.md "Host and join"): a process of the game's own executable, or on
/// Android a process of the app's own (docs/android.md "Multiplayer").
/// </summary>
interface IHostedServer : IDisposable
{
    /// <summary>
    /// Whether the server has ended.
    /// </summary>
    bool HasExited { get; }

    /// <summary>
    /// The server's exit code once it has ended.
    /// </summary>
    int ExitCode { get; }

    /// <summary>
    /// Waits up to <paramref name="timeout"/> for the server to end; whether it did.
    /// </summary>
    bool WaitForExit(TimeSpan timeout);

    /// <summary>
    /// Ends the server and what it started.
    /// </summary>
    void Kill();
}

/// <summary>
/// A hosted server that is a process of the game's own executable (<see cref="GameRelaunch.StartServer"/>).
/// </summary>
sealed class HostedServerProcess(Process process) : IHostedServer
{
    /// <inheritdoc/>
    public bool HasExited => process.HasExited;

    /// <inheritdoc/>
    public int ExitCode => process.ExitCode;

    /// <inheritdoc/>
    public bool WaitForExit(TimeSpan timeout) => process.WaitForExit(timeout);

    /// <inheritdoc/>
    public void Kill()
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    /// <inheritdoc/>
    public void Dispose() => process.Dispose();
}
