using Meitou.Game.Host;
using Meitou.Game.Multiplayer;
using Meitou.Simulation.Replication.Hub;

namespace Meitou.Game.Administration;

/// <summary>
/// The dedicated server's web dashboard is not built for Android: ASP.NET Core has no Android runtime. This keeps the headless loop's calls
/// (Meitou.Game's <c>Administration/AdminSite.cs</c>) compiling; <see cref="Start"/> never starts one.
/// </summary>
sealed class AdminSite : IDisposable
{
    /// <summary>
    /// No dashboard on Android: always null.
    /// </summary>
    internal static AdminSite? Start(GameHost host, ReplicationHub hub) => null;

    /// <summary>
    /// Nothing to release.
    /// </summary>
    public void Dispose()
    {
    }

    /// <summary>
    /// Nothing is recorded without a dashboard.
    /// </summary>
    internal void Audit(Meitou.Simulation.World world, string line)
    {
    }

    /// <summary>
    /// Nothing is charted without a dashboard.
    /// </summary>
    internal void Measure(double tickMs)
    {
    }

    /// <summary>
    /// No commands arrive without a dashboard.
    /// </summary>
    internal void Poll(RconCommands commands)
    {
    }
}
