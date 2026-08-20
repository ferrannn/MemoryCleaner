namespace MemoryCleaner.Config;

/// <summary>
/// 全局热键的合法性规则（单点维护，供配置钳制与注册校验共用）。
///
/// 同一组非法键位此前在 AppConfig.Sanitize 与 HotkeyWindow.Apply 各写一份，
/// 存在"一边改了另一边漏改"的漂移风险。抽出为共享集合：Win 键（0x5B/0x5C）
/// 作为普通键注册会抢占系统级快捷键，纯修饰键（Shift/Ctrl/Alt 单键）注册无效，
/// 一律视为非法。
/// </summary>
internal static class HotkeyRules
{
    /// <summary>禁止作为热键"普通键位"使用的键码（本身只是修饰键或系统保留键）。</summary>
    public static readonly HashSet<Keys> InvalidKeyCodes = new()
    {
        Keys.LWin,
        Keys.RWin,
        Keys.ShiftKey,
        Keys.ControlKey,
        Keys.Menu,
    };
}