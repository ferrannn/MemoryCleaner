using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryCleaner.UI;

/// <summary>
/// 动态生成托盘图标：在 16x16 图标上绘制当前内存占用百分比。
/// 风格与应用图标统一：圆角渐变背景（绿→橙→红随占用率变化）+ 白色粗体数字。
/// 数字用 TextRenderer（GDI）绘制并加 1px 黑色描边，保证在小尺寸托盘上清晰可读。
/// </summary>
internal static class IconGenerator
{
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>生成图标（调用方负责 Dispose；Dispose 时一并销毁原生句柄）。</summary>
    public static Icon CreatePercentIcon(uint percent)
    {
        percent = Math.Min(percent, 100);
        using var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // 占用率 → 渐变配色（绿 → 橙 → 红），加深饱和度保证白字对比度
            (Color Top, Color Bottom) colors = percent switch
            {
                >= 90 => (Color.FromArgb(239, 68, 68), Color.FromArgb(153, 27, 27)),
                >= 75 => (Color.FromArgb(251, 146, 60), Color.FromArgb(154, 52, 18)),
                _ => (Color.FromArgb(34, 197, 94), Color.FromArgb(21, 128, 61)),
            };

            // 圆角背景（16px 时圆角 3px）
            using var path = RoundedRect(new Rectangle(0, 0, 16, 16), 3);
            using (var bg = new LinearGradientBrush(
                new Rectangle(0, 0, 16, 16), colors.Top, colors.Bottom, 60f))
            {
                g.FillPath(bg, path);
            }

            // 顶部高光（增加立体感）
            using (var highlight = new LinearGradientBrush(
                new Rectangle(0, 0, 16, 8), Color.FromArgb(70, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255), 90f))
            {
                g.FillPath(highlight, path);
            }

            string text = percent >= 100 ? "99" : percent.ToString();
            using var font = new Font("Segoe UI", 8f, FontStyle.Bold, GraphicsUnit.Pixel);
            var bounds = new Rectangle(0, 1, 16, 15);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                      | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            // 1px 黑色描边（4 个方向偏移各画一次），再叠白字 → 深色/浅色托盘都清晰
            using (var outline = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
            {
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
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