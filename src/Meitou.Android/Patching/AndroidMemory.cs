using MonoMod.Core.Platforms;

namespace Meitou.Android.Patching;

/// <summary>
/// Pages for MonoMod's stubs, cut into blocks (<see cref="AndroidSystem"/>); blocks are not given back, as stubs live as long as their patch.
/// </summary>
sealed class AndroidMemory(nint pageSize) : IMemoryAllocator
{
    /// <summary>
    /// How far apart the places tried for a page near a target are.
    /// </summary>
    const nint Step = 1 << 20;

    /// <summary>
    /// Guards <see cref="_pages"/>.
    /// </summary>
    readonly Lock _lock = new();
    /// <summary>
    /// The pages mapped so far.
    /// </summary>
    readonly List<Page> _pages = [];

    /// <summary>
    /// The largest block: one page.
    /// </summary>
    public int MaxSize => (int)pageSize;

    /// <summary>
    /// A block anywhere.
    /// </summary>
    public bool TryAllocate(AllocationRequest request, out IAllocatedMemory allocated)
    {
        lock (_lock)
        {
            foreach (var page in _pages)
            {
                if (page.TryCut(request, out allocated)) return true;
            }

            return TryMap(0, 0, request, nint.MinValue, nint.MaxValue, out allocated);
        }
    }

    /// <summary>
    /// A block within the request's bounds (a branch's reach from its target): from a page already there, else a new page tried at growing
    /// distances on both sides of the target.
    /// </summary>
    public bool TryAllocateInRange(PositionedAllocationRequest request, out IAllocatedMemory allocated)
    {
        nint low = request.LowBound;
        nint high = request.HighBound - request.Base.Size;
        lock (_lock)
        {
            if (TryCutInRange(request.Base, low, high, out allocated)) return true;

            nint target = request.Target & ~(pageSize - 1);
            for (nint distance = Step; target - distance > low || target + distance < high; distance += Step)
            {
                if (target + distance < high && TryMap(target + distance, Bionic.FixedNoReplace, request.Base, low, high, out allocated)) return true;
                if (target - distance > low && TryMap(target - distance, Bionic.FixedNoReplace, request.Base, low, high, out allocated)) return true;
            }
        }

        allocated = null!;
        return false;
    }

    /// <summary>
    /// A block from a page already mapped whose next free address is within [<paramref name="low"/>, <paramref name="high"/>].
    /// </summary>
    bool TryCutInRange(AllocationRequest request, nint low, nint high, out IAllocatedMemory allocated)
    {
        foreach (var page in _pages)
        {
            bool inRange = page.Next >= low && page.Next + request.Alignment <= high;
            if (inRange && page.TryCut(request, out allocated)) return true;
        }

        allocated = null!;
        return false;
    }

    /// <summary>
    /// Maps a page at <paramref name="address"/> (0: anywhere) and cuts the block from it; false when the page cannot be had there.
    /// </summary>
    bool TryMap(nint address, int flags, AllocationRequest request, nint low, nint high, out IAllocatedMemory allocated)
    {
        allocated = null!;
        if (request.Size > pageSize) return false;

        int protection = Bionic.Read | Bionic.Write | (request.Executable ? Bionic.Execute : 0);
        nint start = Bionic.Map(address, (nuint)pageSize, protection, Bionic.Private | Bionic.Anonymous | flags, -1, 0);
        if (start == -1) return false;

        if (start < low || start > high)
        {
            _ = Bionic.Unmap(start, (nuint)pageSize);
            return false;
        }

        var page = new Page(start, start + pageSize, request.Executable);
        _pages.Add(page);
        return page.TryCut(request, out allocated);
    }

    /// <summary>
    /// A mapped page and its next free address.
    /// </summary>
    sealed class Page(nint start, nint end, bool executable)
    {
        /// <summary>
        /// The next free address.
        /// </summary>
        public nint Next { get; private set; } = start;

        /// <summary>
        /// The next aligned block, when the page has room and the right protection.
        /// </summary>
        public bool TryCut(AllocationRequest request, out IAllocatedMemory allocated)
        {
            allocated = null!;
            nint at = (Next + request.Alignment - 1) / request.Alignment * request.Alignment;
            if (request.Executable != executable || at + request.Size > end) return false;

            Next = at + request.Size;
            allocated = new Block(at, request.Size, executable);
            return true;
        }
    }

    /// <summary>
    /// A block of a page.
    /// </summary>
    sealed unsafe class Block(nint address, int size, bool executable) : IAllocatedMemory
    {
        /// <summary>
        /// Whether the block's page is executable.
        /// </summary>
        public bool IsExecutable => executable;

        /// <summary>
        /// The block's address.
        /// </summary>
        public nint BaseAddress => address;

        /// <summary>
        /// The block's size in bytes.
        /// </summary>
        public int Size => size;

        /// <summary>
        /// The block's bytes.
        /// </summary>
        public Span<byte> Memory => new((void*)address, size);

        /// <summary>
        /// Nothing: blocks are not given back.
        /// </summary>
        public void Dispose()
        {
        }
    }
}
