using MemoryCleaner.Config;
using MemoryCleaner.Core;
using MemoryCleaner.Scheduler.Triggers;

namespace MemoryCleaner.Scheduler;

/// <summary>
/// 清理结果汇总。
/// </summary>
public sealed record CleanSummary(
    string Trigger,
    int ProcessesTouched,
    long BytesFreed,
    IReadOnlyList<string> Notes);

/// <summary>
/// 统一清理调度引擎：周期性 Tick，综合所有触发器，防重入、限频。
/// </summary>
public sealed class CleanScheduler : IDisposable
{
    private readonly List<ICleanTrigger> _triggers = new()
    {
        new ThresholdTrigger(),
        new IntervalTrigger(),
        new CronTimeTrigger(),
    };

    // 已注册的清理器：新增清理方式 = 新建 ICleaner 实现 + AppConfig 加开关，
    // 在此列表加一项即可，RunClean 无需改动。
    private readonly IReadOnlyList<ICleaner> _cleaners;

    private readonly MemorySnapshotProvider _snapshot;
    private readonly TimeProvider _timeProvider;
    private readonly Func<bool> _isFullscreen;
    private readonly ITimer _timer;
    private readonly object _cleanLock = new();
    private DateTimeOffset _lastClean = DateTimeOffset.MinValue;
    private bool _isCleaning;
    private bool _disposed;

    private volatile AppConfig _config;
    /// <summary>当前配置（后台 Timer 线程与 UI 线程并发读写，volatile 保证可见性）。</summary>
    public AppConfig Config
    {
        get => _config;
        private set => _config = value;
    }

    /// <summary>暂停自动清理（手动"立即清理"不受影响）。</summary>
    public bool Paused { get; set; }

    /// <summary>清理完成后回调（在后台线程触发，UI 需 Invoke）。</summary>
    public event Action<CleanSummary>? Cleaned;
    /// <summary>每次 Tick 后回调当前内存占用，用于刷新托盘图标（后台线程）。</summary>
    public event Action<MemorySnapshot>? MemoryUpdated;
    /// <summary>一轮清理开始（后台线程；用于 UI 显示"清理中…"状态）。</summary>
    public event Action? CleaningStarted;
    /// <summary>一轮清理结束（后台线程，无论成功失败触发）。</summary>
    public event Action? CleaningFinished;

