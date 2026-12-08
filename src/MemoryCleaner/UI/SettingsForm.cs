using MemoryCleaner.Config;

namespace MemoryCleaner.UI;

/// <summary>
/// 设置窗口：卡片式布局，固定底部按钮栏。
/// 每张卡片用单列 TableLayoutPanel（行高自适应、列宽充满），
/// 长文本自动换行，绝不溢出/截断。每个选项配主标题 + 灰色副标题说明。
/// </summary>
internal sealed class SettingsForm : Form
{
    private static readonly Color Accent = UiTheme.Accent;
    private static readonly Color BgPage = UiTheme.PageBg;
    private static readonly Color BgCard = UiTheme.CardBg;
    private static readonly Color TxtMain = UiTheme.TextMain;
    private static readonly Color TxtSub = UiTheme.TextSub;
    private static readonly Font FTitle = UiTheme.FontBody;
    private static readonly Font FSub = UiTheme.FontSub;
    private static readonly Font FCardHead = UiTheme.FontCardHead;

    private const int FormWidth = UiMetrics.WindowWidth;
    private const int ScrollPaddingV = 14; // 滚动区上下内边距（左右为 0，见下）
    private const int CardPadding = 18;    // 卡片左右内边距

    /// <summary>品牌条高度（顶部渐变头部）。</summary>
    private const int BrandBarHeight = 68;

    /// <summary>
    /// 卡片统一宽度 = 滚动区整个可用宽度，左右不留页面底色。
    ///
    /// 卡片两侧留白会在右侧滚动条旁形成一条明显的白边，很难看；改为通栏后
    /// 页面底色只出现在卡片之间的横向间隙里，边缘干净。纵向滚动条常驻，
    /// 必须扣掉它的宽度，否则会多出一条横向滚动条。
    /// </summary>
    private static readonly int CardWidth =
        FormWidth - SystemInformation.VerticalScrollBarWidth;

    /// <summary>卡片内容区宽度（扣除卡片左右内边距）。</summary>
    private static readonly int ContentWidth = CardWidth - CardPadding * 2;

    private readonly AppConfig _config;
    public AppConfig Result => _config;

    private readonly CheckBox chkWorkingSet;
    private readonly CheckBox chkSystemCache;
    private readonly CheckBox chkCacheGentle;
    private readonly CheckBox chkKill;
    private readonly CheckBox chkKillWarnOnly; // 「仅提示不结束」子选项

    private readonly CheckBox chkThreshold;
    private readonly NumericUpDown numThreshold;
    private readonly CheckBox chkInterval;
    private readonly NumericUpDown numInterval;
    private readonly CheckBox chkSchedule;
    private readonly TextBox txtDailyTimes;
    private readonly CheckBox chkWeekly;
    private readonly ComboBox cmbWeekday;

    private readonly NumericUpDown numKillThreshold;
    private readonly TextBox txtWhitelist;

    private readonly CheckBox chkSkipFullscreen;
    private readonly CheckBox chkHotkey;
    private readonly HotkeyBox boxHotkey;
    private readonly CheckBox chkAutoUpdate;
    private readonly CheckBox chkStartup;
    private readonly CheckBox chkNotify;
    private readonly NumericUpDown numMinInterval;

