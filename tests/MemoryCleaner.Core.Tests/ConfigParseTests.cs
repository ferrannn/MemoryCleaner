using MemoryCleaner.Config;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// AppConfig.TryParse 单测：配置加载与「导入配置」共用的解析入口。
/// 覆盖合法解析 / 损坏文件 fail-closed / 数值钳制。这是导入功能的安全核心——损坏或
/// 恶意配置必须先被钳制到安全范围、或直接拒绝，绝不能半解析引入失控清理。
/// </summary>
public class ConfigParseTests
{
    [Fact]
    public void TryParse_ValidJson_ParsesValues()
    {
        const string json = """
            {
              "CleanWorkingSet": true,
              "ThresholdPercent": 75,
              "IntervalMinutes": 45,
              "KillThresholdMB": 4096,
              "MinIntervalSeconds": 120,
              "DailyTimes": ["08:00", "20:30"],
              "ProcessWhitelist": ["game", "editor"]
            }
            """;

        var cfg = AppConfig.TryParse(json);

        Assert.NotNull(cfg);
        Assert.True(cfg!.CleanWorkingSet);
        Assert.Equal(75, cfg.ThresholdPercent);
        Assert.Equal(45, cfg.IntervalMinutes);
        Assert.Equal(4096, cfg.KillThresholdMB);
        Assert.Equal(120, cfg.MinIntervalSeconds);
        Assert.Equal(2, cfg.DailyTimes.Count);
        Assert.Equal(2, cfg.ProcessWhitelist.Count);
    }

    [Fact]
    public void TryParse_MalformedJson_ReturnsNull()
    {
        // 截断 / 乱码 —— fail-closed：绝不半解析
        Assert.Null(AppConfig.TryParse("{"));
        Assert.Null(AppConfig.TryParse("this is not json {{{{"));
        Assert.Null(AppConfig.TryParse(""));
        Assert.Null(AppConfig.TryParse("null"));
    }

    [Fact]
    public void TryParse_NumbersAreClamped()
    {
        // 恶意/手误配置：阈值 1、间隔 0 —— 必须钳制到安全下限，防止每个 Tick 全量清理
        const string json = """
            {
              "ThresholdPercent": 1,
              "IntervalMinutes": 0,
              "KillThresholdMB": 1,
              "MinIntervalSeconds": 0
            }
            """;

        var cfg = AppConfig.TryParse(json);

        Assert.NotNull(cfg);
        Assert.Equal(50, cfg!.ThresholdPercent);
        Assert.Equal(1, cfg.IntervalMinutes);
        Assert.Equal(256, cfg.KillThresholdMB);
        Assert.Equal(10, cfg.MinIntervalSeconds);
    }

    [Fact]
    public void TryParse_InvalidHotkey_IsDisabled()
    {
        // 注入 Win 键位组合的热键：钳制后应被禁用（与 ConfigSanitizeTests 同语义路径）
        const string json = """
            { "HotkeyEnabled": true, "HotkeyValue": 131163 }
            """;

        var cfg = AppConfig.TryParse(json);

        Assert.NotNull(cfg);
        Assert.False(cfg!.HotkeyEnabled);
        Assert.Equal(0, cfg.HotkeyValue);
    }

    [Fact]
    public void CopyFrom_CopiesAllValues_KeepsReference()
    {
        // 【导入配置】回填语义：CopyFrom 应完整搬运全部可移植字段、保持目标引用不变
        // （外部与 SettingsForm 持同一引用），并让白名单缓存失效（list 被替换）。
        var target = new AppConfig { ThresholdPercent = 80, ProcessWhitelist = new List<string> { "old" } };
        var before = target.WhitelistSet; // 产出旧缓存
        var src = new AppConfig
        {
            CleanWorkingSet = true,
            CleanSystemCache = true,
            SystemCacheGentle = false,
            KillHighUsageProcesses = true,
            KillActuallyTerminates = false,
            ThresholdEnabled = false,
            ThresholdPercent = 66,
            IntervalEnabled = true,
            IntervalMinutes = 22,
            ScheduleEnabled = true,
            DailyTimes = new List<string> { "07:00" },
            WeeklyEnabled = true,
            WeeklyDay = DayOfWeek.Saturday,
            KillThresholdMB = 4096,
            ProcessWhitelist = new List<string> { "game" },
            SkipWhenFullscreen = false,
            HotkeyEnabled = true,
            HotkeyValue = 0x20000 | 0x10000 | 0x4D, // Keys.Control|Shift|M（测试项目无 WinForms）
            ShowNotification = false,
            CheckUpdateOnStartup = false,
            MinIntervalSeconds = 120,
        };

        target.CopyFrom(src);

        // 全部可移植字段逐一断言：任何漏拷字段在此立即暴露（漏拷=导入后点保存丢值）
        Assert.True(target.CleanWorkingSet);
        Assert.True(target.CleanSystemCache);
        Assert.False(target.SystemCacheGentle);
        Assert.True(target.KillHighUsageProcesses);
        Assert.False(target.KillActuallyTerminates);
        Assert.False(target.ThresholdEnabled);
        Assert.Equal(66, target.ThresholdPercent);
        Assert.True(target.IntervalEnabled);
        Assert.Equal(22, target.IntervalMinutes);
        Assert.True(target.ScheduleEnabled);
        Assert.Equal(new[] { "07:00" }, target.DailyTimes);
        Assert.True(target.WeeklyEnabled);
        Assert.Equal(DayOfWeek.Saturday, target.WeeklyDay);
        Assert.Equal(4096, target.KillThresholdMB);
        // 白名单缓存已失效，读到新值
        Assert.Contains("game", target.WhitelistSet);
        Assert.DoesNotContain("old", target.WhitelistSet);
        Assert.False(target.SkipWhenFullscreen);
        Assert.True(target.HotkeyEnabled);
        Assert.Equal(0x20000 | 0x10000 | 0x4D, target.HotkeyValue);
        Assert.False(target.ShowNotification);
        Assert.False(target.CheckUpdateOnStartup);
        Assert.Equal(120, target.MinIntervalSeconds);
        // 导入不覆盖 RunAtStartup（注册表驱动）
        target.RunAtStartup = true;
        var src2 = new AppConfig { RunAtStartup = false };
        target.CopyFrom(src2);
        Assert.True(target.RunAtStartup);
    }

    [Fact]
    public void CopyFrom_CopiesUntrustedSrc_ClampsIrrationalValues()
    {
        // CopyFrom 尾部 Sanitize 兜底：即使来源未钳制（越界/失控值），目标也不会被污染
        var target = new AppConfig();
        var src = new AppConfig
        {
            ThresholdPercent = 1,
            MinIntervalSeconds = 0,
            KillThresholdMB = 1,
            WeeklyDay = (DayOfWeek)99,
        };

        target.CopyFrom(src);

        Assert.Equal(50, target.ThresholdPercent);
        Assert.Equal(10, target.MinIntervalSeconds);
        Assert.Equal(256, target.KillThresholdMB);
        Assert.Equal(DayOfWeek.Sunday, target.WeeklyDay); // 越界枚举钳回 0
    }

    [Fact]
    public void TryParse_OutOfRangeWeeklyDay_IsClamped()
    {
        // 导入 WeeklyDay:99 的 JSON → Sanitize 应钳回合法范围，cmbWeekday.SelectedIndex 才不会越界
        const string json = """{ "WeeklyEnabled": true, "WeeklyDay": 99 }""";

        var cfg = AppConfig.TryParse(json);

        Assert.NotNull(cfg);
        Assert.Equal(DayOfWeek.Sunday, cfg!.WeeklyDay);
    }
}