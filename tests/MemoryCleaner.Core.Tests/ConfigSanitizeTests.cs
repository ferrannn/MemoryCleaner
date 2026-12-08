using MemoryCleaner.Config;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// AppConfig 数值/热键钳制测试：手改 config.json 可能注入非法值，Sanitize
/// 必须把它们钳回安全范围，尤其是热键（注入 Win 键位会注册抢占系统快捷键的
/// 全局热键）和纯修饰键组合（注册无效）。
///
/// 说明：测试项目不引用 WinForms，Keys 枚举不可用，这里用与 WinForms 一致的值：
///   Keys.Control=0x20000  Shift=0x10000  KeyCode 掩码=0xFFFF
///   LWin(0x5B)  RWin(0x5C)  ShiftKey(0x10)  ControlKey(0x11)  Menu(0x12)  M(0x4D)
/// </summary>
public class ConfigSanitizeTests
{
    private const int KeyControl = 0x20000;
    private const int KeyShift = 0x10000;
    private const int KeyLWin = 0x5B;
    private const int KeyM = 0x4D;

    [Fact]
    public void Sanitize_InvalidHotkeyWithWinKey_DisablesHotkey()
    {
        // Ctrl + Win(0x5B) —— 手改 config 的可能性之一
        var cfg = new AppConfig
        {
            HotkeyEnabled = true,
            HotkeyValue = KeyControl | KeyLWin,
        };

        cfg.Sanitize();

        Assert.False(cfg.HotkeyEnabled);
        Assert.Equal(0, cfg.HotkeyValue);
    }

    [Fact]
    public void Sanitize_BareModifierOnly_DisablesHotkey()
    {
        // 只有 Ctrl 修饰位、没有实际键位 —— 注册无效
        var cfg = new AppConfig
        {
            HotkeyEnabled = true,
            HotkeyValue = KeyControl,
        };

        cfg.Sanitize();

        Assert.False(cfg.HotkeyEnabled);
        Assert.Equal(0, cfg.HotkeyValue);
    }

    [Fact]
    public void Sanitize_ValidHotkey_IsPreserved()
    {
        // 默认 Ctrl+Shift+M 是合法组合，不应被误伤
        var cfg = new AppConfig
        {
            HotkeyEnabled = true,
            HotkeyValue = KeyControl | KeyShift | KeyM,
        };

        cfg.Sanitize();

        Assert.True(cfg.HotkeyEnabled);
        Assert.Equal(KeyControl | KeyShift | KeyM, cfg.HotkeyValue);
    }

    [Fact]
    public void Sanitize_NumericFields_AreClamped()
    {
        // 手改 config 把 ThresholdPercent 写成 1、MinIntervalSeconds 写成 0
        // 会让触发器每个 Tick 都全量清理，必须钳制到安全下限
        var cfg = new AppConfig
        {
            ThresholdPercent = 1,
            MinIntervalSeconds = 0,
            KillThresholdMB = 1,
        };

        cfg.Sanitize();

        Assert.Equal(50, cfg.ThresholdPercent);
        Assert.Equal(10, cfg.MinIntervalSeconds);
        Assert.Equal(256, cfg.KillThresholdMB);
    }

    [Fact]
    public void Sanitize_Whitelist_StripsExeAndDeduplicates()
    {
        var cfg = new AppConfig
        {
            ProcessWhitelist = new List<string> { "chrome.exe", "CHROME", " code.EXE ", "", "  " },
        };

        cfg.Sanitize();

        Assert.Equal(2, cfg.ProcessWhitelist.Count);
        Assert.Contains("chrome", cfg.WhitelistSet);
        Assert.Contains("code", cfg.WhitelistSet);
        Assert.DoesNotContain("chrome.exe", cfg.ProcessWhitelist);
    }

    [Fact]
    public void Clone_ProducesIndependentDeepCopy()
    {
        var original = new AppConfig
        {
            ThresholdPercent = 85,
            RunAtStartup = true,
            ProcessWhitelist = new List<string> { "game" },
            DailyTimes = new List<string> { "12:00" },
        };

        var copy = original.Clone();
        copy.ThresholdPercent = 60;
        copy.RunAtStartup = false;
        copy.ProcessWhitelist.Add("editor");
        copy.DailyTimes.Add("20:00");

        Assert.Equal(85, original.ThresholdPercent);
        Assert.True(original.RunAtStartup);
        Assert.Single(original.ProcessWhitelist);
        Assert.Single(original.DailyTimes);
    }
}