using System.Diagnostics;
using MemoryCleaner.Config;
using static MemoryCleaner.Native.NativeMethods;

namespace MemoryCleaner.Core;

/// <summary>
/// 结束内存占用过高的进程。
/// 默认【仅提示不结束】，需用户显式开启；白名单与系统关键进程绝不结束。
/// </summary>
internal sealed class ProcessKiller : ICleaner
{
    public string Name => "结束高占用进程";

    public bool IsEnabled(AppConfig cfg) => cfg.KillHighUsageProcesses;

    public bool IsSupported => true;

    private static readonly HashSet<string> NeverKill = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "Secure System",
        "csrss", "smss", "wininit", "winlogon", "lsass", "lsaiso", "services",
        "svchost", "dwm", "explorer", "MemoryCleaner",
    };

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
    /// </summary>
    public static List<ProcessMemInfo> GetTopProcesses(ISet<string> whitelist, int top = 40)
    {
        var list = new List<ProcessMemInfo>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4) { continue; }
                string name;
                try { name = proc.ProcessName; }
                catch { continue; }

                long ws = GetWorkingSetBytes(proc);
                if (ws < 0) continue;

                bool isProtected = NeverKill.Contains(name);
                bool isWhitelisted = whitelist.Contains(name);
                list.Add(new ProcessMemInfo(proc.Id, name, ws, isProtected, isWhitelisted));
            }
            catch
            {
                // 单个失败忽略
            }
            finally
            {
                proc.Dispose();
            }
        }
        return list
            .OrderByDescending(p => p.WorkingSetBytes)
            .Take(top)
            .ToList();
    }

    /// <summary>
    /// 找出工作集超过阈值且不在白名单的进程。
    /// </summary>
    /// <param name="ctx">ctx.KillProcesses 为 true 才真正结束，否则仅统计（提示模式）。</param>
    public CleanResult Clean(CleanContext ctx)
    {
        var notes = new List<string>();
        int affected = 0;
        long thresholdBytes = ctx.KillThresholdBytes;
        var whitelist = ctx.Whitelist;
        bool kill = ctx.KillProcesses;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4) continue;
                string name;
                try { name = proc.ProcessName; }
                catch { continue; }

                if (NeverKill.Contains(name) || whitelist.Contains(name)) continue;

                long ws = GetWorkingSetBytes(proc);
                if (ws < 0 || ws < thresholdBytes) continue;

                if (!kill)
                {
                    notes.Add($"{name}(PID {proc.Id}) 占用 {ws / 1024 / 1024}MB（提示，未结束）");
                    affected++;
                    continue;
                }

                proc.Kill(entireProcessTree: false);
                proc.WaitForExit(3000);
                notes.Add($"已结束 {name}(PID {proc.Id}) 释放约 {ws / 1024 / 1024}MB");
                affected++;
            }
            catch (Exception ex)
            {
                notes.Add($"{proc.SafeName()} 结束失败: {ex.Message}");
            }
            finally
            {
                proc.Dispose();
            }
        }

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
