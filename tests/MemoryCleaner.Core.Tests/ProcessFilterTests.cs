using MemoryCleaner.Core;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// ProcessFilter 纯函数测试：保护名单/白名单/阈值判定边界。
/// 这套逻辑此前内联在 WorkingSetCleaner/ProcessKiller 的大循环里、零测试覆盖；
/// 抽成纯函数后把关键边界钉住（大小写不敏感、白名单保护、阈值含界）。
/// </summary>
public class ProcessFilterTests
{
    private static readonly HashSet<string> NeverKill = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "csrss", "explorer",
    };

    private static readonly HashSet<string> Whitelist = new(StringComparer.OrdinalIgnoreCase)
    {
        "game", "编辑器",
    };

    [Fact]
    public void IsSkipped_ProtectionMatch_ReturnsTrue()
    {
        Assert.True(ProcessFilter.IsSkipped("explorer", NeverKill, Whitelist));
        Assert.True(ProcessFilter.IsSkipped("CSRSS", NeverKill, Whitelist)); // 大小写不敏感
        Assert.True(ProcessFilter.IsSkipped("explorer.exe", NeverKill, Whitelist)); // 带 .exe 后缀同样命中保护
        Assert.True(ProcessFilter.IsSkipped("CSRSS.EXE", NeverKill, Whitelist));
    }

    [Fact]
    public void IsSkipped_WhitelistMatch_ReturnsTrue()
    {
        Assert.True(ProcessFilter.IsSkipped("game", NeverKill, Whitelist));
        Assert.True(ProcessFilter.IsSkipped("game.exe", NeverKill, Whitelist));
        Assert.True(ProcessFilter.IsSkipped("编辑 器".Replace(" ", ""), NeverKill, Whitelist)); // 中文进程名
    }

    [Theory]
    [InlineData("explorer.exe", "explorer")]
    [InlineData(" CHROME.EXE ", "CHROME")]
    [InlineData("Memory Compression", "Memory Compression")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void NormalizeName_StripsExeAndWhitespace(string input, string expected)
    {
        Assert.Equal(expected, ProcessFilter.NormalizeName(input));
    }

    [Fact]
    public void IsSkipped_NormalProcess_ReturnsFalse()
    {
        Assert.False(ProcessFilter.IsSkipped("notepad", NeverKill, Whitelist));
        Assert.False(ProcessFilter.IsSkipped("", NeverKill, Whitelist));
    }

    [Fact]
    public void IsSkipped_NullWhitelist_OnlyProtectionApplies()
    {
        // 白名单为 null（理论上不会发生，接口允许）时保护名单照常生效
        Assert.True(ProcessFilter.IsSkipped("system", NeverKill, null));
        Assert.False(ProcessFilter.IsSkipped("notepad", NeverKill, null));
    }

    [Theory]
    [InlineData(800, 800, true)]    // 等于阈值 → 处理
    [InlineData(801, 800, true)]    // 超过 → 处理
    [InlineData(799, 800, false)]   // 低于 → 不动
    [InlineData(-1, 800, false)]    // 工作集读失败（负值）→ 绝不动
    [InlineData(0, 1, false)]
    public void ExceedsThreshold_Boundaries(long ws, long threshold, bool expected)
    {
        Assert.Equal(expected, ProcessFilter.ExceedsThreshold(ws, threshold));
    }
}