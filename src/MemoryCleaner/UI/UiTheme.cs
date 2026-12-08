namespace MemoryCleaner.UI;

/// <summary>
/// 全局 UI 主题：统一配色与字体。所有窗体引用这里，避免各写各的颜色导致界面不统一。
///
/// 品牌色为五阶蓝层次（深→浅），全界面按层次取用：
///   #2A52BE —— 主强调（深）：强调文字、链接、品牌渐变顶部、主按钮
///   #5887F7 —— 主按钮 / 渐变底部
///   #78AAFF —— 次级强调：次级按钮、选中态、高亮
///   #9ACFFF —— 边框 / 表头 / 信息分隔
///   #BEF5FF —— 页面底色 / 浅面板
/// 用途越重要越用深色，层次一目了然。
/// </summary>
internal static class UiTheme
{
    // ---------- 品牌五阶（深→浅） ----------
    /// <summary>主强调（深）——强调文字/链接/品牌条顶部。</summary>
    public static readonly Color BrandDeep = Color.FromArgb(0x2A, 0x52, 0xBE);
    /// <summary>主按钮/渐变底部。</summary>
    public static readonly Color BrandMid = Color.FromArgb(0x58, 0x87, 0xF7);
    /// <summary>次级强调/选中态。</summary>
    public static readonly Color BrandBright = Color.FromArgb(0x78, 0xAA, 0xFF);
    /// <summary>边框/表头/信息。</summary>
    public static readonly Color BrandSoft = Color.FromArgb(0x9A, 0xCF, 0xFF);
    /// <summary>页面底色/浅面板。</summary>
    public static readonly Color BrandBg = Color.FromArgb(0xBE, 0xF5, 0xFF);

    // ---------- 兼容旧引用名（值映射到五阶层次） ----------
    /// <summary>主强调色（按钮/标题/链接）—— 深蓝。</summary>
    public static readonly Color Accent = BrandDeep;

    /// <summary>品牌渐变顶部（品牌条起点）。</summary>
    public static readonly Color BrandTop = BrandDeep;

    /// <summary>品牌渐变底部（品牌条终点）。</summary>
    public static readonly Color BrandBottom = BrandMid;

    // ---------- 页面/卡片 ----------
    /// <summary>页面底色（浅青蓝）。</summary>
    public static readonly Color PageBg = BrandBg;

    /// <summary>卡片/面板底色（白）。</summary>
    public static readonly Color CardBg = Color.White;

    // ---------- 文本 ----------
    /// <summary>主文本（深蓝黑）。</summary>
    public static readonly Color TextMain = Color.FromArgb(0x1A, 0x2B, 0x4A);

    /// <summary>次要说明文本。</summary>
    public static readonly Color TextSub = Color.FromArgb(0x5A, 0x6B, 0x8A);

    /// <summary>标题栏文字（深色背景上）。</summary>
    public static readonly Color TextOnBrand = Color.White;

    // ---------- 按钮 ----------
    /// <summary>浅色链接按钮底色（如"查看进程"）—— 浅蓝。</summary>
    public static readonly Color BtnSoftBg = Color.FromArgb(0xDD, 0xEE, 0xFF);

    // ---------- 字体（全应用共享，避免弹窗每次打开 new Font 泄漏 GDI 句柄） ----------
    /// <summary>正文。</summary>
    public static readonly Font FontBody = new("Microsoft YaHei UI", 9f);

    /// <summary>正文加粗（表头等）。</summary>
    public static readonly Font FontBodyBold = new("Microsoft YaHei UI", 9f, FontStyle.Bold);

    /// <summary>次级说明文字（8.5pt）。</summary>
    public static readonly Font FontSubMid = new("Microsoft YaHei UI", 8.5f);

    /// <summary>说明文字。</summary>
    public static readonly Font FontSub = new("Microsoft YaHei UI", 8f);

    /// <summary>卡片标题（加粗）。</summary>
    public static readonly Font FontCardHead = new("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

    /// <summary>窗口内标题（10pt 加粗）。</summary>
    public static readonly Font FontTitle = new("Microsoft YaHei UI", 10f, FontStyle.Bold);

    /// <summary>品牌条大标题。</summary>
    public static readonly Font FontBrandTitle = new("Microsoft YaHei UI", 11f, FontStyle.Bold);

    /// <summary>品牌条副标题。</summary>
    public static readonly Font FontBrandSub = new("Microsoft YaHei UI", 8f);
}