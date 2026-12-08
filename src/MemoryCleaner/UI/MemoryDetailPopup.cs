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
    private const int PopupHeight = 268;   // 四段内存 + TOP3 需要的高度（原 200 只够三行）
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
            Font = UiTheme.FontBody,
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

            // 四段内存（零/空闲/脏页/待机缓存）：全部非管理员可读，一次系统调用。
            // 只显示"占用 39%"会让用户以为内存快满了，实际 19.4 GB 是可回收缓存。
            string segments = MemoryListsReader.TryRead(out var lists)
                ? $"空闲     ：{Format.Bytes(lists.FreeBytes)}\n" +
                  $"清零     ：{Format.Bytes(lists.ZeroBytes)}\n" +
                  $"脏页     ：{Format.Bytes(lists.ModifiedBytes)}\n" +
                  $"待机缓存 ：{Format.Bytes(lists.StandbyBytes)}（可回收）\n"
                : "";

            // TOP3 工作集进程（跳过受保护/空名）。同步在 UI 线程跑：
            // 阶段 0 已把枚举从 38 ms 降到 12 ms，浮窗 2 秒刷一次、最多存在 8 秒，
            // 合计约 48 ms。实测把这段挪到后台线程后，无消息泵的环境里 BeginInvoke
            // 回填会丢更新（截图验证 TOP3 一直停在"读取中"），跨线程风险大于省下的 48 ms。
            var top = ProcessEnumerator.GetAll()
                .Where(p => p.WorkingSetBytes > 0 && p.Name.Length > 0)
                .OrderByDescending(p => p.WorkingSetBytes)
                .Take(3)
                .Select(p => $"  {p.Name,-20} {Format.Bytes(p.WorkingSetBytes)}")
                .ToArray();

            _content.Text = $"内存占用：{snap.LoadPercent}%\n" +
                            $"已用     ：{Format.Bytes((long)snap.UsedPhysBytes)} / {Format.Bytes((long)snap.TotalPhysBytes)}\n" +
                            $"可用     ：{Format.Bytes((long)snap.AvailPhysBytes)}\n" +
                            segments +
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
        // 按鼠标所在屏幕取工作区（已排除任务栏），多屏下在副屏点托盘也会贴在该屏右下角弹出
        var wa = System.Windows.Forms.Screen.GetWorkingArea(Cursor.Position);
        return new Point(wa.Right - PopupWidth - ScreenMargin, wa.Bottom - PopupHeight - ScreenMargin);
    }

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