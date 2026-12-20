using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Meitou.Game.Rendering.Gpu;

/// <summary>
/// The recoded blocks of <see cref="BlockRecoding"/> on disk, so each upload is encoded once: one file of records (a 16-byte key, a
/// length, the blocks) appended as uploads are first seen, with the records' places kept in memory. The key is a hash of the source blocks,
/// their format and the region's size, so a texture is found again whatever file or mod it came from. A record cut short by the process
/// ending is written over by the next.
/// </summary>
sealed class BlockRecodeCache : IDisposable
{
    /// <summary>
    /// The file's first bytes: its name and a version, raised with any change to the record layout or to what <see cref="BlockRecoding"/>
    /// encodes, so blocks of an older encoder are dropped.
    /// </summary>
    static ReadOnlySpan<byte> Magic => "MEIETC2\u0002"u8;

    /// <summary>
    /// Bytes of a record before its blocks: the key and the length.
    /// </summary>
    const int RecordHeader = 20;

    /// <summary>
    /// A file past this size is started again (4 GiB: several times the blocks of the whole game at full texture quality).
    /// </summary>
    const long MaxBytes = 4L << 30;

    /// <summary>
    /// The open cache file.
    /// </summary>
    readonly SafeFileHandle _file;
    /// <summary>
    /// Each record's blocks in the file, by key.
    /// </summary>
    readonly Dictionary<UInt128, (long Offset, int Length)> _records = [];
    /// <summary>
    /// Guards <see cref="_records"/> and <see cref="_end"/>.
    /// </summary>
    readonly Lock _gate = new();
    /// <summary>
    /// Where the next record goes.
    /// </summary>
    long _end;

    /// <summary>
    /// The cache on an open file, its whole records indexed.
    /// </summary>
    BlockRecodeCache(SafeFileHandle file)
    {
        _file = file;
        _end = Magic.Length;
        if (!HasMagic() || RandomAccess.GetLength(file) > MaxBytes) StartAgain();
        else Index();
    }

    /// <summary>
    /// The cache in the file at <paramref name="path"/>, made where missing; null where the file cannot be opened.
    /// </summary>
    public static BlockRecodeCache? Open(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return new BlockRecodeCache(File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The key of <paramref name="blocks"/> of <paramref name="format"/> covering <paramref name="width"/> x <paramref name="height"/> texels.
    /// </summary>
    public static UInt128 Key(int format, int width, int height, ReadOnlySpan<byte> blocks)
    {
        Span<byte> head = stackalloc byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(head, format);
        BinaryPrimitives.WriteInt32LittleEndian(head[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(head[8..], height);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(head);
        hash.AppendData(blocks);
        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);

        return BinaryPrimitives.ReadUInt128LittleEndian(digest);
    }

    /// <summary>
    /// Reads the record of <paramref name="key"/> into <paramref name="blocks"/>; false where there is none of that length.
    /// </summary>
    public bool TryRead(UInt128 key, Span<byte> blocks)
    {
        (long Offset, int Length) record;
        lock (_gate)
        {
            if (!_records.TryGetValue(key, out record)) return false;
        }

        return record.Length == blocks.Length && RandomAccess.Read(_file, blocks, record.Offset) == blocks.Length;
    }

    /// <summary>
    /// Appends <paramref name="blocks"/> as the record of <paramref name="key"/>. A full disk leaves the cache as it was.
    /// </summary>
    public void Add(UInt128 key, ReadOnlySpan<byte> blocks)
    {
        Span<byte> head = stackalloc byte[RecordHeader];
        BinaryPrimitives.WriteUInt128LittleEndian(head, key);
        BinaryPrimitives.WriteInt32LittleEndian(head[16..], blocks.Length);

        lock (_gate)
        {
            if (_end + RecordHeader + blocks.Length > MaxBytes) return;

            try
            {
                RandomAccess.Write(_file, blocks, _end + RecordHeader);
                RandomAccess.Write(_file, head, _end);
            }
            catch (IOException)
            {
                return;
            }

            _records[key] = (_end + RecordHeader, blocks.Length);
            _end += RecordHeader + blocks.Length;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _file.Dispose();

    /// <summary>
    /// Whether the file starts with <see cref="Magic"/>.
    /// </summary>
    bool HasMagic()
    {
        Span<byte> head = stackalloc byte[Magic.Length];
        return RandomAccess.Read(_file, head, 0) == head.Length && head.SequenceEqual(Magic);
    }

    /// <summary>
    /// Empties the file down to <see cref="Magic"/>.
    /// </summary>
    void StartAgain()
    {
        RandomAccess.SetLength(_file, 0);
        RandomAccess.Write(_file, Magic, 0);
    }

    /// <summary>
    /// Walks the file's records into <see cref="_records"/>, stopping at the first that does not fit in the file.
    /// </summary>
    void Index()
    {
        long length = RandomAccess.GetLength(_file);
        Span<byte> head = stackalloc byte[RecordHeader];
        while (_end + RecordHeader <= length && RandomAccess.Read(_file, head, _end) == RecordHeader)
        {
            int blocks = BinaryPrimitives.ReadInt32LittleEndian(head[16..]);
            if (blocks <= 0 || _end + RecordHeader + blocks > length) break;

            _records[BinaryPrimitives.ReadUInt128LittleEndian(head)] = (_end + RecordHeader, blocks);
            _end += RecordHeader + blocks;
        }
    }
}