    public CleanScheduler(
        AppConfig config,
        TimeProvider? timeProvider = null,
        Func<bool>? isFullscreen = null,
        IEnumerable<ICleaner>? cleaners = null,
        MemorySnapshotProvider? snapshot = null)
    {
        Config = config;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _isFullscreen = isFullscreen ?? ForegroundState.IsFullscreenAppRunning;
        _cleaners = cleaners?.ToArray() ?? new ICleaner[]
        {
            new WorkingSetCleaner(),
            new SystemCacheCleaner(),
            new ProcessKiller(),
        };
        _snapshot = snapshot ?? new MemorySnapshotProvider(MemoryInfoProvider.GetSnapshot);
        _timer = _timeProvider.CreateTimer(Tick, null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
    }

    public void UpdateConfig(AppConfig config)
    {
        lock (_cleanLock)
        {
            Config = config;
            foreach (var t in _triggers) t.Reset();
        }
    }

    private void Tick(object? state)
    {
        try
        {
            var snap = _snapshot.Get();
            SafeInvoke(() => MemoryUpdated?.Invoke(snap));

            // 在锁内完成"限频判断 + 触发器求值"，与 UpdateConfig 的 Reset 互斥，消除并发
            ICleanTrigger? fired = null;
            lock (_cleanLock)
            {
                if (_disposed || _isCleaning) return;
                var now = _timeProvider.GetLocalNow();
                if ((now - _lastClean).TotalSeconds < Config.MinIntervalSeconds) return;
                if (Paused) return;
                // 全屏程序运行时让路（仅自动触发；CleanNow 不受此限制）
                if (Config.SkipWhenFullscreen && _isFullscreen()) return;

                // 复用本 tick 已取好的快照，避免触发器再调一次 GlobalMemoryStatusEx
                var provider = new MemorySnapshotProvider(() => snap);
                fired = _triggers.FirstOrDefault(t => t.ShouldFire(now.LocalDateTime, Config, provider));
            }
            if (fired != null)
                RunClean(fired.Name);
        }
        catch (Exception ex)
        {
            // 后台 Timer 回调绝不允许抛出（否则进程直接终止）
            CrashLog.Write(ex, "SchedulerTick");
            RunLog.Write($"调度 Tick 异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 手动立即清理（受 _disposed 防护，不受 Paused 影响）。
    /// 全程在后台线程执行：全量进程枚举 + 系统缓存清理可能耗时 1~3 秒，
    /// 若在 UI 线程同步跑（菜单点击/双击托盘/热键）会冻结界面，改后台后
    /// 事件仍经 Cleaned 回投 UI 线程（TrayAppContext 已用 UiInvoker 处理）。
    /// </summary>
    public void CleanNow() => _ = CleanNowAsync();

    /// <summary>CleanNow 的可等待版本（测试直接 await，确保断言发生在清理完成后）。</summary>
    internal Task CleanNowAsync()
    {
        lock (_cleanLock)
        {
            if (_disposed) return Task.CompletedTask;
        }
        return Task.Run(() => RunClean("手动"));
    }

    private static void SafeInvoke(Action a)
    {
        try { a(); } catch { /* 订阅者异常不向上传播 */ }
    }

    private void RunClean(string triggerName)
    {
        // 防重入 + 限频：先检查再消费触发器，避免吞掉已锁存的触发状态
        lock (_cleanLock)
        {
            if (_disposed || _isCleaning) return;
            if ((_timeProvider.GetLocalNow() - _lastClean).TotalSeconds < Config.MinIntervalSeconds) return;
            _isCleaning = true;
        }

        // 通知 UI"清理开始"（后台线程；订阅方需自行投递回 UI 线程）
        SafeInvoke(() => CleaningStarted?.Invoke());
        try
        {
            long beforeAvail = (long)MemoryInfoProvider.GetSnapshot().AvailPhysBytes;
            var notes = new List<string>();
            int touched = 0;

            var cfg = Config;
            // 白名单在此同样生效：清空工作集会让进程重新缺页读回，对游戏等实时程序可感知
            var ctx = new CleanContext(
                Whitelist: cfg.WhitelistSet,
                SystemCacheGentle: cfg.SystemCacheGentle,
                KillThresholdBytes: cfg.KillThresholdMB * 1024L * 1024L,
                KillProcesses: cfg.KillActuallyTerminates);

            // 统一遍历清理器：开关判断由各清理器的 IsEnabled 负责
            foreach (var cleaner in _cleaners)
            {
                if (!cleaner.IsEnabled(cfg) || !cleaner.IsSupported) continue;
                try
                {
                    var r = cleaner.Clean(ctx);
                    touched += r.ProcessesTouched;
                    notes.AddRange(r.Notes);
                }
                catch (Exception ex)
                {
                    // 单个清理器失败不影响其他清理器
                    CrashLog.Write(ex, $"Cleaner:{cleaner.Name}");
                    RunLog.Write($"清理器 {cleaner.Name} 执行异常: {ex.Message}");
                    notes.Add($"{cleaner.Name} 失败: {ex.Message}");
                }
            }

            long afterAvail = (long)MemoryInfoProvider.GetSnapshot().AvailPhysBytes;
            long freed = Math.Max(0, afterAvail - beforeAvail);
            _lastClean = _timeProvider.GetLocalNow();

            SafeInvoke(() => Cleaned?.Invoke(new CleanSummary(triggerName, touched, freed, notes)));
        }
        catch (Exception ex)
        {
            // 清理过程异常不致命，下一次 Tick 继续
            CrashLog.Write(ex, "SchedulerRunClean");
            RunLog.Write($"清理执行异常 ({triggerName}): {ex.Message}");
        }
        finally
        {
            lock (_cleanLock) _isCleaning = false;
            // Dispose 后不再排事件：此时 ExitThreadCore 可能已释放 History/托盘，
            // 再投递 CleaningFinished 会让回调对已释放对象操作
            if (!_disposed)
                SafeInvoke(() => CleaningFinished?.Invoke());
        }
    }

    /// <summary>
    /// 停止调度并短暂等待在途清理完成（避免退出时中断 Kill/清理循环）。
    /// 幂等：关机回调（SessionWatcher）与正常退出可能都会调用，重复调用安全。
    /// </summary>
    public void Dispose()
    {
        lock (_cleanLock)
        {
            if (_disposed) return; // 幂等保护
            _disposed = true;
        }

        // 停止计时器（ITimer 无带句柄的重载，直接用 Dispose 等待回调返回）
        _timer.Dispose();

        // 短暂等待进行中的清理收尾
        for (int i = 0; i < 30; i++)
        {
            lock (_cleanLock)
            {
                if (!_isCleaning) return;
            }
            Thread.Sleep(100);
        }
    }
}
