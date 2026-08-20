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
            Assert.False(File.Exists(path + ".tmp"), "临时文件不应残留");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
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