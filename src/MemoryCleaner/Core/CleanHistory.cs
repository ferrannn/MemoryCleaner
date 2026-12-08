using System.Text.Json;

namespace MemoryCleaner.Core;

/// <summary>
/// 单次清理的历史记录。
/// 新增 WorkingSetDrop / StandbyGrowth 与诚实气泡口径对齐，带默认值以无缝兼容旧 history.json。
/// </summary>
public sealed record CleanRecord(
    DateTime Time,
    string Trigger,
    long BytesFreed,
    int ProcessesTouched,
    long WorkingSetDrop = 0,
    long StandbyGrowth = 0);

/// <summary>
/// 清理历史：环形缓冲保存在内存，附带落盘到数据目录下的 history.json
/// （位置见 <see cref="Config.AppPaths"/>，便携模式下在 exe 旁边），
/// 上限 MaxEntries 条，超出丢最旧。读写均容错（损坏即重置）。
///
/// 写盘策略：延迟批量——Add/Clear 仅改内存并标记 dirty，5 秒内无新改动才落盘一次，
/// 避免高频自动清理时每次都全量写文件；程序退出前调用 <see cref="Flush"/> 兜底。
/// </summary>
public sealed class CleanHistory : IDisposable
{
    private const int MaxEntries = 200;
    private const int FlushDelayMs = 5000;
    private static readonly string Path_ = Config.AppPaths.Combine("history.json");
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    private readonly List<CleanRecord> _records = new();
    private readonly object _lock = new();
    private readonly System.Threading.Timer _flushTimer;
    private volatile bool _dirty;

    public CleanHistory()
    {
        // 一次性定时器：Add/Clear 时重新武装
        _flushTimer = new System.Threading.Timer(_ => Flush(), null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
    }

    public static CleanHistory Load()
    {
        var h = new CleanHistory();
        try
        {
            if (File.Exists(Path_))
            {
                var list = JsonSerializer.Deserialize<List<CleanRecord>>(File.ReadAllText(Path_), Opts);
                if (list != null) h._records.AddRange(list.TakeLast(MaxEntries));
            }
        }
        catch { /* 损坏则从空开始 */ }
        return h;
    }

    public void Add(CleanRecord r)
    {
        lock (_lock)
        {
            _records.Add(r);
            if (_records.Count > MaxEntries)
                _records.RemoveRange(0, _records.Count - MaxEntries);
        }
        MarkDirty();
    }

    /// <summary>返回最新在前的只读快照。</summary>
    public IReadOnlyList<CleanRecord> Snapshot()
    {
        lock (_lock)
        {
            var copy = _records.ToList();
            copy.Reverse();
            return copy;
        }
    }

    public void Clear()
    {
        lock (_lock) _records.Clear();
        MarkDirty();
    }

    /// <summary>累计可用内存增量（字节）。</summary>
    public long TotalFreed()
    {
        lock (_lock) return _records.Sum(r => r.BytesFreed);
    }

    /// <summary>累计工作集降幅（字节）。</summary>
    public long TotalWorkingSetDrop()
    {
        lock (_lock) return _records.Sum(r => r.WorkingSetDrop);
    }

    private void MarkDirty()
    {
        // 置位与 Flush 的清位同持 _lock，保证"读-改-写"原子，杜绝丢写窗口
        lock (_lock) _dirty = true;
        try { _flushTimer.Change(FlushDelayMs, System.Threading.Timeout.Infinite); } catch { }
    }

    /// <summary>
    /// 有未落盘改动时立即写盘（程序退出前调用；无改动则空操作）。
    /// check-and-clear 与 Add/Clear 的标记同持 _lock，消除"Flush 清零 dirty 丢记录"竞态：
    /// 并发到达的 Add 要么被本次快照写入、要么保留 dirty 由下次 Flush 兜底，绝不小概率丢失。
    /// </summary>
    public void Flush()
    {
        List<CleanRecord> copy;
        lock (_lock)
        {
            if (!_dirty) return;
            _dirty = false;   // 在锁内清零：并发 Add 会重新置 true（不会被误清）
            copy = _records.ToList();
        }
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path_)!);
            // 原子写（临时文件 + Move 替换），与配置写入同策略：写半途崩溃不损坏原文件
            Config.ConfigFile.WriteAtomic(Path_, JsonSerializer.Serialize(copy, Opts));
        }
        catch
        {
            // 写失败：置回 dirty，等待下次 Flush 重试，绝不静默丢这批记录
            lock (_lock) _dirty = true;
        }
    }

    public void Dispose()
    {
        Flush(); // 退出前兜底落盘
        try { _flushTimer.Dispose(); } catch { }
    }
}
