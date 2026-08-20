namespace MemoryCleaner.UI;

/// <summary>
/// 展示辅助：字节数格式化。HistoryForm / UpdateDownloadForm / TrayAppContext
/// 各自维护过一份相同实现，收敛为单点，单位换算规则改动一处生效。
/// </summary>
internal static class Format
{
    public static string Bytes(long b) => b switch
    {
        >= 1L << 30 => $"{b / (double)(1L << 30):F2} GB",
        >= 1L << 20 => $"{b / (double)(1L << 20):F1} MB",
        >= 1L << 10 => $"{b / (double)(1L << 10):F0} KB",
        _ => $"{b} B",
    };
}