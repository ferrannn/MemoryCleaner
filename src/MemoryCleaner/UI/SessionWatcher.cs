namespace MemoryCleaner.UI;

/// <summary>
/// 系统关机/注销收尾：捕获 WM_QUERYENDSESSION / WM_ENDSESSION。
///
/// 托盘程序常驻后台，关机/注销时 Windows 会给每个顶层窗口发 WM_QUERYENDSESSION；
/// 若此时正在跑清理（尤其系统缓存清理/杀进程），或定时器即将触发下一轮清理，
/// 应先让调度器提前收尾（停 Timer、容忍在途清理 ≤3 秒），再返回 TRUE 允许关机，
/// 避免"关机卡在清理上"或关机途中清理还没结束。
/// </summary>
internal sealed class SessionWatcher : NativeWindow, IDisposable
{
    private const int WM_QUERYENDSESSION = 0x0011;
    private const int WM_ENDSESSION = 0x0016;

    private readonly Action _onShutdown;
    private bool _raised;

    public SessionWatcher(Action onShutdown)
    {
        _onShutdown = onShutdown;
        CreateHandle(new CreateParams { Caption = "MemoryCleanerSessionWatcher" });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_QUERYENDSESSION || m.Msg == WM_ENDSESSION)
        {
            // 只回调一次：QUERY 与 ENDS 都可能到，避免重复 Dispose
            if (!_raised)
            {
                _raised = true;
                try { _onShutdown(); } catch { /* 收尾失败不影响关机 */ }
            }
            m.Result = (IntPtr)1; // 允许关机/注销
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}