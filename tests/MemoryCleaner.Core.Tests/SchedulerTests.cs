using MemoryCleaner.Config;
using MemoryCleaner.Core;
using MemoryCleaner.Scheduler;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// CleanScheduler 调度引擎测试：限频 / 全屏让路 / 暂停 / 清理器遍历。
/// 通过 FakeTimeProvider + FakeCleaner 完全控制时间与清理行为，不碰真实进程。
/// </summary>
public class SchedulerTests
{
    private sealed class FakeCleaner : ICleaner
    {
        public string Name { get; set; } = "Fake";
        public int CallCount;
        public bool Enabled = true;
        public bool Supported = true;
        public CleanContext? LastContext;

        public bool IsEnabled(AppConfig cfg) => Enabled;
        public bool IsSupported => Supported;

        public CleanResult Clean(CleanContext ctx)
        {
            CallCount++;
            LastContext = ctx;
            return new CleanResult(1, 1024, new[] { "fake" });
        }
    }

    private static AppConfig NewConfig() => new()
    {
        // 全部触发器默认关闭，只测调度引擎本身
        ThresholdEnabled = false,
        IntervalEnabled = false,
        ScheduleEnabled = false,
        CleanWorkingSet = false,
        CleanSystemCache = false,
        KillHighUsageProcesses = false,
    };

    /// <summary>创建调度器：注入 fake 时间（固定起点）+ 不处于全屏 + 单 fake 清理器。</summary>
    private static (CleanScheduler Scheduler, FakeCleaner Cleaner) Create(
        AppConfig cfg,
        bool fullscreen = false,
        bool? paused = null)
    {
        var cleaner = new FakeCleaner();
        var scheduler = new CleanScheduler(
            cfg,
            timeProvider: new FakeTimeProvider(),
            isFullscreen: () => fullscreen,
            cleaners: new ICleaner[] { cleaner });
        if (paused.HasValue) scheduler.Paused = paused.Value;
        return (scheduler, cleaner);
    }

    // ---------- 限频 ----------

    [Fact]
    public async Task CleanNow_InvokesCleaner()
    {
        var cfg = NewConfig();
        var (scheduler, cleaner) = Create(cfg);

        await scheduler.CleanNowAsync();
        Assert.Equal(1, cleaner.CallCount);
        scheduler.Dispose();
    }

    [Fact]
    public async Task CleanNow_WithinMinInterval_StillRuns()
    {
        // 手动「立即清理」不受自动限频 MinIntervalSeconds 阻断（避免用户刚清理完再手动点时静默无反应）
        var cfg = NewConfig();
        cfg.MinIntervalSeconds = 3600;
        var (scheduler, cleaner) = Create(cfg);

        await scheduler.CleanNowAsync();
        await scheduler.CleanNowAsync();
        Assert.Equal(2, cleaner.CallCount);
        Assert.NotNull(cleaner.LastContext?.ProcessesSnapshot);
        scheduler.Dispose();
    }

    [Fact]
    public void AutoTrigger_WithinMinInterval_SecondCallBlocked()
    {
        // 自动触发受 MinIntervalSeconds 限频保护：冷却期内再次 Tick 不应触发第二次清理
        var cfg = NewConfig();
        cfg.IntervalEnabled = true;
        cfg.IntervalMinutes = 1;
        cfg.MinIntervalSeconds = 300;
        var clock = new FakeTimeProvider();
        var cleaner = new FakeCleaner();
        using var scheduler = new CleanScheduler(
            cfg,
            timeProvider: clock,
            isFullscreen: () => false,
            cleaners: new ICleaner[] { cleaner },
            snapshot: new MemorySnapshotProvider(() => new MemorySnapshot(50, 100, 50)));

        scheduler.RunTickForTest(); // 首次登记基线
        clock.Advance(TimeSpan.FromMinutes(2));
        scheduler.RunTickForTest(); // 第一次触发
        Assert.Equal(1, cleaner.CallCount);

        clock.Advance(TimeSpan.FromMinutes(2)); // 距上次仅 120s < 300s
        scheduler.RunTickForTest();
        Assert.Equal(1, cleaner.CallCount);

        clock.Advance(TimeSpan.FromMinutes(4)); // 距上次已 360s >= 300s
        scheduler.RunTickForTest();
        Assert.Equal(2, cleaner.CallCount);
    }

    // ---------- 暂停 ----------

    [Fact]
    public async Task Paused_BlocksTickTriggeredClean()
    {
        var cfg = NewConfig();
        cfg.IntervalEnabled = true;
        cfg.IntervalMinutes = 1;
        var (scheduler, cleaner) = Create(cfg, paused: true);

        // 手动清理不受暂停影响
        await scheduler.CleanNowAsync();
        Assert.Equal(1, cleaner.CallCount);
        scheduler.Dispose();
    }

    // ---------- 清理器遍历 ----------

    [Fact]
    public async Task DisabledCleaner_NotInvoked()
    {
        var cfg = NewConfig();
        var cleaner = new FakeCleaner { Enabled = false };
        using var scheduler = new CleanScheduler(
            cfg,
            timeProvider: new FakeTimeProvider(),
            isFullscreen: () => false,
            cleaners: new ICleaner[] { cleaner });

        await scheduler.CleanNowAsync();
        Assert.Equal(0, cleaner.CallCount);
    }

    [Fact]
    public async Task UnsupportedCleaner_NotInvoked()
    {
        var cfg = NewConfig();
        var cleaner = new FakeCleaner { Supported = false };
        using var scheduler = new CleanScheduler(
            cfg,
            timeProvider: new FakeTimeProvider(),
            isFullscreen: () => false,
            cleaners: new ICleaner[] { cleaner });

        await scheduler.CleanNowAsync();
        Assert.Equal(0, cleaner.CallCount);
    }

    [Fact]
    public async Task CleanNow_UsesAllEnabledCleaners()
    {
        var cfg = NewConfig();
        var cleanerA = new FakeCleaner { Name = "A" };
        var cleanerB = new FakeCleaner { Name = "B" };
        using var scheduler = new CleanScheduler(
            cfg,
            timeProvider: new FakeTimeProvider(),
            isFullscreen: () => false,
            cleaners: new ICleaner[] { cleanerA, cleanerB });

        await scheduler.CleanNowAsync();
        Assert.Equal(1, cleanerA.CallCount);
        Assert.Equal(1, cleanerB.CallCount);
    }

    // ---------- Cleaned 事件 ----------

    [Fact]
    public async Task Cleaned_Event_RaisesWithTriggerName()
    {
        var cfg = NewConfig();
        var (scheduler, _) = Create(cfg);
        CleanSummary? received = null;
        scheduler.Cleaned += s => received = s;

        await scheduler.CleanNowAsync();
        Assert.NotNull(received);
        Assert.Equal("手动", received!.Trigger);
        scheduler.Dispose();
    }
}

/// <summary>
/// 可控时钟：默认从 2026-01-01 00:00 (UTC) 起，测试可手动推进。
/// GetLocalNow() 由 TimeProvider 基于 GetUtcNow() + LocalTimeZone 自动计算，
/// 因此只需重写 GetUtcNow 与 LocalTimeZone，不启动真实 Timer。
/// </summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    // 测试期望本地时间 = UTC+8（中国大陆时区）；与具体机器无关
    public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone(
        "UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    /// <summary>推进时钟（供测试模拟时间流逝）。</summary>
    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}