    public SettingsForm(AppConfig config)
    {
        // 编辑独立克隆副本：用户在设置页改完或导入配置后点「取消」，绝不污染运行中的配置实例
        _config = config.Clone();

        Text = "MemoryCleaner 设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AppIcon.Apply(this);
        // 高度按当前鼠标所在屏幕工作区自适应：1366×768（任务栏后约 728px）的小屏装不下固定 720。
        // 取 720 与工作区高度减 40 的较小值（留出边距），下限 480 保证不至于小到没法用。
        var workArea = System.Windows.Forms.Screen.GetWorkingArea(Cursor.Position);
        int windowHeight = Math.Min(720, Math.Max(480, workArea.Height - 40));
        ClientSize = new Size(FormWidth, windowHeight);
        BackColor = BgPage;
        Font = FTitle;

        // ===== 顶部品牌条（渐变头部：图标 + 名称 + 副标题） =====
        var brandBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = BrandBarHeight,
            Padding = new Padding(16, 0, 16, 0),
        };
        brandBar.Paint += (_, e) =>
        {
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                brandBar.ClientRectangle, UiTheme.BrandTop, UiTheme.BrandBottom, 60f);
            e.Graphics.FillRectangle(brush, brandBar.ClientRectangle);
        };
        // 图标：必须用 DrawIcon（保留 alpha），ToBitmap 会把圆角外的透明区域画成白边
        var brandIcon = new Panel
        {
            Size = new Size(40, 40),
            Location = new Point(16, (BrandBarHeight - 40) / 2),
            BackColor = Color.Transparent,
        };
        brandIcon.Paint += (_, e) =>
        {
            if (AppIcon.Value != null)
                e.Graphics.DrawIcon(AppIcon.Value, new Rectangle(0, 0, 40, 40));
        };
        // 文字：背景必须透明，否则 Label 的白色底色会盖住渐变
        var brandTitle = new Label
        {
            Text = "MemoryCleaner",
            AutoSize = true,
            Font = UiTheme.FontBrandTitle,
            ForeColor = UiTheme.TextOnBrand,
            BackColor = Color.Transparent,
            Location = new Point(68, 14),
        };
        var brandSub = new Label
        {
            Text = "轻量级内存清理工具 · 设置",
            AutoSize = true,
            Font = UiTheme.FontBrandSub,
            ForeColor = Color.FromArgb(215, 222, 240),
            BackColor = Color.Transparent,
            Location = new Point(69, 40),
        };
        brandBar.Controls.Add(brandIcon);
        brandBar.Controls.Add(brandTitle);
        brandBar.Controls.Add(brandSub);
        Controls.Add(brandBar);

        // ===== 底部固定按钮栏 =====
        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = BgCard };
        var btnOk = MakeButton("保存", Accent, Color.White);
        var btnCancel = MakeButton("取消", Color.FromArgb(233, 236, 240), Color.FromArgb(70, 76, 84));
        bottomBar.Controls.Add(btnOk);
        bottomBar.Controls.Add(btnCancel);
        bottomBar.Resize += (_, _) =>
        {
            btnCancel.Location = new Point(bottomBar.Width - btnCancel.Width - 18, 12);
            btnOk.Location = new Point(btnCancel.Left - btnOk.Width - 10, 12);
        };
        Controls.Add(bottomBar);

        // ===== 滚动内容区 =====
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgPage, Padding = new Padding(0, ScrollPaddingV, 0, ScrollPaddingV) };
        Controls.Add(scroll);
        scroll.BringToFront();

        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = scroll.ClientSize.Width,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(0),
        };
        scroll.Controls.Add(stack);
        scroll.Resize += (_, _) => stack.Width = scroll.ClientSize.Width;

        // ---------- 卡片：清理方式 ----------
        var cardMethod = Card("清理方式");
        chkWorkingSet = Check("清空工作集（Working Set）", config.CleanWorkingSet);
        AddOpt(cardMethod, chkWorkingSet, "把各进程暂时用不到的物理内存归还给系统。安全无副作用，日常清理首选。白名单进程不受影响。");

        chkSystemCache = Check("清空系统缓存 / 待机列表", config.CleanSystemCache);
        chkSystemCache.Enabled = Core.MemoryInfoProvider.IsElevated();
        AddOpt(cardMethod, chkSystemCache,
            chkSystemCache.Enabled
                ? "清空系统文件缓存与待机内存列表，释放被缓存占用的物理内存。需要管理员权限。"
                : "清空系统文件缓存与待机内存列表。需以管理员身份运行本程序才能启用。");

        chkCacheGentle = Check("温和模式（推荐）", config.SystemCacheGentle);
        chkCacheGentle.Margin = new Padding(20, 0, 0, 2); // 作为上一项的子选项缩进
        AddOpt(cardMethod, chkCacheGentle,
            "只清空低优先级缓存页，保留前台程序正在使用的缓存。释放量略少，但不会造成游戏、"
            + "视频等程序卡顿。关闭后为完整清空，释放更多但可能出现短暂卡顿。");
        chkCacheGentle.Enabled = chkSystemCache.Enabled && chkSystemCache.Checked;
        chkSystemCache.CheckedChanged += (_, _) =>
            chkCacheGentle.Enabled = chkSystemCache.Enabled && chkSystemCache.Checked;

        chkKill = Check("结束高占用进程", config.KillHighUsageProcesses);
        AddOpt(cardMethod, chkKill, "处理内存占用超过阈值的进程。默认关闭；关键系统进程与白名单进程绝不处理。");
        chkKill.CheckedChanged += (_, _) =>
        {
            if (chkKill.Checked && !ConfirmEnableKill(this))
                chkKill.Checked = false;
            if (chkKillWarnOnly != null) chkKillWarnOnly.Enabled = chkKill.Checked; // 子选项在下方才创建，事件回调可能早触发，null 安全
        };

        chkKillWarnOnly = Check("仅提示，不真正结束（推荐先观察）", !config.KillActuallyTerminates);
        chkKillWarnOnly.Margin = new Padding(20, 0, 0, 2); // 作为上一项的子选项缩进
        AddOpt(cardMethod, chkKillWarnOnly,
            "只列出会被结束的进程并提示释放量，不真正结束。先到「高占用进程」列表确认"
            + "波及范围，再取消此项启用直接结束。");
        chkKillWarnOnly.Enabled = chkKill.Checked;
        stack.Controls.Add(cardMethod);

        // ---------- 卡片：自动清理触发 ----------
        var cardTrigger = Card("自动清理触发（可组合）");
        chkThreshold = Check("内存占用超过", config.ThresholdEnabled);
        numThreshold = Num(config.ThresholdPercent, 50, 99);
        AddRow(cardTrigger, Row(chkThreshold, numThreshold, Suffix("% 时自动清理")));

        chkInterval = Check("每隔", config.IntervalEnabled);
        numInterval = Num(config.IntervalMinutes, 1, 1440);
        AddRow(cardTrigger, Row(chkInterval, numInterval, Suffix("分钟清理一次")));

        chkSchedule = Check("在指定时间点清理", config.ScheduleEnabled);
        AddOpt(cardTrigger, chkSchedule, "每天在下面的固定时间触发，可填多个时间点。");
        AddRow(cardTrigger, Caption("每天时间（HH:mm，多个用逗号分隔，如 08:00, 20:30）"));
        txtDailyTimes = new TextBox { Text = string.Join(", ", config.DailyTimes), Width = ContentWidth, Font = FTitle };
        AddRow(cardTrigger, txtDailyTimes);

        chkWeekly = Check("仅每周", config.WeeklyEnabled);
        cmbWeekday = new WheelSafeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, Font = FTitle };
        cmbWeekday.Items.AddRange(new object[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" });
        cmbWeekday.SelectedIndex = (int)config.WeeklyDay;
        AddRow(cardTrigger, Row(chkWeekly, cmbWeekday, Suffix("的上述时间触发（勾选后按星期限制）")));
        stack.Controls.Add(cardTrigger);

        // ---------- 卡片：高占用进程 ----------
        var cardProc = Card("高占用进程");
        AddRow(cardProc, Caption("单进程工作集超过此值才会被处理（先看清再处理，避免误删）"));
        numKillThreshold = Num(config.KillThresholdMB, 256, 32768);
        AddRow(cardProc, Row(numKillThreshold, Suffix("MB")));
        var btnViewProc = new Button
        {
            Text = "查看当前高占用进程…",
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(233, 241, 253),
            ForeColor = Accent,
            AutoSize = true,
            Font = FTitle,
            Margin = new Padding(0, 8, 0, 4),
            Padding = new Padding(8, 0, 8, 0),
        };
        btnViewProc.FlatAppearance.BorderColor = Accent;
        AddRow(cardProc, Row(btnViewProc));
        AddRow(cardProc, Caption("进程白名单（进程名不含 .exe，逗号分隔；既不清理工作集，也不结束）"));
        txtWhitelist = new TextBox { Text = string.Join(", ", _config.ProcessWhitelist), Width = ContentWidth, Font = FTitle };
        AddRow(cardProc, txtWhitelist);
        btnViewProc.Click += (_, _) =>
        {
            // 先把输入框里尚未保存的白名单同步到草稿副本，避免覆盖用户刚手打的条目
            _config.ProcessWhitelist = txtWhitelist.Text
                .Split(new[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            _config.Sanitize();

            using var f = new ProcessListForm(_config, saveToDisk: false);
            f.ShowDialog(this);
            // 进程列表点「完成」后会更新 _config.ProcessWhitelist，必须同步回文本框，
            // 否则用户接着点设置页「保存」时会用旧文本把刚勾选的白名单覆盖掉
            txtWhitelist.Text = string.Join(", ", _config.ProcessWhitelist);
        };
        stack.Controls.Add(cardProc);

        // ---------- 卡片：行为 ----------
        var cardBehavior = Card("行为");
        chkSkipFullscreen = Check("玩游戏 / 全屏时不清理（推荐）", config.SkipWhenFullscreen);
        AddOpt(cardBehavior, chkSkipFullscreen,
            "检测到游戏、全屏播放或演示模式时，自动跳过本次清理，避免画面卡顿。"
            + "手动点「立即清理」不受影响。");
        chkHotkey = Check("启用全局热键", config.HotkeyEnabled);
        AddOpt(cardBehavior, chkHotkey,
            "在任何界面按下热键即立即清理一次。点下方输入框后直接按组合键即可修改，Esc 清空。"
            + "建议避开 Ctrl+Alt 系列——中文输入法常年占用该组合。");
        boxHotkey = new HotkeyBox((Keys)config.HotkeyValue) { Width = 180, Font = FTitle };
        AddRow(cardBehavior, Row(boxHotkey));
        boxHotkey.Enabled = chkHotkey.Checked;
        chkHotkey.CheckedChanged += (_, _) => boxHotkey.Enabled = chkHotkey.Checked;

        chkAutoUpdate = Check("启动时自动检查更新", config.CheckUpdateOnStartup);
        AddOpt(cardBehavior, chkAutoUpdate, "程序启动时在后台检查 GitHub 是否有新版本，有则提示一键升级。");
        chkStartup = Check("开机自启", _config.RunAtStartup);
        AddOpt(cardBehavior, chkStartup, "登录 Windows 后自动在托盘后台运行本程序。");
        chkNotify = Check("清理后显示通知", config.ShowNotification);
        AddOpt(cardBehavior, chkNotify, "每次自动清理完成后，在托盘弹出气泡显示释放了多少内存。");
        AddRow(cardBehavior, Caption("两次清理的最小间隔（防止清理过于频繁）"));
        numMinInterval = Num(config.MinIntervalSeconds, 10, 3600);
        AddRow(cardBehavior, Row(numMinInterval, Suffix("秒")));

        // ---------- 配置导入 / 导出 ----------
        AddRow(cardBehavior, Caption("迁移或备份：导出当前设置，换机后导入恢复"));
        var btnExport = MakeButton("导出配置…", Color.FromArgb(233, 241, 253), Accent);
        var btnImport = MakeButton("导入配置…", Color.FromArgb(233, 241, 253), Accent);
        btnExport.Click += (_, _) => ExportConfig();
        btnImport.Click += (_, _) => ImportConfig();
        AddRow(cardBehavior, Row(btnExport, btnImport));

        stack.Controls.Add(cardBehavior);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
        btnOk.Click += (_, _) => DialogResult = Apply() ? DialogResult.OK : DialogResult.None;
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
    }

    /// <summary>导出配置为 JSON 文件。导出的值是上次「保存」的配置（未保存的编辑需先点保存）。</summary>
    private void ExportConfig()
    {
        using var dlg = new SaveFileDialog
        {
            Title = "导出配置",
            FileName = "MemoryCleaner-config.json",
            Filter = "JSON 配置 (*.json)|*.json",
            DefaultExt = "json",
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string json = System.Text.Json.JsonSerializer.Serialize(_config,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(dlg.FileName, json);
            MessageBox.Show(this, "配置已导出。\n\n可在另一台机器上用「导入配置」恢复。", "导出成功",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"导出失败：{ex.Message}", "导出失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>从文件导入配置：解析 + 钳制（AppConfig.TryParse），确认后回填 UI。</summary>
    private void ImportConfig()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "导入配置",
            Filter = "JSON 配置 (*.json)|*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            // fail-closed：无法解析（损坏/非法）一律不导入
            var imported = AppConfig.TryParse(File.ReadAllText(dlg.FileName));
            if (imported == null)
            {
                MessageBox.Show(this, "该文件不是有效的配置或已损坏，未导入。", "导入失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(this, "导入将覆盖当前设置（阈值 / 时间点 / 白名单等）。确定？", "确认导入",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            ApplyImported(imported);
            MessageBox.Show(this, "已导入，界面已按导入值更新，点「保存」生效。", "导入成功",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"导入失败：{ex.Message}", "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>用导入的配置值覆盖当前对象（引用不变，外部经 Result 拿到同一对象），并回填控件显示。</summary>
    private void ApplyImported(AppConfig imported)
    {
        _config.CopyFrom(imported);   // 回到当前对象（含 Sanitize 兜底）
        PopulateControls(_config);    // 界面回填，立即反映导入值
    }

    private bool Apply()
    {
        // 校验时间点格式（拆分 + 4 种宽松格式），非法则拒绝保存
        var times = txtDailyTimes.Text
            .Split(new[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string[] formats = { @"h\:mm", @"hh\:mm", @"H\:mm", @"HH\:mm" };
        foreach (var t in times)
        {
            if (!TimeSpan.TryParseExact(t, formats, null, out _))
            {
                MessageBox.Show(this, $"时间点 \"{t}\" 格式不正确，应为 HH:mm（如 12:30）",
                    "格式错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
        var formattedTimes = times.Select(t => TimeSpan.Parse(t).ToString(@"hh\:mm")).ToList();

        // 统一从控件采集到配置（与 PopulateControls 成对，字段映射只维护这一处）
        CaptureControls(_config, formattedTimes);
        _config.Sanitize();

        // Apply 专属特殊处理（采集无法自行推导的派生状态）：
        // 1. 热键勾选了却没设组合键时自动关掉，避免保存出一个不可能生效的状态
        _config.HotkeyEnabled = chkHotkey.Checked && boxHotkey.Value != Keys.None;
        // 2. 开机自启由注册表驱动 + 状态校验
        _config.RunAtStartup = chkStartup.Checked;
        StartupManager.Set(chkStartup.Checked);

        return true;
    }

    // ===================== 字段 ↔ 控件 映射（唯一一处成对维护） =====================

    /// <summary>把配置值回填到控件（导入时用；chkStartup 独立由注册表驱动，不覆盖）。</summary>
    private void PopulateControls(AppConfig c)
    {
        chkWorkingSet.Checked = c.CleanWorkingSet;
        chkSystemCache.Checked = c.CleanSystemCache;
        chkCacheGentle.Checked = c.SystemCacheGentle;
        chkKill.Checked = c.KillHighUsageProcesses;
        chkKillWarnOnly.Checked = !c.KillActuallyTerminates;
        chkThreshold.Checked = c.ThresholdEnabled;
        numThreshold.Value = c.ThresholdPercent;
        chkInterval.Checked = c.IntervalEnabled;
        numInterval.Value = c.IntervalMinutes;
        chkSchedule.Checked = c.ScheduleEnabled;
        txtDailyTimes.Text = string.Join(", ", c.DailyTimes);
        chkWeekly.Checked = c.WeeklyEnabled;
        cmbWeekday.SelectedIndex = (int)c.WeeklyDay;
        numKillThreshold.Value = c.KillThresholdMB;
        txtWhitelist.Text = string.Join(", ", c.ProcessWhitelist);
        chkSkipFullscreen.Checked = c.SkipWhenFullscreen;
        chkHotkey.Checked = c.HotkeyEnabled;
        boxHotkey.Value = (Keys)c.HotkeyValue;
        chkAutoUpdate.Checked = c.CheckUpdateOnStartup;
        chkNotify.Checked = c.ShowNotification;
        numMinInterval.Value = c.MinIntervalSeconds;
        chkKillWarnOnly.Enabled = chkKill.Checked; // 子选项联动：父项关掉则灰置
    }

    /// <summary>把控件值采集到配置（保存时用）。DailyTimes 已由调用方解析格式化（含校验）。</summary>
    private void CaptureControls(AppConfig c, List<string> formattedTimes)
    {
        c.CleanWorkingSet = chkWorkingSet.Checked;
        c.CleanSystemCache = chkSystemCache.Checked;
        c.SystemCacheGentle = chkCacheGentle.Checked;
        c.KillHighUsageProcesses = chkKill.Checked;
        c.KillActuallyTerminates = !chkKillWarnOnly.Checked;
        c.ThresholdEnabled = chkThreshold.Checked;
        c.ThresholdPercent = (int)numThreshold.Value;
        c.IntervalEnabled = chkInterval.Checked;
        c.IntervalMinutes = (int)numInterval.Value;
        c.ScheduleEnabled = chkSchedule.Checked;
        c.DailyTimes = formattedTimes;
        c.WeeklyEnabled = chkWeekly.Checked;
        c.WeeklyDay = (DayOfWeek)cmbWeekday.SelectedIndex;
        c.KillThresholdMB = (int)numKillThreshold.Value;
        c.ProcessWhitelist = txtWhitelist.Text
            .Split(new[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        c.SkipWhenFullscreen = chkSkipFullscreen.Checked;
        c.HotkeyEnabled = chkHotkey.Checked;
        c.HotkeyValue = (int)boxHotkey.Value;
        c.CheckUpdateOnStartup = chkAutoUpdate.Checked;
        c.ShowNotification = chkNotify.Checked;
        c.MinIntervalSeconds = (int)numMinInterval.Value;
    }

    // ===================== 控件构造辅助 =====================

    private static Button MakeButton(string text, Color back, Color fore)
    {
        var b = new Button
        {
            Text = text,
            Width = 100,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = fore,
            Font = FTitle,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    /// <summary>卡片：白底面板，顶部彩色标题 + 单列自适应表格。</summary>
    private static TableLayoutPanel Card(string title)
    {
        var card = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = BgCard,
            Padding = new Padding(CardPadding, 10, CardPadding, 16),
            Margin = new Padding(0, 0, 0, 12),
            // 宽度上下限锁死到同一个值：AutoSize 就只能调整高度，
            // 不会再被长文案撑宽，四张卡片边缘也就对齐了
            Width = CardWidth,
            MinimumSize = new Size(CardWidth, 0),
            MaximumSize = new Size(CardWidth, 0),
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        card.RowCount = 0;

        var header = new Label
        {
            Text = title,
            AutoSize = true,
            Font = FCardHead,
            ForeColor = Accent,
            Margin = new Padding(0, 0, 0, 8),
        };
        AddRow(card, header);
        return card;
    }

    /// <summary>
    /// 开启「结束高占用进程」前的确认。这是全程序唯一不可撤销、且可能导致
    /// 未保存数据丢失的功能，必须让用户明确知情后再启用。
    /// </summary>
    private static bool ConfirmEnableKill(IWin32Window owner)
        => MessageBox.Show(
            owner,
            "「结束高占用进程」会在内存占用超过阈值时直接终止进程，"
            + "被终止的程序不会有保存提示，未保存的内容将丢失。\n\n"
            + "游戏、视频剪辑、虚拟机等程序的正常占用就可能超过阈值。"
            + "建议先在「高占用进程」列表中确认哪些程序会被波及，"
            + "并把需要保护的程序加入白名单。\n\n"
            + "确定要启用吗？",
            "启用前请确认",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>向卡片追加一行控件（行高自适应，按添加顺序排列）。</summary>
    private static void AddRow(TableLayoutPanel card, Control c)
    {
        c.Dock = DockStyle.Top;
        int r = card.RowCount;
        card.RowCount++;
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.Controls.Add(c, 0, r);
    }

    /// <summary>一个带说明的设置项：复选框一行 + 缩进灰色副标题一行。</summary>
    private static void AddOpt(TableLayoutPanel card, CheckBox chk, string description)
    {
        chk.Dock = DockStyle.Top;
        chk.AutoSize = true;
        AddRow(card, chk);

        var sub = new Label
        {
            Text = description,
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = TxtSub,
            Font = FSub,
            Padding = new Padding(20, 0, 0, 6),
            MaximumSize = new Size(ContentWidth - 20, 0), // 到宽度自动换行
        };
        AddRow(card, sub);
    }

    /// <summary>一行内水平排列若干控件，空间不足自动换行（防右侧被挤出）。</summary>
    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 3, 0, 3),
        };
        foreach (var c in controls)
        {
            c.Margin = new Padding(0, 0, 8, 0);
            if (c is Label l) l.Margin = new Padding(0, 6, 0, 0);
            row.Controls.Add(c);
        }
        return row;
    }

    private static CheckBox Check(string text, bool on) => new()
    {
        Text = text,
        Checked = on,
        AutoSize = true,
        ForeColor = TxtMain,
        Font = FTitle,
        Margin = new Padding(0, 4, 0, 2),
    };

    private static Label Caption(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = TxtSub,
        Font = FSub,
        Margin = new Padding(0, 8, 0, 2),
        // 卡片是 AutoSize 的：不限宽的话，长文案会把卡片整体撑宽、
        // 越过滚动区可用宽度，从而冒出一条横向滚动条
        MaximumSize = new Size(ContentWidth, 0),
    };

    private static Label Suffix(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = TxtSub,
        Font = FSub,
        Margin = new Padding(0, 6, 0, 0),
    };

    // 用 WheelSafe 版本：滚轮翻页时不应把掠过的数值悄悄改掉
    private static NumericUpDown Num(int value, int min, int max) => new WheelSafeNumericUpDown
    {
        Minimum = min,
        Maximum = max,
        Value = Math.Clamp(value, min, max),
        Width = 96,
        Font = FTitle,
    };
}
