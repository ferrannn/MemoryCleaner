using MemoryCleaner.Config;

namespace MemoryCleaner.Core;

/// <summary>
/// 运行日志：记录正常事件（清理触发、跳过原因、更新检查结果等），
/// 用于事后排查"为什么没触发/为什么触发了/触发了多少"。
/// 文件 run.log 存在数据目录，超 1MB 滚动为 .old。
/// 写失败不致命，静默吞掉。
/// </summary>
internal static class RunLog
{
    private static readonly object Lock = new();
    private const long MaxSize = 1 * 1024 * 1024;

    public static void Write(string message)
    {
        try
        {
            var dir = AppPaths.DataDir;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "run.log");

            lock (Lock)
            {
                // 超 1MB 滚动
                if (File.Exists(path) && new FileInfo(path).Length > MaxSize)
                {
                    var bak = path + ".old";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(path, bak);
                }
                File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
            }
        }
        catch
        {
            // 日志写失败不致命
        }
    }
}