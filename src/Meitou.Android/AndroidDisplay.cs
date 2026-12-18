using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Gpu.Core;

namespace Meitou.Android;

/// <summary>
/// The game's Vulkan device on an Android window: the same <see cref="VulkanDevice"/>, <see cref="GpuContext"/> and <see cref="VulkanPresenter"/>
/// the desktop's <c>VulkanDisplay</c> makes, with the surface from <see cref="AndroidWindow"/> in place of a Silk.NET window. Runs its frames on a
/// thread of its own, from <see cref="Start"/> until <see cref="Stop"/>.
/// </summary>
sealed class AndroidDisplay : IDisposable
{
    #region State

    /// <summary>
    /// The window drawn into.
    /// </summary>
    readonly AndroidWindow _window;
    /// <summary>
    /// The colour each frame is cleared to (<see cref="PlatformChecks.StatusColour"/>).
    /// </summary>
    readonly Func<ClearColour> _colour;
    /// <summary>
    /// Asks the frame thread to end.
    /// </summary>
    volatile bool _stopping;
    /// <summary>
    /// The frame thread; null before <see cref="Start"/>.
    /// </summary>
    Thread? _thread;

    /// <summary>
    /// A display for <paramref name="window"/>, each frame cleared to <paramref name="colour"/>; <paramref name="deviceReady"/> hears the
    /// device once made (on the frame thread).
    /// </summary>
    public AndroidDisplay(AndroidWindow window, Func<ClearColour> colour, Action<VulkanDevice> deviceReady)
    {
        _window = window;
        _colour = colour;
        DeviceReady = deviceReady;
    }

    /// <summary>
    /// Hears the device once it is made, on the frame thread.
    /// </summary>
    Action<VulkanDevice> DeviceReady { get; }

    /// <summary>
    /// Why the frame thread ended early; null while it runs or after a clean stop.
    /// </summary>
    public Exception? Failure { get; private set; }

    #endregion

    #region Frames

    /// <summary>
    /// Starts the frame thread.
    /// </summary>
    public void Start()
    {
        _thread = new Thread(Run) { Name = "meitou-render", IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// Ends the frame thread and waits for it: the device and its surface are gone when this returns, as Android requires before the
    /// surface is destroyed.
    /// </summary>
    public void Stop()
    {
        _stopping = true;
        _thread?.Join();
    }

    /// <summary>
    /// The frame thread: the device, then frames until <see cref="Stop"/>.
    /// </summary>
    void Run()
    {
        try
        {
            using var device = VulkanDevice.Create(DeviceOptions());
            DeviceReady(device);
            using var context = new GpuContext(device);
            using var presenter = new VulkanPresenter(context, vsync: true);
            while (!_stopping) DrawFrame(context, presenter);
            device.WaitIdle();
        }
        catch (Exception e)
        {
            Failure = e;
            Console.WriteLine($"display   {e}");
        }
    }

    /// <summary>
    /// The device's options: the Android surface and its instance extensions; no validation layers (the APK ships none).
    /// </summary>
    VulkanDeviceOptions DeviceOptions()
    {
        var options = new VulkanDeviceOptions { Validation = false, InstanceExtensions = AndroidWindow.InstanceExtensions };
        options.CreateSurface = instance => _window.CreateSurface(Silk.NET.Vulkan.Vk.GetApi(), instance);
        return options;
    }

    /// <summary>
    /// One frame: the backbuffer cleared to the status colour and presented.
    /// </summary>
    void DrawFrame(GpuContext context, VulkanPresenter presenter)
    {
        int width = _window.Width, height = _window.Height;
        if (!presenter.BeginFrame(width, height))
        {
            Thread.Sleep(16);
            return;
        }

        var cmd = context.BeginNative("android clear");
        var target = new RenderTarget(presenter.Backbuffer!.Attachment(), LoadOp.Clear, _colour());
        cmd.BeginRendering(new RenderingDesc(target, default, width, height));
        cmd.EndRendering();
        context.EndNative(cmd);
        presenter.Present();
    }

    #endregion

    /// <summary>
    /// Stops the frame thread.
    /// </summary>
    public void Dispose() => Stop();
}
