using System.Runtime.InteropServices;

namespace Meitou.Android.Patching;

/// <summary>
/// The C library calls <see cref="AndroidSystem"/> and <see cref="AndroidMemory"/> make, with Linux's arm64 constants (bionic uses the
/// kernel's).
/// </summary>
static unsafe partial class Bionic
{
    /// <summary>
    /// <c>PROT_READ</c>.
    /// </summary>
    public const int Read = 1;
    /// <summary>
    /// <c>PROT_WRITE</c>.
    /// </summary>
    public const int Write = 2;
    /// <summary>
    /// <c>PROT_EXEC</c>.
    /// </summary>
    public const int Execute = 4;
    /// <summary>
    /// <c>MAP_PRIVATE</c>.
    /// </summary>
    public const int Private = 2;
    /// <summary>
    /// <c>MAP_ANONYMOUS</c>.
    /// </summary>
    public const int Anonymous = 0x20;
    /// <summary>
    /// <c>MAP_FIXED_NOREPLACE</c>: the address asked for, or fail.
    /// </summary>
    public const int FixedNoReplace = 0x100000;
    /// <summary>
    /// <c>O_CLOEXEC</c>.
    /// </summary>
    public const int CloseOnExec = 0x80000;
    /// <summary>
    /// <c>EFAULT</c>: an address the process cannot read.
    /// </summary>
    public const int BadAddress = 14;

    /// <summary>
    /// <c>mmap</c>; -1 on failure.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    public static partial nint Map(nint address, nuint length, int protection, int flags, int file, nint offset);

    /// <summary>
    /// <c>munmap</c>.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "munmap", SetLastError = true)]
    public static partial int Unmap(nint address, nuint length);

    /// <summary>
    /// <c>mprotect</c>.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "mprotect", SetLastError = true)]
    public static partial int Protect(nint address, nuint length, int protection);

    /// <summary>
    /// <c>pipe2</c>.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "pipe2", SetLastError = true)]
    public static partial int Pipe(int* files, int flags);

    /// <summary>
    /// <c>write</c>.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    public static partial nint WriteFile(int file, nint buffer, nint count);

    /// <summary>
    /// <c>read</c>.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    public static partial nint ReadFile(int file, nint buffer, nint count);

    /// <summary>
    /// The last call's failure, with what was attempted.
    /// </summary>
    public static Exception Failure(string what) => new InvalidOperationException(what + ": errno " + Marshal.GetLastPInvokeError());
}
