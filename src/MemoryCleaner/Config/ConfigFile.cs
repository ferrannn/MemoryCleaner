namespace MemoryCleaner.Config;

/// <summary>
/// 配置文件的原子写入：先写同目录临时文件，再 File.Move 覆盖目标。
///
/// 安全性：File.Move(source, dest, overwrite:true) 在 Win32 下用
/// MoveFileEx(MOVEFILE_REPLACE_EXISTING) 实现——目标是符号链接时**替换链接本体**、
/// 不会跟随链接写入其指向的文件。因此即使可写目录里被预置了指向任意文件的
/// config.json 符号链接，本程序写配置也只会影响 config.json 这个位置本身，
/// 杜绝"写配置→覆盖任意文件"。
///
/// 健壮性：先写临时文件再挪动，写配置写到一半崩溃也不会留下半截目标文件
/// （要么旧配置完好，要么新配置完整）。
/// </summary>
internal static class ConfigFile
{
    public static void WriteAtomic(string path, string content)
    {
        // 使用独立随机临时名，避免后台定时器 Flush 与退出 Dispose 并发写盘时撞同一个 .tmp 文件
        string tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }
}