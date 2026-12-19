using MonoMod.Core.Platforms;

namespace Meitou.Android.Patching;

/// <summary>
/// Gives the MonoMod inside Harmony a platform for Android (docs/android.md "Harmony"). Lib.Harmony 3.0.0-rc.7 detects Android (from
/// <c>/data</c> and <c>/system/build.prop</c>) and then throws <see cref="NotImplementedException"/> in <c>PlatformTriple.CreateCurrentSystem</c>;
/// its Linux system does not run on bionic either (glibc's <c>__errno_location</c>, glibc's <c>sysconf</c> numbers, a glibc helper library
/// written to <c>/tmp</c>). MonoMod's own architecture (arm64) and runtime (CoreCLR 11) parts are used as they are.
/// </summary>
static class AndroidHarmony
{
    /// <summary>
    /// Set once <see cref="Install"/> ran.
    /// </summary>
    static bool s_installed;

    /// <summary>
    /// Sets MonoMod's platform to <see cref="AndroidSystem"/>; call before the first patch (a code mod's or the checks'). Later calls do nothing.
    /// </summary>
    public static void Install()
    {
        if (s_installed) return;

        var system = new AndroidSystem();
        var architecture = PlatformTriple.CreateCurrentArchitecture(system);
        var runtime = PlatformTriple.CreateCurrentRuntime(system, architecture);
        PlatformTriple.SetPlatformTriple(new PlatformTriple(architecture, system, runtime));
        s_installed = true;
    }
}
