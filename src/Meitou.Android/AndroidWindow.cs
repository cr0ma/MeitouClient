using System.Runtime.InteropServices;
using Android.Runtime;
using Android.Views;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Meitou.Android;

/// <summary>
/// The native window behind a <see cref="Surface"/> (<c>ANativeWindow</c>, libandroid) and the Vulkan surface made on it
/// (VK_KHR_android_surface). Holds one reference to the native window until disposed.
/// </summary>
sealed unsafe class AndroidWindow : IDisposable
{
    /// <summary>
    /// The instance extensions a Vulkan surface on Android needs.
    /// </summary>
    public static readonly string[] InstanceExtensions = ["VK_KHR_surface", "VK_KHR_android_surface"];

    /// <summary>
    /// The <c>ANativeWindow*</c>; 0 once released.
    /// </summary>
    nint _handle;

    /// <summary>
    /// Takes a reference to <paramref name="surface"/>'s native window; call on a thread attached to the JVM (the UI thread).
    /// </summary>
    public AndroidWindow(Surface surface)
    {
        _handle = ANativeWindow_fromSurface(JNIEnv.Handle, surface.Handle);
        if (_handle == 0) throw new InvalidOperationException("ANativeWindow_fromSurface returned null");
    }

    /// <summary>
    /// The window's width in pixels now (it follows rotation and resizing).
    /// </summary>
    public int Width => ANativeWindow_getWidth(_handle);

    /// <summary>
    /// The window's height in pixels now.
    /// </summary>
    public int Height => ANativeWindow_getHeight(_handle);

    /// <summary>
    /// A Vulkan surface on the window, for <see cref="Meitou.Game.Rendering.Gpu.Core.VulkanDeviceOptions.CreateSurface"/>.
    /// </summary>
    public SurfaceKHR CreateSurface(Vk vk, Instance instance)
    {
        if (!vk.TryGetInstanceExtension(instance, out KhrAndroidSurface android))
            throw new InvalidOperationException("VK_KHR_android_surface missing");

        var info = new AndroidSurfaceCreateInfoKHR { SType = StructureType.AndroidSurfaceCreateInfoKhr, Window = (nint*)_handle };
        SurfaceKHR surface;
        var r = android.CreateAndroidSurface(instance, &info, null, &surface);
        if (r != Result.Success) throw new InvalidOperationException($"vkCreateAndroidSurfaceKHR: {r}");
        return surface;
    }

    /// <summary>
    /// Releases the reference to the native window.
    /// </summary>
    public void Dispose()
    {
        if (_handle == 0) return;

        ANativeWindow_release(_handle);
        _handle = 0;
    }

    /// <summary>
    /// The native window behind a Java <c>Surface</c>, with a reference taken.
    /// </summary>
    [DllImport("android")]
    static extern nint ANativeWindow_fromSurface(nint env, nint surface);

    /// <summary>
    /// Drops a reference to a native window.
    /// </summary>
    [DllImport("android")]
    static extern void ANativeWindow_release(nint window);

    /// <summary>
    /// A native window's width in pixels.
    /// </summary>
    [DllImport("android")]
    static extern int ANativeWindow_getWidth(nint window);

    /// <summary>
    /// A native window's height in pixels.
    /// </summary>
    [DllImport("android")]
    static extern int ANativeWindow_getHeight(nint window);
}
