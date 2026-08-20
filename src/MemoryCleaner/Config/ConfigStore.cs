using System.Text.Json;

namespace MemoryCleaner.Config;

/// <summary>
/// 配置读写。位置由 <see cref="AppPaths"/> 决定：默认 %AppData%\MemoryCleaner，
/// 便携模式下为 exe 同目录。
/// </summary>
internal static class ConfigStore
{
    private static readonly string Dir = AppPaths.DataDir;
    private static readonly string Path_ = AppPaths.Combine("config.json");

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(Path_))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Path_), Opts);
                if (cfg != null)
                {
                    cfg.Sanitize(); // 钳制手改配置中的非法值
                    return cfg;
                }
            }
        }
        catch
        {
            // 配置损坏时回退默认
        }
        return new AppConfig();
    }

    public static void Save(AppConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            // 原子替换 + 防符号链接：写临时文件再 Move 覆盖目标本体（见 ConfigFile）
            ConfigFile.WriteAtomic(Path_, JsonSerializer.Serialize(cfg, Opts));
        }
        catch
        {
            // 写失败不致命
        }
    }
}
