using MemoryCleaner.Core;

namespace MemoryCleaner.UI;

/// <summary>
/// 托盘详情浮窗：单击托盘图标时弹出的轻量内存信息窗。
/// - 无边框、不进任务栏、不抢焦点（WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW）
/// - 显示内存占用 / 总量 / 可用 / 已用 + 工作集 TOP3 进程
/// - 2 秒刷新一次；Esc 或单击浮窗任意处立即关闭；8 秒无人操作自动关闭
/// - 数据复用 MemoryInfoProvider + ProcessEnumerator，零第三方依赖
/// </summary>
internal sealed class MemoryDetailPopup : Form
{
    private const int PopupWidth = 320;
    private const int PopupHeight = 200;
    private const int ScreenMargin = 8;  // 贴边距
    private const int ContentPadding = 12; // 内容区左右内边距

    private readonly Label _content;
    private readonly System.Windows.Forms.Timer _refresh;
    private readonly System.Windows.Forms.Timer _autoClose;

    public MemoryDetailPopup()
    {
        Text = "内存详情";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.White;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(PopupWidth, PopupHeight);
        Location = ComputeCorner(); // 屏幕右下角，紧贴工作区（GetWorkingArea 已排除任务栏，无需二次补偿）

        _content = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(ContentPadding),
            Font = new Font("Microsoft YaHei UI", 9f),
            ForeColor = Color.FromArgb(32, 36, 42),
        };
        Controls.Add(_content);

        // 浅色圆角边框感：一个外层 Panel 描边（简单用 BorderStyle）
        _content.BorderStyle = BorderStyle.FixedSingle;

        _refresh = new System.Windows.Forms.Timer { Interval = 2000 };
        _refresh.Tick += (_, _) => RefreshData();
        _autoClose = new System.Windows.Forms.Timer { Interval = 8000 };
        _autoClose.Tick += (_, _) => Close();

        Load += (_, _) => { RefreshData(); _refresh.Start(); _autoClose.Start(); };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        MouseDown += (_, _) => Close(); // 单击浮窗任意处关闭
        _content.MouseDown += (_, _) => Close();
    }

    /// <summary>不激活显示：托盘浮窗不应抢走键盘焦点。</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW：不进任务栏
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE：点击不激活
            return cp;
        }
    }

    private void RefreshData()
    {
        try
        {
            var snap = MemoryInfoProvider.GetSnapshot();
            string used = FormatMB((long)snap.UsedPhysBytes);
            string avail = FormatMB((long)snap.AvailPhysBytes);
            string total = FormatMB((long)snap.TotalPhysBytes);

            // TOP3 工作集进程（跳过受保护/空名）
            var top = ProcessEnumerator.GetAll()
                .Where(p => p.WorkingSetBytes > 0 && p.Name.Length > 0)
                .OrderByDescending(p => p.WorkingSetBytes)
                .Take(3)
                .Select(p => $"  {p.Name,-20} {FormatMB(p.WorkingSetBytes)}")
                .ToArray();

            _content.Text = $"内存占用：{snap.LoadPercent}%\n" +
                            $"已用     ：{used} / {total}\n" +
                            $"可用     ：{avail}\n" +
                            $"\n最大进程（工作集）：\n{(top.Length == 0 ? "  （无数据）" : string.Join("\n", top))}\n\n" +
                            "（Esc 或单击此处关闭）";
        }
        catch
        {
            _content.Text = "内存数据读取失败";
        }
    }

    private static Point ComputeCorner()
    {
        // 工作区已排除任务栏，直接右下角贴边即可（无需再让任务栏高度）
        var wa = System.Windows.Forms.Screen.GetWorkingArea(Rectangle.Empty);
        return new Point(wa.Right - PopupWidth - ScreenMargin, wa.Bottom - PopupHeight - ScreenMargin);
    }

    private static string FormatMB(long b)
        => b >= 1024L * 1024 * 1024 ? $"{b / 1024.0 / 1024 / 1024:F1} GB"
         : b >= 1024L * 1024 ? $"{b / 1024.0 / 1024:F0} MB"
         : $"{b / 1024.0:F0} KB";

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refresh.Dispose();
            _autoClose.Dispose();
        }
        base.Dispose(disposing);
    }
}