using MemoryCleaner.Config;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// ConfigFile.WriteAtomic 原子替换测试：
/// 新路径创建、既有文件覆盖为"整体替换"（非追加/拼接）、不留下 .tmp 残留。
/// 符号链接跟随本身的自动化需要创建链接权限，依赖实现审查（Move overwrite 在
/// Win32 下替换目标本体而非跟随）。
/// </summary>
public class ConfigFileTests
{
    [Fact]
    public void WriteAtomic_NewPath_CreatesFile()
    {
        string dir = CreateTempDir();
        string path = Path.Combine(dir, "config.json");
        try
        {
            ConfigFile.WriteAtomic(path, "{\"a\":1}");

            Assert.True(File.Exists(path));
            Assert.Equal("{\"a\":1}", File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CleanRecord_LegacyJsonWithoutHonestMetrics_DeserializesWithZeroDefaults()
    {
        const string legacyJson = """
            [{"Time":"2026-11-12T12:00:00","Trigger":"手动","BytesFreed":1048576,"ProcessesTouched":12}]
            """;

        var records = System.Text.Json.JsonSerializer.Deserialize<List<Core.CleanRecord>>(legacyJson);

        Assert.NotNull(records);
        Assert.Single(records!);
        Assert.Equal(1048576, records[0].BytesFreed);
        Assert.Equal(0, records[0].WorkingSetDrop);
        Assert.Equal(0, records[0].StandbyGrowth);
    }

    [Fact]
    public void WriteAtomic_ExistingFile_IsFullyReplaced()
    {
        string dir = CreateTempDir();
        string path = Path.Combine(dir, "config.json");
        try
        {
            File.WriteAllText(path, "OLD-content-tailed");
            ConfigFile.WriteAtomic(path, "NEW");

            // 整体替换而非追加：旧尾巴不该混进来
            Assert.Equal("NEW", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mc-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}