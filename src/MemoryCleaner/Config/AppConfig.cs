using System.Text.Json;
using System.Text.Json.Serialization;

namespace MemoryCleaner.Config;

/// <summary>
/// 应用配置（全部可热重载）。
/// </summary>
public sealed class AppConfig
{
    /// <summary>
    /// 从 JSON 文本解析配置并钳制数值（供加载与「导入配置」共用）。
    /// 任何解析失败返回 null（fail-closed）；成功后已执行 Sanitize，可放心使用。
    /// 抽出为纯逻辑便于单元测试（合法/损坏/钳制边界）。
    /// </summary>
    public static AppConfig? TryParse(string json)
    {
        try
        {
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, new JsonSerializerOptions());
            if (cfg == null) return null;
            cfg.Sanitize();
            return cfg;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 把另一个配置实例的全部可移植字段拷贝到本实例（引用保持不变）。
    /// 供「导入配置」把导入值回填到当前对象——调用方（SettingsForm）持有 readonly 引用，
    /// 外部也已持有同一引用，换引用会破坏两侧一致性。
    /// RunAtStartup 除外：它由注册表驱动（chkStartup 独立），导入不覆盖。
    /// 拷贝完成后再次 Sanitize 兜底：即便 other 未经钳制（如未来其他调用方），
    /// 目标对象也绝不会被注入越界/失控值。
    /// </summary>
    public void CopyFrom(AppConfig other)
    {
        CleanWorkingSet = other.CleanWorkingSet;
        CleanSystemCache = other.CleanSystemCache;
        SystemCacheGentle = other.SystemCacheGentle;
        KillHighUsageProcesses = other.KillHighUsageProcesses;
        KillActuallyTerminates = other.KillActuallyTerminates;
        ThresholdEnabled = other.ThresholdEnabled;
        ThresholdPercent = other.ThresholdPercent;
        IntervalEnabled = other.IntervalEnabled;
        IntervalMinutes = other.IntervalMinutes;
        ScheduleEnabled = other.ScheduleEnabled;
        DailyTimes = new List<string>(other.DailyTimes);
        WeeklyEnabled = other.WeeklyEnabled;
        WeeklyDay = other.WeeklyDay;
        KillThresholdMB = other.KillThresholdMB;
        ProcessWhitelist = new List<string>(other.ProcessWhitelist); // setter 会重置 WhitelistSet 缓存
        SkipWhenFullscreen = other.SkipWhenFullscreen;
        HotkeyEnabled = other.HotkeyEnabled;
        HotkeyValue = other.HotkeyValue;
        ShowNotification = other.ShowNotification;
        CheckUpdateOnStartup = other.CheckUpdateOnStartup;
        MinIntervalSeconds = other.MinIntervalSeconds;

        Sanitize(); // 兜底：保证目标对象始终钳制在安全范围
    }

    /// <summary>
    /// 深拷贝一份独立配置（包含 RunAtStartup），供设置窗体编辑用：
    /// 用户修改或导入配置后点「取消」不会污染正在运行中的配置实例。
    /// </summary>
    public AppConfig Clone()
    {
        var copy = new AppConfig { RunAtStartup = RunAtStartup };
        copy.CopyFrom(this);
        return copy;
    }

    // ---------- 清理方式开关 ----------
    public bool CleanWorkingSet { get; set; } = true;
    public bool CleanSystemCache { get; set; } = false;       // 需管理员
    /// <summary>
    /// 系统缓存的温和模式：只清空低优先级待机页面，保留前台程序正在依赖的缓存。
    /// 默认开启——完整清空会让游戏等程序的页面被迫从磁盘重读，造成明显卡顿。
    /// </summary>
    public bool SystemCacheGentle { get; set; } = true;
    public bool KillHighUsageProcesses { get; set; } = false; // 默认关闭
    /// <summary>
    /// 真正结束超标进程，还是仅提示（列出来但不结束）。
    /// 默认 true=直接结束（与旧版行为一致）；改为 false 后 ProcessKiller 只统计并提示，
    /// 让用户先看清哪些进程会被波及，再决定要不要开启真杀。
    /// 仅在 KillHighUsageProcesses 为 true 时有意义。
    /// </summary>
    public bool KillActuallyTerminates { get; set; } = true;

    // ---------- 阈值触发 ----------
    // 默认关闭。实测（本机 31.8 GB，355 进程）：一次清理让可用内存 +819 MB，
    // 但这 819 MB 是从 Σ工作集 −2167 MB 里"搬"进 standby 的，物理内存没有多出来；
    // 代价是随后 30 秒软缺页 +60%（19.6k → 31.4k/s）。自动定时清理等于定期自造缺页，
    // 所以默认只保留手动"立即清理"。要恢复旧行为：设置里打开阈值触发，或 config.json 改 true。
    public bool ThresholdEnabled { get; set; } = false;
    public int ThresholdPercent { get; set; } = 80;           // 内存占用超过此百分比触发

    // ---------- 固定间隔触发 ----------
    public bool IntervalEnabled { get; set; } = false;
    public int IntervalMinutes { get; set; } = 30;

    // ---------- 每日/每周时间点触发 ----------
    public bool ScheduleEnabled { get; set; } = false;
    /// <summary>每天的时间点，HH:mm 列表。</summary>
    public List<string> DailyTimes { get; set; } = new() { "12:00" };
    /// <summary>每周触发：true=按 Weekday 触发（此时 DailyTimes 作为当天时间）。</summary>
    public bool WeeklyEnabled { get; set; } = false;
    public DayOfWeek WeeklyDay { get; set; } = DayOfWeek.Sunday;

    // ---------- 高占用进程清理参数 ----------
    // 结束进程不可撤销，默认值取得保守：只拦真正失控/泄漏的进程。
    // 游戏、创意软件、IDE 正常占用 2～6 GB，阈值过低会造成误杀。
    public int KillThresholdMB { get; set; } = 8192;          // 单进程工作集超过此值才处理
    public List<string> ProcessWhitelist
    {
        get => _processWhitelist;
        set
        {
            _processWhitelist = value ?? new List<string>();
            _whitelistCache = null; // 列表被替换则缓存失效
        }
    }

    private List<string> _processWhitelist = new();
    // 惰性缓存：WhitelistSet 在清理循环里逐进程高频查询，避免每次重建 HashSet
    private HashSet<string>? _whitelistCache;

    [JsonIgnore]
    public HashSet<string> WhitelistSet => _whitelistCache ??= new(_processWhitelist, StringComparer.OrdinalIgnoreCase);

    // ---------- 行为 ----------
    /// <summary>
    /// 检测到全屏程序（游戏 / 播放器 / 演示模式）时跳过自动清理。
    /// 清理会让进程页面重新缺页读回，在实时渲染时是可感知的卡顿。
    /// 只影响自动触发；手动点「立即清理」始终照常执行。
    /// </summary>
    public bool SkipWhenFullscreen { get; set; } = true;

    /// <summary>全局热键：按下即立即清理。默认关闭——不主动占用系统级快捷键。</summary>
    public bool HotkeyEnabled { get; set; } = false;
    /// <summary>
    /// 热键的 <c>System.Windows.Forms.Keys</c> 组合值（含修饰键位）。默认 Ctrl+Shift+M。
    /// 不用 Ctrl+Alt 系列：中文输入法普遍抢占该组合，实测 Ctrl+Alt+字母 基本都注册不上。
    /// </summary>
    public int HotkeyValue { get; set; } = (int)(Keys.Control | Keys.Shift | Keys.M);

    public bool RunAtStartup { get; set; } = false;
    public bool ShowNotification { get; set; } = true;
    public bool CheckUpdateOnStartup { get; set; } = true;   // 启动时检查更新
    public int MinIntervalSeconds { get; set; } = 60;         // 两次清理最小间隔（防重入/防过度）

    /// <summary>
    /// 钳制所有数值到安全范围，防止手动编辑 config.json 造成失控清理
    /// （如 ThresholdPercent=0 或 MinIntervalSeconds=0 导致每个 Tick 都全量清理）。
    /// </summary>
    public void Sanitize()
    {
        ThresholdPercent = Math.Clamp(ThresholdPercent, 50, 99);
        IntervalMinutes = Math.Clamp(IntervalMinutes, 1, 1440);
        KillThresholdMB = Math.Clamp(KillThresholdMB, 256, 32768);
        MinIntervalSeconds = Math.Clamp(MinIntervalSeconds, 10, 3600);

        // 过滤非法时间点
        DailyTimes = DailyTimes
            .Where(t => TimeSpan.TryParseExact(t, new[] { @"h\:mm", @"hh\:mm" }, null, out _))
            .DefaultIfEmpty("12:00")
            .ToList();

        // 白名单规范化：去空白、统一去掉尾部 .exe（兼容旧版从进程列表保存的带后缀条目）、忽略大小写去重
        ProcessWhitelist = _processWhitelist
            .Select(Core.ProcessFilter.NormalizeName)
            .Where(static n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // 每周触发日钳制：越界枚举值（手改 config / 导入外部配置可能写入 99 之类）回退到周日，
        // 否则 cmbWeekday.SelectedIndex = (int)WeeklyDay 会越界抛异常
        WeeklyDay = WeeklyDay is >= DayOfWeek.Sunday and <= DayOfWeek.Saturday
            ? WeeklyDay
            : DayOfWeek.Sunday;

        // 热键钳制：手改 config.json 可能注入 Win 键位（0x5B/0x5C）、纯修饰键（无实际键位）
        // 或空组合。Win 键位会注册出抢占系统快捷键的全局热键，其余两种注册无效。
        // 三者都直接禁用热键。非法键位清单见 HotkeyRules（与 HotkeyWindow 共用，防漂移）。
        var k = (Keys)HotkeyValue;
        var keyCode = k & Keys.KeyCode;
        if (keyCode == 0 || (k & Keys.Modifiers) == Keys.None || HotkeyRules.InvalidKeyCodes.Contains(keyCode))
        {
            HotkeyValue = 0;
            HotkeyEnabled = false;
        }
    }
}