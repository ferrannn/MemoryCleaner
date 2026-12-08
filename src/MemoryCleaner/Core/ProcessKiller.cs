using System.Diagnostics;
using MemoryCleaner.Config;
using static MemoryCleaner.Native.NativeMethods;

namespace MemoryCleaner.Core;

/// <summary>
/// 结束内存占用过高的进程。
/// 总开关 KillHighUsageProcesses（默认关，开启需确认）；KillActuallyTerminates=false 时
/// 只提示不真正结束（默认 true=直接结束）。白名单与系统关键进程（ProcessProtection）绝不结束。
/// 枚举全部改为 ProcessEnumerator（一次系统调用），仅对要动手的进程才开句柄。
/// </summary>
internal sealed class ProcessKiller : ICleaner
{
    public string Name => "结束高占用进程";

    public bool IsEnabled(AppConfig cfg) => cfg.KillHighUsageProcesses;

    public bool IsSupported => true;

    /// <summary>单个进程的工作集大小（字节），读取失败返回 -1。</summary>
    private static long GetWorkingSetBytes(Process proc)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, proc.Id);
        if (h == IntPtr.Zero) return -1;
        try
        {
            return GetProcessMemoryInfo(h, out PROCESS_MEMORY_COUNTERS c, (uint)System.Runtime.InteropServices.Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>())
                ? (long)(ulong)c.WorkingSetSize
                : -1;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// <summary>进程内存占用信息（供列表展示）。</summary>
    public sealed record ProcessMemInfo(int Pid, string Name, long WorkingSetBytes, bool IsProtected, bool IsWhitelisted);

    /// <summary>
    /// 枚举所有可读进程的工作集，按占用降序返回前 <paramref name="top"/> 个。
    /// 标注每个进程是否受保护（系统关键）/ 已在白名单。
    /// 用 ProcessEnumerator 一次系统调用取全量，毫秒级完成，零 OpenProcess。
    /// </summary>
    public static List<ProcessMemInfo> GetTopProcesses(ISet<string> whitelist, int top = 40)
    {
        var list = new List<ProcessMemInfo>();
        foreach (var p in ProcessEnumerator.GetAll())
        {
            if (p.WorkingSetBytes <= 0) continue;
            string normalized = ProcessFilter.NormalizeName(p.Name);
            bool isProtected = ProcessProtection.CriticalProcesses.Contains(normalized);
            bool isWhitelisted = whitelist.Contains(normalized) || whitelist.Contains(p.Name);
            list.Add(new ProcessMemInfo(p.Pid, normalized, p.WorkingSetBytes, isProtected, isWhitelisted));
        }
        return list
            .OrderByDescending(p => p.WorkingSetBytes)
            .Take(top)
            .ToList();
    }

    /// <summary>
    /// 找出工作集超过阈值且不在白名单的进程。
    /// 枚举用 ProcessEnumerator（毫秒级），仅对超过阈值且要动手的进程才开句柄。
    /// </summary>
    /// <param name="ctx">ctx.KillProcesses 为 true 才真正结束，否则仅统计（提示模式）。</param>
    public CleanResult Clean(CleanContext ctx)
    {
        var notes = new List<string>();
        int affected = 0;
        int failed = 0;   // 真实失败：启动结束动作后抛异常
        int skipped = 0;  // 正常竞态：已退出 / 读不到工作集，不计为"失败"
        long thresholdBytes = ctx.KillThresholdBytes;
        var whitelist = ctx.Whitelist;
        bool kill = ctx.KillProcesses;

        var processes = ctx.ProcessesSnapshot ?? ProcessEnumerator.GetAll();
        foreach (var p in processes)
        {
            try
            {
                if (p.Pid <= 4) continue;
                if (p.Name.Length == 0) continue; // 读不到名字的进程一律跳过：无法判定白名单/保护，宁可不动
                if (ProcessFilter.IsSkipped(p.Name, ProcessProtection.CriticalProcesses, whitelist)) continue;

                long ws = p.WorkingSetBytes;
                if (!ProcessFilter.ExceedsThreshold(ws, thresholdBytes)) continue;

                if (!kill)
                {
                    notes.Add($"{p.Name}(PID {p.Pid}) 占用 {ws / 1024 / 1024}MB（提示，未结束）");
                    affected++;
                    continue;
                }

                using var proc = Process.GetProcessById(p.Pid);
                // 杀之前用权威接口复核工作集：枚举快照可能已过期，避免误杀
                ws = GetWorkingSetBytes(proc);
                if (ws < 0) { skipped++; continue; } // 进程已退出等竞态，正常
                if (!ProcessFilter.ExceedsThreshold(ws, thresholdBytes)) continue; // 已降下来则放它一马

                try
                {
                    proc.Kill(entireProcessTree: false);
                    proc.WaitForExit(3000);
                    notes.Add($"已结束 {p.Name}(PID {p.Pid}) 释放约 {ws / 1024 / 1024}MB");
                    affected++;
                }
                catch (Exception ex)
                {
                    failed++;
                    notes.Add($"{proc.SafeName()} 结束失败: {ex.Message}");
                }
            }
            catch
            {
                skipped++; // GetProcessById 抛异常 = 进程已在快照间退出，正常竞态
            }
        }

        if (failed > 0 || skipped > 0)
            RunLog.Write($"进程处理完成：处理/提示 {affected} 个，{failed} 个结束失败，{skipped} 个跳过（已退出/读不到）");

        return new CleanResult(affected, 0, notes);
    }
}

internal static class ProcessExtensions
{
    public static string SafeName(this Process p)
    {
        try { return p.ProcessName; } catch { return $"PID {p.Id}"; }
    }
}