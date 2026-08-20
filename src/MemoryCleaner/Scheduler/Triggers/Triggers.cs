using MemoryCleaner.Config;

namespace MemoryCleaner.Scheduler.Triggers;

/// <summary>固定间隔触发。</summary>
internal sealed class IntervalTrigger : ICleanTrigger
{
    public string Name => "固定间隔";
    private DateTime _lastFire = DateTime.MinValue;

    public bool ShouldFire(DateTime now, AppConfig cfg, MemorySnapshotProvider snapshot)
    {
        if (!cfg.IntervalEnabled) return false;
        if (_lastFire == DateTime.MinValue)
        {
            _lastFire = now; // 首次只登记，避免启动即触发
            return false;
        }
        if ((now - _lastFire).TotalMinutes >= cfg.IntervalMinutes)
        {
            _lastFire = now;
            return true;
        }
        return false;
    }

    public void Reset() => _lastFire = DateTime.MinValue;
}

/// <summary>内存占用阈值触发。</summary>
internal sealed class ThresholdTrigger : ICleanTrigger
{
    public string Name => "阈值触发";

    /// <summary>
    /// 迟滞区间：触发后内存必须回落到 (阈值 - 此值) 以下才重新武装。
    /// 否则内存持续高位时（如缓存堆积、后台任务）会每 MinInterval 就无脑重清一次，
    /// 白白损耗磁盘与电量。留出 5% 的回落余量，让"清完回落"和"真的又涨了"区分开。
    /// </summary>
    private const int HysteresisPercent = 5;

    /// <summary>是否允许触发；触发后置 false，回落足够后置回 true。</summary>
    private bool _armed = true;

    public bool ShouldFire(DateTime now, AppConfig cfg, MemorySnapshotProvider snapshot)
    {
        if (!cfg.ThresholdEnabled) return false;
        uint load = snapshot.Get().LoadPercent;

        if (!_armed)
        {
            // 未武装：只有内存明显回落（低于阈值-迟滞）才重新武装，期间不再触发
            // 重武装线下界钳到 0：即便阈值手改成 <5 也不会出现负比较，逻辑自包含
            int rearmLine = Math.Max(0, cfg.ThresholdPercent - HysteresisPercent);
            if (load <= rearmLine)
                _armed = true;
            return false;
        }

        if (load >= cfg.ThresholdPercent)
        {
            _armed = false; // 已触发，等待回落
            return true;
        }
        return false;
    }

    public void Reset() => _armed = true;
}

/// <summary>每日/每周时间点触发。</summary>
internal sealed class CronTimeTrigger : ICleanTrigger
{
    public string Name => "定时点";

    // 手改 config.json 可能写成 8:00，UI 保存的则是 08:00，两种都要认
    private static readonly string[] TimeFormats = { @"h\:mm", @"hh\:mm" };

    /// <summary>上次触发时刻；MinValue 表示尚未建立基线。</summary>
    private DateTime _lastFire = DateTime.MinValue;

    public bool ShouldFire(DateTime now, AppConfig cfg, MemorySnapshotProvider snapshot)
    {
        if (!cfg.ScheduleEnabled) return false;

        if (_lastFire == DateTime.MinValue)
        {
            // 首次求值只登记基线，避免把启动前就已过去的时间点补触发一次
            _lastFire = now;
            return false;
        }

        // 每周模式：只在指定星期几触发
        if (cfg.WeeklyEnabled && now.DayOfWeek != cfg.WeeklyDay) return false;

        foreach (var text in cfg.DailyTimes)
        {
            if (!TimeSpan.TryParseExact(text.Trim(), TimeFormats, null, out var t)) continue;

            // 判定「今天这个时间点是否已过、且晚于上次触发」，而非精确匹配到分钟。
            // 精确匹配一旦错过那一分钟就整天丢失，而错过是常态：系统休眠唤醒、
            // CPU 繁忙导致 Tick 抖动、全屏程序运行期间跳过，都会错过。
            var todayAt = now.Date + t;
            if (todayAt <= now && todayAt > _lastFire)
            {
                _lastFire = now;
                return true;
            }
        }
        return false;
    }

    public void Reset() => _lastFire = DateTime.MinValue;
}
