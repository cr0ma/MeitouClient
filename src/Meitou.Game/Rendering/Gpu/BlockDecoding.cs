using System.Buffers;
using Meitou.Data.Textures;

namespace Meitou.Game.Rendering.Gpu;

/// <summary>
/// Block uploads for a texture not stored in its BC format: the blocks of a region turned on the CPU, in a pooled buffer, before the copy
/// into the image, into RGBA8 (<see cref="Core.VulkanDevice.DecodesBlocks"/>) or into ETC2 / EAC blocks (<see cref="BlockRecoding"/>). BC4 decodes to grey and BC5 to (R, G, 0, 1), so shaders reading <c>.r</c> or
/// <c>.rg</c> see the stored values.
/// </summary>
static class BlockDecoding
{
    /// <summary>
    /// Copies texels already in the image's stored format into one level and layer of a texture (an uploader's own copy).
    /// </summary>
    public delegate void StoredWriter(GpuTexture target, int level, int layer, in PixelRect region, ReadOnlySpan<byte> texels);

    /// <summary>
    /// Writes <paramref name="data"/> (the texture's format) through <paramref name="writeStored"/>: as it is, or first recoded or decoded to
    /// the format <paramref name="device"/> stores it in.
    /// </summary>
    public static void Write(Core.VulkanDevice device, GpuTexture target, int level, int layer, in PixelRect region, ReadOnlySpan<byte> data,
        StoredWriter writeStored)
    {
        bool recodes = device.RecodesBlocks(target.Desc.Format);
        if (!recodes && !device.DecodesBlocks(target.Desc.Format))
        {
            writeStored(target, level, layer, region, data);
            return;
        }

        var (texels, length) = recodes ? BlockRecoding.Recode(target.Desc.Format, region, data) : Decode(target.Desc.Format, region, data);
        try
        {
            writeStored(target, level, layer, region, texels.AsSpan(0, length));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(texels);
        }
    }

    /// <summary>
    /// <paramref name="blocks"/> of <paramref name="format"/> covering <paramref name="region"/> as RGBA8 texels: the rented buffer (return
    /// it to the shared pool) and the texels' length in it.
    /// </summary>
    internal static (byte[] Buffer, int Length) Decode(InternalFormat format, in PixelRect region, ReadOnlySpan<byte> blocks)
    {
        var block = GlConventions.BlockFormat(format) ?? throw new ArgumentException($"{format} is not block-compressed", nameof(format));
        int width = (int)region.Width, height = (int)region.Height;
        int length = width * height * 4;
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        var texels = buffer.AsSpan(0, length);
        DdsDecoder.Decode(block, null, blocks, width, height, texels);

        // BC1 without alpha: a block's fourth colour is black, never transparent.
        if (format == InternalFormat.CompressedRgbS3TcDxt1Ext) Opaque(texels);

        return (buffer, length);
    }

    /// <summary>
    /// Sets every texel's alpha to 255.
    /// </summary>
    static void Opaque(Span<byte> texels)
    {
        for (int i = 3; i < texels.Length; i += 4) texels[i] = 255;
    }
}
