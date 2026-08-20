namespace MemoryCleaner.Core;

/// <summary>
/// 系统关键进程保护名单——全程序唯一来源（单点维护）。
///
/// 此前 WorkingSetCleaner / ProcessKiller / ProcessListForm 各持一份字面量副本，
/// 已发生漂移（如 SystemSettings 只在 WorkingSetCleaner 出现），会导致同一进程在
/// 「清工作集」被保护、在「高占用列表」标为可结束、甚至真杀模式下可能被结束。
///
/// 收敛为单一静态只读集合后，三处一律引用此处；改动只改这一个文件。
/// 语义：这些进程既不清理工作集、也不被结束、也不显示为"可清理"。
/// </summary>
internal static class ProcessProtection
{
    public static readonly IReadOnlySet<string> CriticalProcesses = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase)
    {
        // 系统/内核特殊进程
        "System", "Idle", "Registry", "Memory Compression", "Secure System",
        // 关键系统进程
        "csrss", "smss", "wininit", "winlogon", "lsass", "lsaiso", "services",
        "svchost", "dwm", "explorer", "SystemSettings",
        // 程序自身
        "MemoryCleaner",
    };
}