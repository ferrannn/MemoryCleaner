using System.Diagnostics;
using MemoryCleaner.Config;
using static MemoryCleaner.Native.NativeMethods;

namespace MemoryCleaner.Core;

/// <summary>
/// 清理结果。
/// </summary>
public sealed record CleanResult(
    int ProcessesTouched,
    long BytesFreedEstimate,
    IReadOnlyList<string> Notes);

/// <summary>
/// 清空各进程工作集（EmptyWorkingSet）。
/// 跳过系统关键进程与无权限进程，安全、最常用的内存清理手段。
/// </summary>
internal sealed class WorkingSetCleaner : ICleaner
{
    public string Name => "清空工作集";

    public bool IsEnabled(AppConfig cfg) => cfg.CleanWorkingSet;

    public bool IsSupported => true;

    // 绝对不能碰的系统关键进程
    private static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "Secure System",
        "csrss", "smss", "wininit", "winlogon", "lsass", "lsaiso", "services",
        "svchost", "dwm", "explorer", "SystemSettings", "MemoryCleaner",
    };

    /// <param name="ctx">白名单进程的工作集同样不清理。清空工作集会让进程的页面被迫重新
    /// 缺页读回，对游戏等实时程序是可感知的卡顿，因此白名单必须在此同样生效，
    /// 而不能只保护「结束进程」。</param>
    public CleanResult Clean(CleanContext ctx)
    {
        long beforeAvail = (long)MemoryInfoProvider.GetSnapshot().AvailPhysBytes;
        int touched = 0;
        int failed = 0;   // 真实清理失败（EmptyWorkingSet 返回 false / 异常）
        int skipped = 0;  // 正常竞态（无权限 / 进程已退出），不计为"失败"
        var whitelist = ctx.Whitelist;

        // 用 ProcessEnumerator 一次拿全量进程（PID+名字），先做保护/白名单过滤，
        // 只对真正要清理的进程开句柄——避免 Process.GetProcesses() 为所有进程创建对象。
        foreach (var p in ProcessEnumerator.GetAll())
        {
            if (p.Pid <= 4) continue; // Idle / System
            if (CriticalProcesses.Contains(p.Name)) continue;
            if (whitelist != null && whitelist.Contains(p.Name)) continue;

            try
            {
                IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, false, p.Pid);
                if (h == IntPtr.Zero)
                {
                    skipped++; // 无权限/已退出是常态，不是故障
                    continue;
                }
                try
                {
                    if (EmptyWorkingSet(h))
                        touched++;
                    else
                        failed++;
                }
                finally
                {
                    CloseHandle(h);
                }
            }
            catch
            {
                failed++;
            }
        }

        long afterAvail = (long)MemoryInfoProvider.GetSnapshot().AvailPhysBytes;
        long freed = Math.Max(0, afterAvail - beforeAvail);

        if (failed > 0)
            RunLog.Write($"清空工作集完成：触及 {touched} 个进程，{failed} 个清理失败，{skipped} 个跳过（无权限/已退出）");

        return new CleanResult(touched, freed, Array.Empty<string>());
    }
}
