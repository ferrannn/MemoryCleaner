using System.Drawing.Drawing2D;

namespace MemoryCleaner.UI;

/// <summary>
/// 动态生成托盘图标：在 16x16 图标上绘制当前内存占用百分比。
/// 风格与应用图标统一：圆角渐变背景（绿→橙→红随占用率变化）+ 白色粗体数字。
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

            // 占用率 → 渐变配色（绿 → 橙 → 红）
            (Color Top, Color Bottom) colors = percent switch
            {
                >= 90 => (Color.FromArgb(236, 72, 72), Color.FromArgb(185, 28, 28)),
                >= 75 => (Color.FromArgb(251, 146, 60), Color.FromArgb(194, 65, 12)),
                _ => (Color.FromArgb(74, 222, 128), Color.FromArgb(22, 163, 74)),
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
            float fontSize = text.Length >= 2 ? 7f : 9f;
            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var fg = new SolidBrush(Color.White);
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
            };
            // 数字略下移，避开顶部高光区
            g.DrawString(text, font, fg, new RectangleF(0, 1, 16, 15), sf);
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