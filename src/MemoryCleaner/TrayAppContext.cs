using MemoryCleaner.Config;
using MemoryCleaner.Core;
using MemoryCleaner.Scheduler;
using MemoryCleaner.UI;

namespace MemoryCleaner;

/// <summary>
/// 托盘 ApplicationContext：无主窗口，常驻右下角。
/// </summary>
internal sealed class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly CleanScheduler _scheduler;
    private readonly UiInvoker _ui;
    private readonly int _dpi;   // 显示器 DPI（托盘图标按此缩放，高 DPI 屏保持清晰）
    private AppConfig _config;

    private ToolStripMenuItem _pauseItem;   // 在 BuildMenu 中创建
    private ToolStripMenuItem _cacheItem;   // 在 BuildMenu 中创建
    private ToolStripMenuItem _startupItem; // 在 BuildMenu 中创建（与设置页同步勾选态）
    private ToolStripMenuItem _cleanNowItem; // 在 BuildMenu 中创建（清理期间变"清理中…"）
    private bool _paused;
    private bool _updatingMenu; // 同步设置页状态回菜单时抑制 CheckedChanged 递归写盘

    private readonly bool _startupEnabled; // 开机自启状态：只查一次（schtasks.exe 单次 20~60ms）

    private readonly CleanHistory _history;
    private MemorySparkline _sparkline;   // 在 BuildMenu 中创建
    private readonly HotkeyWindow _hotkey;
    private MemoryDetailPopup? _popup;            // 单击托盘弹出的内存详情浮窗（仅一个实例）
    private readonly System.Windows.Forms.Timer _singleClickTimer; // 复用单一 Timer，避免每次单击泄漏组件
    private readonly SessionWatcher _session;      // 关机/注销提前收尾
    private volatile bool _exiting;                 // 退出已开始：在途投递的 UI 回调直接空转，不再碰已释放对象

    public TrayAppContext()
    {
        // 必须在 UI 线程创建：之后所有后台回调都经它投递回 UI 线程
        _ui = new UiInvoker();

        // 取主显示器 DPI：托盘图标逻辑 16x16，按 DPI 放大画布后渲染才清晰
        _dpi = GetPrimaryDpi();

        _config = ConfigStore.Load();
        _history = CleanHistory.Load();
        _startupEnabled = StartupManager.IsEnabled(); // 查一次，供 ctor 与菜单共用（见 BuildMenu）
        _scheduler = new CleanScheduler(_config);
        _scheduler.Cleaned += OnCleaned;
        _scheduler.MemoryUpdated += OnMemoryUpdated;
        // 清理中状态（后台线程触发，投递回 UI 线程更新菜单）
        _scheduler.CleaningStarted += () => _ui.Post(() => UpdateCleaningState(true));
        _scheduler.CleaningFinished += () => _ui.Post(() => UpdateCleaningState(false));

        _hotkey = new HotkeyWindow();
        _hotkey.Pressed += OnHotkeyPressed;
        ApplyHotkey(notifyOnFailure: false);

        _singleClickTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _singleClickTimer.Tick += (_, _) =>
        {
            _singleClickTimer.Stop();
            ShowMemoryPopup();
        };

        var menu = BuildMenu();

        _tray = new NotifyIcon
        {
            Icon = IconGenerator.CreatePercentIcon(0, _dpi),
            Text = "MemoryCleaner",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => OnTrayDoubleClick();
        _tray.MouseUp += OnTrayMouseUp;

        // 应用自启配置（注册表可能与配置不一致，以注册表实际为准）
        // 只查一次：StartupManager.IsEnabled 内部要起 schtasks.exe，实测单次 20~60ms；
        // 原实现在 ctor 和 BuildMenu 各查一次，等于每次启动白等一个进程的创建时间。
        _config.RunAtStartup = _startupEnabled;

        // 关机/注销时提前收尾：停调度器（容忍在途清理 ≤3 秒），避免关机撞上清理
        _session = new SessionWatcher(() => _scheduler.Dispose());

        // 启动时自动检查更新（后台，不阻塞）
        if (_config.CheckUpdateOnStartup)
            _ = CheckForUpdateAsync(manual: false);
    }

    // ===================== 菜单构建（与生命周期/事件处理分离） =====================

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        // 顶部：内存占用迷你曲线（自绘控件宿主）
        AddSparkline(menu);

        _cleanNowItem = new ToolStripMenuItem("立即清理", null, (_, _) => _scheduler.CleanNow());
        menu.Items.Add(_cleanNowItem);
        menu.Items.Add(new ToolStripSeparator());

        _cacheItem = new ToolStripMenuItem("清理系统缓存（需管理员）")
        {
            Checked = _config.CleanSystemCache,
            CheckOnClick = true,
            Enabled = MemoryInfoProvider.IsElevated(),
        };
        if (!MemoryInfoProvider.IsElevated())
            _cacheItem.ToolTipText = "请以管理员身份运行以启用";
        _cacheItem.CheckedChanged += OnCacheItemToggled;
        menu.Items.Add(_cacheItem);

        _pauseItem = new ToolStripMenuItem("暂停自动清理") { CheckOnClick = true };
        _pauseItem.CheckedChanged += OnPauseToggled;
        menu.Items.Add(_pauseItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("高占用进程…", null, (_, _) => OpenForm(() => new ProcessListForm(_config)));
        menu.Items.Add("清理历史…", null, (_, _) => OpenForm(() => new HistoryForm(_history)));
        menu.Items.Add("设置…", null, (_, _) => OpenSettings());
        menu.Items.Add("检查更新…", null, async (_, _) => await CheckForUpdateAsync(manual: true));

        _startupItem = new ToolStripMenuItem("开机自启") { CheckOnClick = true };
        _startupItem.Checked = _startupEnabled;
        _startupItem.CheckedChanged += OnStartupToggled;
        menu.Items.Add(_startupItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("关于", null, (_, _) => OpenForm(() => new AboutForm()));
        menu.Items.Add("退出", null, (_, _) => ExitThread());

        return menu;
    }

    private void AddSparkline(ContextMenuStrip menu)
    {
        _sparkline = new MemorySparkline();
        menu.Items.Add(new ToolStripControlHost(_sparkline)
        {
            AutoSize = false,
            Size = new Size(240, 48),
            Margin = new Padding(4, 4, 4, 2),
        });
        menu.Items.Add(new ToolStripSeparator());
    }

    /// <summary>弹窗辅助：统一 using + ShowDialog。</summary>
    private static void OpenForm(Func<Form?> factory)
    {
        using var f = factory();
        if (f != null) f.ShowDialog();
    }

    // ===================== 事件处理（命名方法，全部经 UiInvoker 回 UI 线程） =====================

    private void OnHotkeyPressed() => _scheduler.CleanNow();

    /// <summary>双击托盘 = 立即清理；同时取消"单击弹详情"的延时任务（避免双击先弹窗）。</summary>
    private void OnTrayDoubleClick()
    {
        StopSingleClickTimer();
        _scheduler.CleanNow();
    }

    /// <summary>停止 250ms 单击识别 Timer。</summary>
    private void StopSingleClickTimer() => _singleClickTimer.Stop();

    /// <summary>
    /// 左键单击松开：延迟 250ms 判定——250ms 内没来第二次（即不是双击）就弹出内存详情浮窗。
    /// 双击事件会先触发停止本延时，从而保持"双击 = 清理"的既有语义不变。
    /// WinForms 双击序列是 MouseUp(#1) → DoubleClick → MouseUp(#2)，必须识别第二击：
    /// 距上次单击 <300ms 的 MouseUp 视作双击的尾巴，不再重新武装单击 timer，
    /// 否则双击清理后 250ms 仍会把浮窗弹出来。
    /// </summary>
    private DateTime _lastSingleClickAt = DateTime.MinValue;

    private void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var now = System.DateTime.Now;

        // 双击的第二击：<300ms 内再来一次单击 = 双击尾巴，不作为单击处理
        if ((now - _lastSingleClickAt).TotalMilliseconds < 300)
        {
            _lastSingleClickAt = DateTime.MinValue; // 重置，避免连续双击误判
            return;
        }
        _lastSingleClickAt = now;

        _singleClickTimer.Stop();
        _singleClickTimer.Start();
    }

    /// <summary>弹内存详情浮窗（唯一实例，重复单击先关旧的开新的）。</summary>
    private void ShowMemoryPopup()
    {
        try
        {
            if (_popup != null && !_popup.IsDisposed)
            {
                _popup.Close();
                _popup.Dispose();
            }
            _popup = new MemoryDetailPopup();
            _popup.Show(); // 不激活显示
        }
        catch (Exception ex)
        {
            // 浮窗失败不致命（不影响清理主流程），但按仓库惯例记一条日志便于排查
            RunLog.Write($"内存详情浮窗打开失败: {ex.Message}");
        }
    }

    private void OnCacheItemToggled(object? sender, EventArgs e)
    {
        if (_updatingMenu) return;
        _config.CleanSystemCache = _cacheItem.Checked && MemoryInfoProvider.IsElevated();
        _updatingMenu = true;
        try { _cacheItem.Checked = _config.CleanSystemCache; } finally { _updatingMenu = false; }
        SaveAndApply();
    }

    private void OnPauseToggled(object? sender, EventArgs e)
    {
        _paused = _pauseItem.Checked;
        _scheduler.Paused = _paused;
        UpdatePausedText();
    }

    private void OnStartupToggled(object? sender, EventArgs e)
    {
        if (_updatingMenu) return;
        var item = (ToolStripMenuItem)sender!;
        _config.RunAtStartup = item.Checked;
        StartupManager.Set(item.Checked);
        SaveAndApply();
    }

    /// <summary>调度器 MemoryUpdated 事件在后台线程触发，投递回 UI 线程刷新托盘。</summary>
    private void OnMemoryUpdated(MemorySnapshot snap)
        => _ui.Post(() => UpdateTrayMemory(snap));

    /// <summary>清理进行中：禁用"立即清理"与"清理系统缓存"，避免菜单点击在清理中途叠加触发。</summary>
    private void UpdateCleaningState(bool cleaning)
    {
        _cleanNowItem.Text = cleaning ? "清理中…" : "立即清理";
        _cleanNowItem.Enabled = !cleaning;
        if (_cacheItem != null) _cacheItem.Enabled = !cleaning && MemoryInfoProvider.IsElevated();
    }

    private uint _lastShownPercent = uint.MaxValue;

    private void UpdateTrayMemory(MemorySnapshot snap)
    {
        if (_exiting) return; // 退出中：不再碰已释放的 _tray/_sparkline
        _sparkline.AddSample(snap.LoadPercent);

        // 仅在百分比变化时重建图标，减少 GDI 分配
        if (snap.LoadPercent != _lastShownPercent)
        {
            var old = _tray.Icon;
            _tray.Icon = IconGenerator.CreatePercentIcon(snap.LoadPercent, _dpi);
            old?.Dispose();
            _lastShownPercent = snap.LoadPercent;
        }
        if (!_paused) _tray.Text = $"MemoryCleaner  内存 {snap.LoadPercent}%";
    }

    /// <summary>调度器 Cleaned 事件在后台线程触发，投递回 UI 线程记历史 + 弹气泡。</summary>
    private void OnCleaned(CleanSummary s)
        => _ui.Post(() => HandleCleaned(s));

    private void HandleCleaned(CleanSummary s)
    {
        if (_exiting) return; // 退出中：不再写已 Dispose 的 _history
        _history.Add(new CleanRecord(DateTime.Now, s.Trigger, s.BytesFreed, s.ProcessesTouched, s.WorkingSetDrop, s.StandbyGrowth));

        if (!_config.ShowNotification) return;

        // 节流：60 秒内只弹一次气泡——内存持续高位时可能多次自动清理，避免连弹打扰。
        // 仅对自动触发节流；手动清理（用户主动点的「立即清理」）总是弹，让用户看到结果。
        bool isManual = s.Trigger == "手动";
        if (!isManual && _lastBalloonAt != DateTime.MinValue
            && (DateTime.Now - _lastBalloonAt).TotalSeconds < 60)
            return;
        _lastBalloonAt = DateTime.Now;

        // 诚实口径：清工作集不是造内存，而是把工作集页写进 pagefile、落到 standby。
        // 只报"释放 X MB"会让用户以为凭空多出内存（实测可用 +819 MB 来自 Σ工作集 −2167 MB）。
        string wsDrop = Format.Bytes(s.WorkingSetDrop);
        string standbyGrowth = Format.Bytes(s.StandbyGrowth);
        _tray.BalloonTipTitle = $"已清理（{s.Trigger}）";
        _tray.BalloonTipText = $"工作集 −{wsDrop}，其中 {standbyGrowth} 转入待机缓存（仍算可用）；触及 {s.ProcessesTouched} 个进程";
        _tray.ShowBalloonTip(3000);
    }

    private DateTime _lastBalloonAt = DateTime.MinValue;

    private void OpenSettings()
    {
        using var form = new SettingsForm(_config);
        if (form.ShowDialog() == DialogResult.OK)
        {
            _config = form.Result;
            SyncMenuFromConfig();
            SaveAndApply();
        }
    }

    /// <summary>设置页保存后把变更同步回托盘右键菜单（缓存清理、开机自启勾选态）。</summary>
    private void SyncMenuFromConfig()
    {
        _updatingMenu = true;
        try
        {
            _cacheItem.Checked = _config.CleanSystemCache && MemoryInfoProvider.IsElevated();
            _startupItem.Checked = _config.RunAtStartup;
        }
        finally
        {
            _updatingMenu = false;
        }
    }

    private void SaveAndApply()
    {
        ConfigStore.Save(_config);
        _scheduler.UpdateConfig(_config);
        ApplyHotkey(notifyOnFailure: true);
    }

    /// <summary>
    /// 应用热键设置。注册失败通常是被别的程序占用了，
    /// 此时如实告知并把开关关掉，而不是留一个看着启用、实际无效的状态。
    /// </summary>
    private void ApplyHotkey(bool notifyOnFailure)
    {
        if (_hotkey.Apply(_config.HotkeyEnabled, (Keys)_config.HotkeyValue))
            return;

        string combo = HotkeyWindow.Format((Keys)_config.HotkeyValue);
        _config.HotkeyEnabled = false;
        ConfigStore.Save(_config);

        if (notifyOnFailure)
            MessageBox.Show(
                $"热键 {combo} 注册失败，通常是已被其他程序占用。\n\n已关闭全局热键，请换一个组合键再试。",
                "热键注册失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static string BuildTooltip()
    {
        var snap = MemoryInfoProvider.GetSnapshot();
        return $"MemoryCleaner\n内存占用 {snap.LoadPercent}%";
    }

    /// <summary>
    /// 获取系统 DPI（Win10 1607+）。托盘图标按此缩放画布，保证高 DPI 屏清晰。
    /// 失败回退 96（100%）。
    /// </summary>
    private static int GetPrimaryDpi()
    {
        try
        {
            return MemoryCleaner.Native.NativeMethods.GetDpiForSystem();
        }
        catch
        {
            return 96;
        }
    }

    private void UpdatePausedText()
        => _tray.Text = _paused ? "MemoryCleaner（已暂停）" : BuildTooltip();

    // ===================== 自动更新 =====================

    private async Task CheckForUpdateAsync(bool manual)
    {
        var release = await UpdateChecker.GetLatestReleaseAsync();
        if (release == null)
        {
            if (manual) Info("检查更新", "无法连接 GitHub，请稍后再试。");
            return;
        }

        if (!UpdateChecker.IsNewer(release, out var remote))
        {
            if (manual) Info("检查更新", $"当前已是最新版本 v{UpdateChecker.CurrentVersion}。");
            return;
        }

        // 有新版本。取期望 SHA-256：主路径用 GitHub API 返回的资产 digest
        //（GitHub 服务器计算，发布者无法伪造），digest 缺失时回退到 .sha256
        // 侧车资产。取不到就 fail-closed：绝不下载一个无法校验完整性的 exe。
        var (exe, expectedSha256) = await UpdateChecker.PickUpdateAssetsAsync(release);
        if (exe == null)
        {
            Info("更新", "未找到可下载的程序文件，将打开发布页。");
            OpenUrl(release.HtmlUrl);
            return;
        }

        if (expectedSha256 == null)
        {
            Info("更新", "无法获取官方 SHA-256 校验文件，为保证安全已禁用自动更新。\n\n请到发布页手动下载并校验后使用。");
            OpenUrl(release.HtmlUrl);
            return;
        }

        string notes = string.IsNullOrWhiteSpace(release.Body) ? "" : $"\n\n更新内容：\n{TrimNotes(release.Body)}";
        var r = MessageBox.Show(
            $"发现新版本 {release.TagName}（当前 v{UpdateChecker.CurrentVersion}）。{notes}\n\n是否立即下载并更新？",
            "发现新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (r != DialogResult.Yes) return;

        Info("更新", $"正在下载 {exe.Name}（{exe.Size / 1024.0 / 1024.0:F1} MB），完成后将自动重启…");
        // 交给下载窗口：选源（含实测延迟）、显示进度、可取消。
        // 校验和已在此取到并传下去，窗口只做下载 + 哈希比对 + 自替换。
        using var dlg = new UpdateDownloadForm(exe, expectedSha256, $"{release.TagName}（当前 v{UpdateChecker.CurrentVersion}）");
        dlg.ShowDialog();

        if (dlg.ReadyToApply)
        {
            // 脚本已就绪，退出当前进程让更新生效
            ExitThread();
        }
    }

    private static string TrimNotes(string body)
        => body.Length > 300 ? body[..300] + "…" : body;

    private static void Info(string title, string text)
        => MessageBox.Show(text, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

    private static void OpenUrl(string url)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    protected override void ExitThreadCore()
    {
        // 先置退出标志：所有已投递/在途的 UI 回调（MemoryUpdated/Cleaned）直接空转，
        // 不会再碰即将 Dispose 的历史/托盘对象（防最后一条历史丢失 + 处置竞态异常）
        _exiting = true;
        // 先停调度器（等待在途回调/清理收尾），再销毁托盘，避免回调访问已释放的 NotifyIcon
        _scheduler.Dispose();
        _history.Dispose(); // 落盘未写入的历史 + 释放延迟写定时器
        _hotkey.Dispose(); // 注销热键，否则重启后同一组合键会注册失败
        _session.Dispose();
        _singleClickTimer.Stop();
        _singleClickTimer.Dispose();
        if (_popup != null && !_popup.IsDisposed) _popup.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }
}