namespace MemoryCleaner.UI;

/// <summary>
/// 全局 UI 主题：统一配色与字体，与应用图标（蓝紫渐变内存条）风格一致。
/// 所有窗体引用这里，避免各写各的颜色导致界面不统一。
/// </summary>
internal static class UiTheme
{
    // ---------- 品牌色（与 app.ico 渐变同系：深蓝 #2646BE → 靛紫 #782DBE） ----------
    /// <summary>主强调色（按钮/标题/链接）。</summary>
    public static readonly Color Accent = Color.FromArgb(58, 92, 205);

    /// <summary>品牌渐变顶部（品牌条起点）。</summary>
    public static readonly Color BrandTop = Color.FromArgb(46, 78, 185);

    /// <summary>品牌渐变底部（品牌条终点）。</summary>
    public static readonly Color BrandBottom = Color.FromArgb(118, 48, 190);

    // ---------- 页面/卡片 ----------
    /// <summary>页面底色（浅灰）。</summary>
    public static readonly Color PageBg = Color.FromArgb(243, 245, 249);

    /// <summary>卡片/面板底色（白）。</summary>
    public static readonly Color CardBg = Color.White;

    /// <summary>次要面板底色（浅灰蓝）。</summary>
    public static readonly Color PanelBg = Color.FromArgb(235, 239, 245);

    /// <summary>卡片边框（极浅）。</summary>
    public static readonly Color CardBorder = Color.FromArgb(226, 230, 237);

    // ---------- 文本 ----------
    /// <summary>主文本。</summary>
    public static readonly Color TextMain = Color.FromArgb(32, 36, 42);

    /// <summary>次要说明文本。</summary>
    public static readonly Color TextSub = Color.FromArgb(120, 128, 138);

    /// <summary>标题栏文字（深色背景上）。</summary>
    public static readonly Color TextOnBrand = Color.White;

    // ---------- 按钮 ----------
    /// <summary>主按钮底色。</summary>
    public static readonly Color BtnPrimaryBg = Color.FromArgb(58, 92, 205);

    /// <summary>次按钮底色（浅灰）。</summary>
    public static readonly Color BtnSecondaryBg = Color.FromArgb(233, 236, 240);

    /// <summary>次按钮文字。</summary>
    public static readonly Color BtnSecondaryFg = Color.FromArgb(70, 76, 84);

    /// <summary>浅色链接按钮底色（如"查看进程"）。</summary>
    public static readonly Color BtnSoftBg = Color.FromArgb(233, 241, 253);

    // ---------- 字体 ----------
    /// <summary>正文。</summary>
    public static readonly Font FontBody = new("Microsoft YaHei UI", 9f);

    /// <summary>说明文字。</summary>
    public static readonly Font FontSub = new("Microsoft YaHei UI", 8f);

    /// <summary>卡片标题（加粗）。</summary>
    public static readonly Font FontCardHead = new("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

    /// <summary>品牌条大标题。</summary>
    public static readonly Font FontBrandTitle = new("Microsoft YaHei UI", 11f, FontStyle.Bold);

    /// <summary>品牌条副标题。</summary>
    public static readonly Font FontBrandSub = new("Microsoft YaHei UI", 8f);
}