using System.Runtime.InteropServices;
using MonoMod.Core.Platforms;
using MonoMod.Core.Platforms.Systems;
using MonoMod.Utils;

namespace Meitou.Android.Patching;

/// <summary>
/// MonoMod's view of Android (<see cref="AndroidHarmony"/>): memory protection, executable memory, the instruction cache and the JIT's library.
/// No native exception helper: an exception thrown inside the JIT hook itself is not carried across native frames (one from a patched method
/// is).
/// </summary>
sealed unsafe class AndroidSystem : ISystem
{
    #region Platform

    /// <summary>
    /// The page size.
    /// </summary>
    static readonly nint PageSize = Environment.SystemPageSize;
    /// <summary>
    /// Cleans the data cache and invalidates the instruction cache over [x0, x1), in steps of 16 bytes (the smallest cache line arm64 allows).
    /// </summary>
    static readonly uint[] ClearCacheCode =
    [
        0x927CEC02, // and  x2, x0, #-16
        0xD50B7B22, // dc   cvau, x2
        0x91004042, // add  x2, x2, #16
        0xEB01005F, // cmp  x2, x1
        0x54FFFFA3, // b.lo dc
        0xD5033B9F, // dsb  ish
        0x927CEC02, // and  x2, x0, #-16
        0xD50B7522, // ic   ivau, x2
        0x91004042, // add  x2, x2, #16
        0xEB01005F, // cmp  x2, x1
        0x54FFFFA3, // b.lo ic
        0xD5033B9F, // dsb  ish
        0xD5033FDF, // isb
        0xD65F03C0, // ret
    ];

    /// <summary>
    /// Where MonoMod's stubs go.
    /// </summary>
    readonly AndroidMemory _memory = new(PageSize);
    /// <summary>
    /// <see cref="ClearCacheCode"/>, on a page of its own.
    /// </summary>
    readonly delegate* unmanaged[Cdecl]<nint, nint, void> _clearCache;

    /// <summary>
    /// Opens the readability probe's pipe and puts the cache flush on an executable page.
    /// </summary>
    public AndroidSystem()
    {
        int* pipe = stackalloc int[2];
        if (Bionic.Pipe(pipe, Bionic.CloseOnExec) != 0) throw Bionic.Failure("pipe2");
        _probeRead = pipe[0];
        _probeWrite = pipe[1];

        // The kernel keeps the caches coherent for a page that becomes executable for the first time, so this one needs no flush.
        nint page = Bionic.Map(0, (nuint)PageSize, Bionic.Read | Bionic.Write, Bionic.Private | Bionic.Anonymous, -1, 0);
        if (page == -1) throw Bionic.Failure("mmap");
        ClearCacheCode.CopyTo(new Span<uint>((void*)page, ClearCacheCode.Length));
        if (Bionic.Protect(page, (nuint)PageSize, Bionic.Read | Bionic.Execute) != 0) throw Bionic.Failure("mprotect of the cache code");
        _clearCache = (delegate* unmanaged[Cdecl]<nint, nint, void>)page;
    }

    /// <summary>
    /// Android.
    /// </summary>
    public OSKind Target => OSKind.Android;

    /// <summary>
    /// Pages can be readable, writable and executable at once.
    /// </summary>
    public SystemFeature Features => SystemFeature.RWXPages | SystemFeature.RXPages;

    /// <summary>
    /// The arm64 System V calling convention, as on Linux.
    /// </summary>
    public Abi? DefaultAbi { get; } = new Abi(
        new[] { SpecialArgumentKind.ThisPointer, SpecialArgumentKind.UserArguments },
        SystemVABI.ClassifyARM64,
        ReturnsReturnBuffer: false);

    /// <summary>
    /// Where MonoMod's stubs go.
    /// </summary>
    public IMemoryAllocator MemoryAllocator => _memory;

    /// <summary>
    /// None (see the class).
    /// </summary>
    public INativeExceptionHelper? NativeExceptionHelper => null;

    /// <summary>
    /// The JIT by its soname: Android maps it straight from the APK, so <c>/proc/self/maps</c> names only <c>base.apk</c>; <c>dlopen</c> by
    /// name returns the loaded one.
    /// </summary>
    public IEnumerable<string?> EnumerateLoadedModuleFiles() => ["libclrjit.so"];

    /// <summary>
    /// The JIT (see <see cref="EnumerateLoadedModuleFiles"/>).
    /// </summary>
    public IEnumerable<LoadedModule> EnumerateLoadedModules() => [new LoadedModule(null, "libclrjit.so", null)];

    /// <summary>
    /// Not used by the CoreCLR runtime part.
    /// </summary>
    public nint GetNativeJitHookConfig(int runtimeMajMin) => throw new NotSupportedException();

    #endregion

    #region Readable memory

    /// <summary>
    /// The pipe's read end, emptied after each probe.
    /// </summary>
    readonly int _probeRead;
    /// <summary>
    /// The pipe's write end: <c>write</c> fails with <see cref="Bionic.BadAddress"/> on an address that cannot be read, where reading it would
    /// crash.
    /// </summary>
    readonly int _probeWrite;

    /// <summary>
    /// How many bytes from <paramref name="start"/> can be read, page by page, up to about <paramref name="guess"/>.
    /// </summary>
    public nint GetSizeOfReadableMemory(nint start, nint guess)
    {
        nint page = start & ~(PageSize - 1);
        nint size = 0;
        while (size < guess && Readable(page))
        {
            page += PageSize;
            size = page - start;
        }

        return size;
    }

    /// <summary>
    /// Whether the page can be read.
    /// </summary>
    bool Readable(nint page)
    {
        if (Bionic.WriteFile(_probeWrite, page, 1) == -1)
            return Marshal.GetLastPInvokeError() == Bionic.BadAddress ? false : throw Bionic.Failure("write");

        byte read;
        Bionic.ReadFile(_probeRead, (nint)(&read), 1);
        return true;
    }

    #endregion

    #region Patching

    /// <summary>
    /// Writes <paramref name="data"/> at <paramref name="patchTarget"/>, keeping what was there in <paramref name="backup"/>: the pages made
    /// writable (and executable for code), and the instruction cache flushed after code.
    /// </summary>
    public void PatchData(PatchTargetKind targetKind, nint patchTarget, ReadOnlySpan<byte> data, Span<byte> backup)
    {
        bool code = targetKind == PatchTargetKind.Executable;
        nint start = patchTarget & ~(PageSize - 1);
        nuint length = (nuint)(patchTarget + data.Length - start);
        int protection = Bionic.Read | Bionic.Write | (code ? Bionic.Execute : 0);
        if (Bionic.Protect(start, length, protection) != 0) throw Bionic.Failure($"mprotect ({targetKind})");

        var target = new Span<byte>((void*)patchTarget, data.Length);
        target.TryCopyTo(backup);
        data.CopyTo(target);
        if (code) FlushInstructionCache(patchTarget, (nuint)data.Length);
    }

    /// <summary>
    /// Flushes the instruction cache over the range.
    /// </summary>
    public void FlushInstructionCache(nint address, nuint size) => _clearCache(address, address + (nint)size);

    #endregion
}
