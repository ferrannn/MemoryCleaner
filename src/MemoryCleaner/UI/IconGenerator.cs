using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryCleaner.UI;

/// <summary>
/// 动态生成托盘图标：绘制当前内存占用百分比。
/// 风格与应用图标统一：圆角渐变背景（绿→橙→红随占用率变化）+ 白色粗体数字。
///
/// DPI 感知（参照 Mem Reduct 的做法）：托盘图标默认逻辑尺寸 16x16，
/// 高 DPI 屏幕上物理像素 = 16 * dpi/96。若画布固定 16x16，系统放大后必然模糊。
/// 因此画布与字体都按传入的 dpi 缩放，保证 150%/200% 缩放下依然锐利。
/// 数字用 TextRenderer（GDI）绘制并加描边，进一步增强可读性。
/// </summary>
internal static class IconGenerator
{
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>生成图标（调用方负责 Dispose；Dispose 时一并销毁原生句柄）。</summary>
    /// <param name="percent">内存占用百分比 0-100。</param>
    /// <param name="dpi">当前显示器的 DPI（96 = 100% 缩放）。</param>
    public static Icon CreatePercentIcon(uint percent, int dpi = 96)
    {
        percent = Math.Min(percent, 100);

        // 超采样：画布按 2 倍逻辑尺寸绘制（32x32 @100%），由系统缩放到
        // 托盘实际尺寸（16x16 @100% / 24x24 @150%）。大图缩小比小图放大
        // 的 GDI 渲染质量高得多——16x16 上直接画 8px 数字必然发糊。
        float scale = dpi / 96f * 2f;
        int size = (int)Math.Round(16 * scale);
        size = Math.Max(size, 32); // 防御：至少 32x32 超采样画布

        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // 占用率 → 蓝调层次（低=浅蓝 → 高=深蓝，与品牌五阶统一）。
            // 语义仍直观：颜色越深占用越高；白字 + 黑描边保证深浅底都可读。
            (Color Top, Color Bottom) colors = percent switch
            {
                >= 95 => (Color.FromArgb(0x2A, 0x52, 0xBE), Color.FromArgb(0x1A, 0x30, 0x70)),
                >= 75 => (Color.FromArgb(0x2A, 0x52, 0xBE), Color.FromArgb(0x58, 0x87, 0xF7)),
                >= 50 => (Color.FromArgb(0x58, 0x87, 0xF7), Color.FromArgb(0x78, 0xAA, 0xFF)),
                >= 25 => (Color.FromArgb(0x78, 0xAA, 0xFF), Color.FromArgb(0x9A, 0xCF, 0xFF)),
                _ => (Color.FromArgb(0x9A, 0xCF, 0xFF), Color.FromArgb(0xBE, 0xF5, 0xFF)),
            };

            // 圆角背景（按 DPI 缩放圆角）
            int radius = (int)Math.Round(3 * scale);
            using var path = RoundedRect(new Rectangle(0, 0, size, size), radius);
            using (var bg = new LinearGradientBrush(
                new Rectangle(0, 0, size, size), colors.Top, colors.Bottom, 60f))
            {
                g.FillPath(bg, path);
            }

            // 顶部高光（增加立体感）
            using (var highlight = new LinearGradientBrush(
                new Rectangle(0, 0, size, size / 2), Color.FromArgb(70, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255), 90f))
            {
                g.FillPath(highlight, path);
            }

            string text = percent >= 100 ? "99" : percent.ToString();
            // 字体按 DPI 缩放（逻辑 8px）
            float fontSize = (float)(8 * scale);
            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            var bounds = new Rectangle(0, (int)Math.Round(scale), size, size - (int)Math.Round(scale));
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                      | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            // 1px 描边（4 方向偏移，按 DPI 缩放），再叠白字 → 深浅托盘都清晰
            int outline = Math.Max(1, (int)Math.Round(scale));
            using (var outlineBrush = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
            {
                foreach (var (dx, dy) in new[] { (-outline, 0), (outline, 0), (0, -outline), (0, outline) })
                {
                    TextRenderer.DrawText(g, text, font,
                        new Rectangle(bounds.X + dx, bounds.Y + dy, bounds.Width, bounds.Height),
                        Color.FromArgb(200, 0, 0, 0), flags);
                }
            }
            TextRenderer.DrawText(g, text, font, bounds, Color.White, flags);
        }
        IntPtr hIcon = bmp.GetHicon();
        // Clone 出独立图标后销毁原生句柄，避免 GDI 句柄泄漏
        var icon = (Icon)Icon.FromHandle(hIcon).Clone();
        DestroyIcon(hIcon);
        return icon;
    }

    /// <summary>圆角矩形路径（四角统一圆角半径）。</summary>
    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}