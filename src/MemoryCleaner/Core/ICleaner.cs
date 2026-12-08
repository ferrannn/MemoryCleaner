using MemoryCleaner.Config;

namespace MemoryCleaner.Core;

/// <summary>
/// 一次清理的执行上下文：统一各清理器需要的参数。
/// 新增清理方式时扩展此 record（带默认值），旧调用点不受影响。
/// </summary>
public sealed record CleanContext(
    IReadOnlySet<string> Whitelist,      // 白名单：既不清理工作集也不结束的进程
    bool SystemCacheGentle,              // 系统缓存温和模式（仅 SystemCacheCleaner 使用）
    long KillThresholdBytes,             // 单进程工作集阈值（仅 ProcessKiller 使用）
    bool KillProcesses,                  // true=真正结束 / false=仅提示（仅 ProcessKiller 使用）
    IReadOnlyList<ProcessInfo>? ProcessesSnapshot = null, // 复用本轮已枚举的进程快照，避免重复系统调用
    int ForegroundPid = 0);              // 当前前台活动窗口进程 PID（清理工作集时跳过，减少即时卡顿）

/// <summary>
/// 清理器统一接口。调度器只遍历注册的清理器，不再 if-else 硬编码。
/// 新增清理方式（如清剪贴板/回收站）= 新建一个类实现此接口 + AppConfig 加开关，
/// CleanScheduler 一行不改。
/// </summary>
public interface ICleaner
{
    /// <summary>清理方式名称（用于日志/历史）。</summary>
    string Name { get; }

    /// <summary>当前配置下是否启用（开关知识跟着清理器走）。</summary>
    bool IsEnabled(AppConfig cfg);

    /// <summary>当前环境是否支持（如系统缓存需管理员）。</summary>
    bool IsSupported { get; }

    /// <summary>执行清理，返回触及进程数与备注。</summary>
    CleanResult Clean(CleanContext ctx);
}