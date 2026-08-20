using MemoryCleaner.Core;
using MemoryCleaner.UI;

namespace MemoryCleaner;

internal static class Program
{
    private static Mutex? _mutex;

    [STAThread]
    static void Main()
    {
        // 全局异常兜底必须先于任何窗体/线程挂接，保证托盘程序不静默崩溃：
        // 用户看不到窗口，崩溃无感知。日志写入数据目录，便于事后排查。
        Application.ThreadException += (s, e) =>
        {
            CrashLog.Write(e.Exception, "ThreadException");
            // handler 存在即视为已处理，UI 线程异常不会终止进程；仅记录
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            CrashLog.Write(e.ExceptionObject as Exception ?? new Exception("Unknown fatal error"), "UnhandledException");
        };
        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            CrashLog.Write(e.Exception, "UnobservedTask");
            e.SetObserved(); // fire-and-forget 任务异常记录后标记已观察，防止进程终止
        };

        // 单实例（Global\ 前缀在多会话/RDP 下可能抛异常，必须 try/catch）
        try
        {
            _mutex = new Mutex(true, @"Global\MemoryCleaner_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show("MemoryCleaner 已在运行，请查看系统托盘。", "MemoryCleaner",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        catch (AbandonedMutexException)
        {
            // 上一个实例异常退出后 Mutex 被遗弃，当前实例可以接管；
            // 先释放被遗弃的旧句柄再重建，避免句柄泄漏
            _mutex?.Dispose();
            _mutex = new Mutex(true, @"Global\MemoryCleaner_SingleInstance", out _);
        }
        catch (Exception ex)
        {
            // Mutex 创建失败（如权限问题）→ 记录日志但继续运行，不阻塞程序。
            // 代价是可能双实例（双托盘/热键冲突），后果受控，比沉默退出可接受。
            CrashLog.Write(ex, "MutexInit");
            RunLog.Write($"单实例 Mutex 创建失败: {ex.Message}，继续运行（可能多实例）");
        }

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        // 安装 UI 同步上下文：TrayAppContext 构造（含 UiInvoker）依赖它把后台回调投递回 UI 线程。
        // 不显式设置的话，Application.Run 之前 SynchronizationContext.Current 是 null。
        WindowsFormsSynchronizationContext.AutoInstall = true;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        // 上次自动更新若重启失败，先告知用户再进入托盘常驻
        Core.UpdateFailureNotifier.NotifyIfPending();
        Application.Run(new TrayAppContext());

        GC.KeepAlive(_mutex);
    }
}

/// <summary>
/// 崩溃日志：写入数据目录 error.log（追加），自带时间戳与异常链。
/// 绝不抛出——日志写失败只吞掉，避免在异常处理里二次崩溃。
/// </summary>
internal static class CrashLog
{
    private static readonly object Lock = new();

    public static void Write(Exception ex, string source)
    {
        try
        {
            var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {ex}\n\n";
            lock (Lock)
            {
                var path = Config.AppPaths.Combine("error.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                System.IO.File.AppendAllText(path, entry);
            }
        }
        catch
        {
            // 日志写失败不致命，绝不在异常处理里再抛
        }
    }
}
