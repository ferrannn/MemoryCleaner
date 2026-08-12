namespace MemoryCleaner.UI;

/// <summary>
/// UI 线程调度器：把后台线程（Timer/异步）的回调安全地投递回 UI 线程执行。
///
/// 必须在 UI 线程上创建（捕获当时的 SynchronizationContext）；之后任何线程
/// 调用 <see cref="Post"/> 都会在 UI 线程上串行执行，杜绝"忘 Invoke"导致的
/// 跨线程控件访问异常。WinForms 控件只能在创建它的线程上访问。
/// </summary>
internal sealed class UiInvoker
{
    private readonly TaskScheduler _uiScheduler;

    public UiInvoker()
        => _uiScheduler = TaskScheduler.FromCurrentSynchronizationContext();

    /// <summary>异步投递到 UI 线程执行（不等待结果）。</summary>
    public void Post(Action action)
        => Task.Factory.StartNew(
            action, CancellationToken.None, TaskCreationOptions.None, _uiScheduler);
}