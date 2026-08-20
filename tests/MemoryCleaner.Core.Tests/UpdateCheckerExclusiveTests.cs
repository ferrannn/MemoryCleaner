using MemoryCleaner.Core;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// UpdateChecker.OpenNewExclusive 的落盘安全语义测试：
/// 更新下载文件必须先清掉已存在目标（含符号链接本体）、再独占重建，
/// 绝不跟随链接覆盖任意文件。此测试验证核心机制（删除+CreateNew 独占）；
/// 符号链接跟随本身的自动化需要创建链接权限，依赖实现审查。
/// </summary>
public class UpdateCheckerExclusiveTests
{
    [Fact]
    public void OpenNewExclusive_NewPath_CreatesWritableFile()
    {
        string dir = CreateTempDir();
        string path = Path.Combine(dir, "x.new");
        try
        {
            using (var fs = UpdateChecker.OpenNewExclusive(path))
            {
                fs.Write(new byte[] { 1, 2, 3 });
            }
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void OpenNewExclusive_ExistingStaleFile_IsReplacedNotAppended()
    {
        // 上次下载失败的残留 .new：应被删除重建（旧内容清空），而不是追加/跟随
        string dir = CreateTempDir();
        string path = Path.Combine(dir, "stale.new");
        try
        {
            File.WriteAllText(path, "STALE-残留内容-会被覆盖");
            using (var fs = UpdateChecker.OpenNewExclusive(path))
            {
                fs.Write(new byte[] { 9, 9, 9 });
            }
            byte[] bytes = File.ReadAllBytes(path);
            Assert.Equal(3, bytes.Length); // 旧内容被清空，只有新写入的 3 字节
            Assert.Equal(new byte[] { 9, 9, 9 }, bytes);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mc-excl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}