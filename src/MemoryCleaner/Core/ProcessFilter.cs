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
    /// <summary>
    /// 统一进程名格式：去首尾空白并去掉尾部 ".exe"（忽略大小写）。
    /// NtQuerySystemInformation 返回的 ImageName 带 ".exe"（如 explorer.exe），
    /// 而 ProcessProtection、Process.ProcessName 与设置页白名单约定均不含 ".exe"；
    /// 统一在此规范化，避免保护名单与白名单失效。
    /// </summary>
    public static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }

    /// <summary>命中保护名单（系统关键进程）或操作者白名单的进程一律跳过（既不清理工作集也不结束）。</summary>
    public static bool IsSkipped(string name, IReadOnlySet<string> neverKill, IReadOnlySet<string>? whitelist)
    {
        string normalized = NormalizeName(name);
        if (neverKill.Contains(normalized)) return true;
        if (whitelist == null) return false;
        return whitelist.Contains(normalized) || whitelist.Contains(name);
    }

    /// <summary>工作集是否达到处理阈值（字节比较；工作集读失败传负值，必然 false）。</summary>
    public static bool ExceedsThreshold(long workingSetBytes, long thresholdBytes)
        => workingSetBytes >= thresholdBytes;
}