using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Meitou.Android.Patching;
using Meitou.Game.Host;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Gpu.Core;
using Meitou.Game.Rendering.Gpu.Shaders;
using Silk.NET.Vulkan;

namespace Meitou.Android;

/// <summary>
/// What the prototype finds out on the phone (docs/android.md "Checks on the phone"): whether Harmony can patch on Android's runtime, which of the
/// desktop's native libraries load, whether the shader compiler works, what the Vulkan device offers, and that the launch preset parses. Written to logcat (tag DOTNET) and to
/// <c>checks.txt</c> in the app's external files folder.
/// </summary>
sealed class PlatformChecks
{
    #region Results

    /// <summary>
    /// The native libraries the game loads on the desktop, by the name it asks for.
    /// </summary>
    static readonly string[] NativeLibraries = ["vulkan", "shaderc_shared", "openal", "freetype", "e_sqlite3"];

    /// <summary>
    /// The report, line by line.
    /// </summary>
    readonly StringBuilder _report = new();
    /// <summary>
    /// Every check so far passed.
    /// </summary>
    volatile bool _allPassed = true;
    /// <summary>
    /// The device's checks are in.
    /// </summary>
    volatile bool _deviceChecked;

    /// <summary>
    /// The colour the display clears to: dark grey until the device is checked, then green when everything passed, else amber.
    /// </summary>
    public ClearColour StatusColour() =>
        !_deviceChecked ? new ClearColour(0.1f, 0.1f, 0.1f, 1f)
        : _allPassed ? new ClearColour(0.1f, 0.6f, 0.2f, 1f)
        : new ClearColour(0.9f, 0.6f, 0.1f, 1f);

    /// <summary>
    /// The report so far.
    /// </summary>
    public string Report
    {
        get
        {
            lock (_report) return _report.ToString();
        }
    }

    /// <summary>
    /// Adds a line to the report and to the log; a failed one marks the run as not passed.
    /// </summary>
    public void Line(bool passed, string text)
    {
        if (!passed) _allPassed = false;
        string line = (passed ? "ok    " : "FAIL  ") + text;
        lock (_report) _report.AppendLine(line);
        Console.WriteLine("android   " + line);
    }

    #endregion

    #region Runtime checks

    /// <summary>
    /// The checks that need no device: the runtime, Harmony, the native libraries and the launch preset.
    /// </summary>
    public void RunRuntimeChecks(string[] launchArguments)
    {
        Line(true, $"runtime {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture}");
        CheckHarmony();
        foreach (var name in NativeLibraries) CheckLibrary(name);
        CheckShaderCompiler();
        CheckLaunchArguments(launchArguments);
    }

    /// <summary>
    /// Patches <see cref="Answer"/> with a postfix through the game's Harmony, on Android's MonoMod platform (<see cref="AndroidHarmony"/>), and
    /// calls it: code mods patch this way (docs/modding.md).
    /// </summary>
    void CheckHarmony()
    {
        try
        {
            AndroidHarmony.Install();
            var harmony = new Harmony("meitou.android.check");
            var original = AccessTools.Method(typeof(PlatformChecks), nameof(Answer));
            var postfix = new HarmonyMethod(AccessTools.Method(typeof(PlatformChecks), nameof(AnswerPostfix)));
            harmony.Patch(original, postfix: postfix);
            int answer = Answer();
            harmony.UnpatchAll(harmony.Id);
            Line(answer == 2, $"harmony postfix {(answer == 2 ? "applied" : "not applied")}");
        }
        catch (Exception e)
        {
            Line(false, $"harmony {e}");
        }
    }

    /// <summary>
    /// The method <see cref="CheckHarmony"/> patches: 1, or 2 once patched.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Answer() => 1;

#pragma warning disable IDE1006 // Harmony finds the patched method's result by this parameter name
    /// <summary>
    /// The postfix <see cref="CheckHarmony"/> applies.
    /// </summary>
    static void AnswerPostfix(ref int __result) => __result = 2;
#pragma warning restore IDE1006

    /// <summary>
    /// Whether a native library loads by the name the desktop game asks for.
    /// </summary>
    void CheckLibrary(string name)
    {
        bool loads = NativeLibrary.TryLoad(name, typeof(PlatformChecks).Assembly, null, out var handle);
        if (loads) NativeLibrary.Free(handle);
        Line(loads, $"native library {name} {(loads ? "loads" : "missing")}");
    }

    /// <summary>
    /// The game's shader compiler turns a small program into SPIR-V through shaderc, with no cache, as the renderers' programs are.
    /// </summary>
    void CheckShaderCompiler()
    {
        const string vertex = "#version 450\nvoid main() { gl_Position = vec4(0.0, 0.0, 0.0, 1.0); }\n";
        const string fragment = "#version 450\nlayout(location = 0) out vec4 colour;\nvoid main() { colour = vec4(1.0); }\n";
        try
        {
            var options = new ShaderCompileOptions { UseDiskCache = false, UseMemoryCache = false };
            var program = new GlslProgramCompiler(options).Compile(vertex, fragment);
            bool ok = program.VertexSpirv.Length > 0 && program.FragmentSpirv.Length > 0;
            Line(ok, $"shader compiler: {program.VertexSpirv.Length} + {program.FragmentSpirv.Length} bytes of SPIR-V");
        }
        catch (Exception e)
        {
            Line(false, $"shader compiler {e}");
        }
    }

    /// <summary>
    /// The launch preset parses as on the desktop's command line, and turns the low-end settings on.
    /// </summary>
    void CheckLaunchArguments(string[] arguments)
    {
        try
        {
            var (game, rest) = GameOptions.Split(arguments);
            var world = WorldOptions.Parse(rest);
            bool ok = game.LowEnd && world is not null;
            Line(ok, $"launch preset '{string.Join(' ', arguments)}' low-end={game.LowEnd} textureQuality={world?.TextureQuality}");
        }
        catch (Exception e)
        {
            Line(false, $"launch preset {e.GetType().Name}: {e.Message}");
        }
    }

    #endregion

    #region Device checks

    /// <summary>
    /// What the Vulkan device offers that the renderers rely on: the device line, its texture compression families and the features the
    /// renderers read (<see cref="VulkanDevice.DescribeFeatures"/>). BC missing fails: Kenshi's textures are BC (docs/android.md). Once per process:
    /// a surface made again (the app back from the background) makes the same device.
    /// </summary>
    public void RunDeviceChecks(VulkanDevice device)
    {
        if (_deviceChecked) return;

        Line(true, $"gpu {device.DeviceName} driver {device.DriverVersion} vulkan {PackedVersion.Vulkan(device.Properties.ApiVersion)}");
        device.Vk.GetPhysicalDeviceFeatures(device.PhysicalDevice, out PhysicalDeviceFeatures core);
        Line(device.TextureCompressionBc, $"textureCompressionBC={device.TextureCompressionBc}");
        Line(true, $"textureCompressionASTC_LDR={(bool)core.TextureCompressionAstcLdr} textureCompressionETC2={(bool)core.TextureCompressionEtc2}");
        foreach (var line in device.DescribeFeatures().Split('\n', StringSplitOptions.RemoveEmptyEntries)) Line(true, line.TrimEnd());
        _deviceChecked = true;
    }

    #endregion
}
