using System.Diagnostics;
using Microsoft.Win32;

namespace MemoryCleaner.Config;

/// <summary>
/// 开机自启：优先用任务计划程序（Task Scheduler）实现"登录后延迟启动"，注册表 Run 键作兜底。
///
/// 为什么换任务计划：
/// - 注册表 Run 在登录瞬间所有自启一起抢资源，任务计划可设延迟（这里 30 秒）；
/// - 任务计划有失败重试与状态查询，更稳。
/// 为什么保留注册表兜底：schtasks 创建任务在个别环境可能被策略限制/静默失败，此时回退
/// 到旧注册表方案，保证"开启自启"绝不静默丢失。
///
/// 自动迁移：旧版写的注册表 Run 项，启用时若任务创建成功则顺手清除，避免双份自启。
/// </summary>
internal static class StartupManager
{
    /// <summary>创建任务/删除注册表项的标记名（唯一，避免与系统或其他程序冲突）。</summary>
    private const string TaskName = "MemoryCleaner";
    /// <summary>登录延迟：30 秒。schtasks /DELAY 语法为 "MMMM:SS"（分:秒），故 "0000:30"。</summary>
    private const string Delay = "0000:30";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "MemoryCleaner";

    /// <summary>配置"启用自启"：优先建任务计划（成功后清除旧注册表项），失败回退注册表。</summary>
    public static void Set(bool enable)
    {
        if (enable)
        {
            string exe = Environment.ProcessPath ?? System.Windows.Forms.Application.ExecutablePath;
            if (TryCreateTask(exe))
            {
                TryDeleteRegistryValue(); // 迁移：旧的注册表项不再需要
            }
            else if (!TrySetRegistryValue(exe))
            {
                // 双重兜底都失败：任务计划与注册表均写不进（权限/环境异常），必须留痕可排查
                MemoryCleaner.Core.RunLog.Write($"开机自启设置失败：任务计划与注册表均写入失败（exe={exe}）");
            }
        }
        else
        {
            TryDeleteTask();
            TryDeleteRegistryValue();
        }
    }

    /// <summary>任务计划或注册表任一存在即视为"已启用"（兼容迁移期两种来源）。</summary>
    public static bool IsEnabled()
    {
        try
        {
            return TaskExists() || RegistryEnabled();
        }
        catch
        {
            return false;
        }
    }

    // ---------- 任务计划（schtasks.exe，零第三方依赖） ----------

    private static bool TryCreateTask(string exe)
    {
        try
        {
            // 创建"登录时触发 + 延迟 30 秒"的当前用户任务。/F 覆盖已存在；/RL LIMITED 最低权限
            int code = RunSchTasks($"/Create /TN {TaskName} /TR \"\\\"{exe}\\\"\" /SC ONLOGON /DELAY {Delay} /RL LIMITED /F");
            if (code == 0) return true;

            // 某些环境下 DELAY 不被老版 Windows（<Win10）接受：去掉延迟重试一次
            code = RunSchTasks($"/Create /TN {TaskName} /TR \"\\\"{exe}\\\"\" /SC ONLOGON /RL LIMITED /F");
            return code == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TaskExists()
    {
        try
        {
            // /Query 成功（0）即任务存在
            return RunSchTasks($"/Query /TN {TaskName}") == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryDeleteTask()
    {
        try
        {
            return RunSchTasks($"/Delete /TN {TaskName} /F") == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 执行 schtasks 并等待退出码。进程启动失败返回 -1；超时返回 -2。
    /// 注意：调用方（TryCreateTask 等）会对 schtasks 失败做注册表兜底，异常不会外溢。
    /// </summary>
    private static int RunSchTasks(string arguments)
    {
        // 不要 CreateNoWindow=false：schtasks 无窗口；隐藏窗口属性避免一闪
        Process? p;
        try
        {
            p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch
        {
            return -1; // 启动失败（schtasks 不存在等），由调用方回退注册表
        }
        if (p == null) return -1;
        using (p)
        {
            try
            {
                if (!p.WaitForExit(15000))
                {
                    p.Kill();
                    return -2; // 超时视为失败
                }
                return p.ExitCode;
            }
            catch
            {
                return -1;
            }
        }
    }

    // ---------- 注册表兜底（旧方案） ----------

    private static bool RegistryEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppName) != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySetRegistryValue(string exe)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key == null) return false;
            key.SetValue(AppName, $"\"{exe}\"");
            return true;
        }
        catch
        {
            // 无权限等情况失败
            return false;
        }
    }

    private static void TryDeleteRegistryValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(AppName, throwOnMissingValue: false);
        }
        catch
        {
            // 忽略
        }
    }
}
