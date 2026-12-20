using System.Buffers;
using Meitou.Data.Textures;
using Meitou.Data.World;

namespace Meitou.Game.Rendering.Gpu;

/// <summary>
/// Block uploads for a texture stored in ETC2 / EAC (<see cref="Core.VulkanDevice.RecodesBlocks"/>): the BC blocks of a region decoded and
/// encoded again on the CPU into blocks of the same size, in a pooled buffer, or read from <see cref="BlockRecodeCache"/> where the same
/// upload was encoded before. BC4 becomes R11 and BC5 RG11, so shaders reading <c>.r</c> or <c>.rg</c> see the stored values.
/// </summary>
static class BlockRecoding
{
    /// <summary>
    /// The cache's file under <see cref="LoadCaches.Root"/>.
    /// </summary>
    const string CacheFile = "etc2-blocks.bin";

    /// <summary>
    /// A region of at least this many blocks is encoded a block row per worker.
    /// </summary>
    const int ParallelFromBlocks = 1024;

    /// <summary>
    /// The cache, opened at the first upload; null where the load caches are off or the file cannot be opened.
    /// </summary>
    static readonly Lazy<BlockRecodeCache?> Cache = new(OpenCache);

    /// <summary>
    /// <paramref name="blocks"/> of <paramref name="format"/> covering <paramref name="region"/> as ETC2 / EAC blocks: the rented buffer
    /// (return it to the shared pool) and the blocks' length in it.
    /// </summary>
    public static (byte[] Buffer, int Length) Recode(InternalFormat format, in PixelRect region, ReadOnlySpan<byte> blocks)
    {
        var layout = GlConventions.Etc2Layout(format) ?? throw new ArgumentException($"{format} is not block-compressed", nameof(format));
        int width = (int)region.Width, height = (int)region.Height;
        int rowBytes = (width + 3) / 4 * Etc2Encoder.BlockBytes(layout), rows = (height + 3) / 4;
        var buffer = ArrayPool<byte>.Shared.Rent(rowBytes * rows);
        var recoded = buffer.AsSpan(0, rowBytes * rows);

        var cache = Cache.Value;
        var key = BlockRecodeCache.Key((int)format, width, height, blocks);
        if (cache?.TryRead(key, recoded) == true) return (buffer, recoded.Length);

        Encode(format, layout, region, blocks, buffer, rowBytes);
        cache?.Add(key, recoded);
        return (buffer, recoded.Length);
    }

    /// <summary>
    /// Opens the cache, saying once in the log that this device's BC textures are recoded.
    /// </summary>
    static BlockRecodeCache? OpenCache()
    {
        var cache = LoadCaches.Disabled ? null : BlockRecodeCache.Open(LoadCaches.Folder(CacheFile));
        Console.WriteLine($"textures  BC blocks are recoded to ETC2 on this device, cache {(cache is null ? "off" : CacheFile)}");
        return cache;
    }

    /// <summary>
    /// Decodes the blocks and encodes them in <paramref name="layout"/> into <paramref name="target"/>, row by row of blocks.
    /// </summary>
    static void Encode(InternalFormat format, Etc2Layout layout, in PixelRect region, ReadOnlySpan<byte> blocks, byte[] target, int rowBytes)
    {
        int width = (int)region.Width, height = (int)region.Height, rows = (height + 3) / 4;
        var (texels, length) = BlockDecoding.Decode(format, region, blocks);
        try
        {
            void Row(int row) => Etc2Encoder.EncodeRow(layout, texels.AsSpan(0, length), width, height, row, target.AsSpan(row * rowBytes, rowBytes));

            if (rows * (rowBytes / Etc2Encoder.BlockBytes(layout)) >= ParallelFromBlocks) Parallel.For(0, rows, Row);
            else for (int row = 0; row < rows; row++) Row(row);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(texels);
        }
    }
}
