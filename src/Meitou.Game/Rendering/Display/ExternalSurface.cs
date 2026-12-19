using Silk.NET.Maths;
using Silk.NET.Vulkan;

namespace Meitou.Game.Rendering.Display;

/// <summary>
/// A surface the display shows its frames on without a window of its own (<see cref="VulkanDisplay.External"/>): the instance extensions it
/// needs, how to make it on the instance, and its size in pixels now.
/// </summary>
public sealed record ExternalSurface(string[] InstanceExtensions, Func<Instance, SurfaceKHR> Create, Func<Vector2D<int>> Size);
