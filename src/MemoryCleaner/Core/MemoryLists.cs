using System.Runtime.InteropServices;
using static MemoryCleaner.Native.NativeMethods;

namespace MemoryCleaner.Core;

/// <summary>
/// 物理内存的四个列表：Zero（已清零）/ Free（空闲）/ Modified（脏页待写）/ Standby（缓存）。
/// 只做读取，不需要管理员权限（NtQuerySystemInformation 的查询分支实测 SUCCESS）。
/// </summary>
public readonly record struct MemoryLists(
    long ZeroBytes,
    long FreeBytes,
    long ModifiedBytes,
    long StandbyBytes)
{
    /// <summary>四个列表合计，与 MEMORYSTATUSEX.ullAvailPhys 同量级（微软文档口径）。</summary>
    public long TotalBytes => ZeroBytes + FreeBytes + ModifiedBytes + StandbyBytes;
}

/// <summary>
/// 读取 SYSTEM_MEMORY_LIST_INFORMATION（NtQuerySystemInformation class 0x50）。
///
/// 为什么需要它：微软文档明确 ullAvailPhys = Zero + Free + Standby 三个列表之和
/// （https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex），
/// 因此"可用内存"里绝大多数是 standby 缓存。只报一个百分比会让用户误读成
/// "内存要被占满了"，而实际上 19 GB 缓存随时可回收。本机实测：可用 20.1 GB 中
/// 19.4 GB 是 standby。把四段摊开，工具才说得清自己到底动了什么。
///
/// 结构布局（x64，实测 176 字节，与返回长度一致）：
///   0x00 ZeroPageCount          0x08 FreePageCount
///   0x10 ModifiedPageCount      0x18 ModifiedNoWritePageCount   0x20 BadPageCount
///   0x28 PageCountByPriority[8] （standby，按优先级 8 档，需累加）
///   0x68 RepurposedPagesByPriority[8]   0xA8 ModifiedPageCountPageFile
/// </summary>
internal static class MemoryListsReader
{
    private const int SystemMemoryListInformation = 0x50;
    private const int BufferBytes = 176;   // x64：返回长度实测 176
    private const long PageBytes = 4096;   // x64 Win10/11 页大小固定 4 KB
    private const int OffZero = 0x00;
    private const int OffFree = 0x08;
    private const int OffModified = 0x10;
    private const int OffStandby = 0x28;

    // 复用 176 字节非托管缓冲，消除每次读取的 AllocHGlobal/FreeHGlobal 开销（仅 176B，随进程生命周期常驻）
    private static readonly object ReadLock = new();
    private static readonly IntPtr SharedBuffer = IntPtr.Size == 8 ? Marshal.AllocHGlobal(BufferBytes) : IntPtr.Zero;

    /// <summary>读取四段列表；非 x64 或调用失败返回 false（调用方保留原显示）。</summary>
    public static bool TryRead(out MemoryLists lists)
    {
        lists = default;
        if (IntPtr.Size != 8 || SharedBuffer == IntPtr.Zero) return false;

        lock (ReadLock)
        {
            try
            {
                if (NtQuerySystemInformation(SystemMemoryListInformation, SharedBuffer, BufferBytes, out _) != 0)
                    return false;

                long zero = Read(SharedBuffer, OffZero);
                long free = Read(SharedBuffer, OffFree);
                long modified = Read(SharedBuffer, OffModified);
                long standby = 0;
                for (int i = 0; i < 8; i++) standby += Read(SharedBuffer, OffStandby + i * 8);

                lists = new MemoryLists(zero * PageBytes, free * PageBytes, modified * PageBytes, standby * PageBytes);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static long Read(IntPtr buf, int offset) => Marshal.ReadIntPtr(buf, offset).ToInt64();
}
