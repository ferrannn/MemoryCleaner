using MemoryCleaner.Core;

namespace MemoryCleaner.UI;

/// <summary>
/// 清理历史查看窗体：列出最近清理记录（时间/触发/释放/触及进程数），含累计统计与清空。
/// </summary>
internal sealed class HistoryForm : Form
{
    private static readonly Color Accent = UiTheme.Accent;

    private readonly CleanHistory _history;
    private readonly DataGridView _grid;
    private readonly Label _summary;

    public HistoryForm(CleanHistory history)
    {
        _history = history;

        Text = "清理历史";
        StartPosition = FormStartPosition.CenterScreen;
        AppIcon.Apply(this);
        ClientSize = new Size(UiMetrics.WindowWidth, 460);
        MinimizeBox = false;
        MaximizeBox = false;
        Font = UiTheme.FontBody;
        BackColor = UiTheme.PageBg;

        _summary = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(60, 60, 60),
        };

        var btnClear = new Button
        {
            Text = "清空历史",
            Width = 96,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(235, 235, 235),
            ForeColor = Color.FromArgb(60, 60, 60),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        btnClear.FlatAppearance.BorderSize = 0;
        btnClear.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "确定清空全部清理历史？", "确认",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _history.Clear();
                Reload();
            }
        };

        var topBar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.White, Padding = new Padding(12, 0, 8, 0) };
        var btnHost = new Panel { Dock = DockStyle.Right, Width = btnClear.Width + 8, BackColor = Color.Transparent };
        btnClear.Location = new Point(4, 6);
        btnClear.Anchor = AnchorStyles.None;
        btnHost.Controls.Add(btnClear);
        _summary.Dock = DockStyle.Fill;
        topBar.Controls.Add(_summary); // Fill 先加
        topBar.Controls.Add(btnHost);  // Right 后加，summary 自动让出按钮空间
        btnHost.BringToFront();

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            EnableHeadersVisualStyles = false,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(245, 246, 248),
                ForeColor = Color.FromArgb(60, 60, 60),
                Font = UiTheme.FontBodyBold,
            },
        };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "时间", FillWeight = 26 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "触发方式", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "工作集降幅", FillWeight = 20 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "可用增量", FillWeight = 20 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "触及进程", FillWeight = 16 });

        Controls.Add(_grid);
        Controls.Add(topBar);
        topBar.BringToFront();

        Reload();
    }

    private void Reload()
    {
        _grid.Rows.Clear();
        var snapshot = _history.Snapshot(); // 只取一次快照（内部全量复制，取两次纯浪费）
        foreach (var r in snapshot)
        {
            string wsDrop = r.WorkingSetDrop > 0 ? $"−{Format.Bytes(r.WorkingSetDrop)}" : "—";
            string availGain = Format.Bytes(r.BytesFreed);
            _grid.Rows.Add(r.Time.ToString("MM-dd HH:mm:ss"), r.Trigger, wsDrop, availGain, r.ProcessesTouched);
        }
        var totalWs = _history.TotalWorkingSetDrop();
        var totalAvail = _history.TotalFreed();
        _summary.Text = totalWs > 0
            ? $"共 {snapshot.Count} 次清理，工作集累计 −{Format.Bytes(totalWs)}，可用内存累计 +{Format.Bytes(totalAvail)}"
            : $"共 {snapshot.Count} 次清理，可用内存累计 +{Format.Bytes(totalAvail)}";
    }
}
