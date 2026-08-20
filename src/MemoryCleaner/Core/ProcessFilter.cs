namespace MemoryCleaner.Core;

/// <summary>
/// 进程处理决策的纯逻辑（无 I/O、无系统调用），便于单元测试。
/// WorkingSetCleaner 与 ProcessKiller 共用同一套判定，避免各自硬编码漂移。
///
/// 注意：ProcessKiller.GetTopProcesses 的「标注」逻辑（isProtected/isWhitelisted
/// 用于界面打标，不决定跳过与否）不入本类——本类只放「跳过/处理」决策，
/// 标注是展示层语义，拆开反而更清晰。
/// </summary>
internal static class ProcessFilter
{
    /// <summary>命中保护名单（系统关键进程）或操作者白名单的进程一律跳过（既不清理工作集也不结束）。</summary>
    public static bool IsSkipped(string name, IReadOnlySet<string> neverKill, IReadOnlySet<string>? whitelist)
        => neverKill.Contains(name) || (whitelist != null && whitelist.Contains(name));

    /// <summary>工作集是否达到处理阈值（字节比较；工作集读失败传负值，必然 false）。</summary>
    public static bool ExceedsThreshold(long workingSetBytes, long thresholdBytes)
        => workingSetBytes >= thresholdBytes;
}