using MemoryCleaner.Core;
using Xunit;

namespace MemoryCleaner.Core.Tests;

/// <summary>
/// ProcessEnumerator 冒烟测试：真实系统枚举应返回非空列表，且应包含当前测试进程
/// 自身（PID 匹配）。这验证 NtQuerySystemInformation 的缓冲区解析（PID/名字/工作集偏移）
/// 在真实 Windows 上工作正常，而不是返回空列表或错误数据。
/// </summary>
public class ProcessEnumeratorTests
{
    [Fact]
    public void GetAll_ReturnsNonEmptyList()
    {
        var all = ProcessEnumerator.GetAll();

        Assert.NotEmpty(all);
    }

    [Fact]
    public void GetAll_IncludesCurrentProcess()
    {
        var all = ProcessEnumerator.GetAll();
        int selfPid = Environment.ProcessId;

        var self = Assert.Single(all, p => p.Pid == selfPid);

        Assert.False(string.IsNullOrEmpty(self.Name));
        Assert.False(self.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase),
            $"进程名不应保留 .exe 后缀: {self.Name}");
        Assert.True(self.WorkingSetBytes > 0, "当前进程的工作集应大于 0");
    }

    [Fact]
    public void GetAll_NoNegativeOrHugeWorkingSet()
    {
        // 偏移解析错误会读出荒谬的工作集值，这里是硬防线
        var all = ProcessEnumerator.GetAll();

        foreach (var p in all)
        {
            Assert.True(p.WorkingSetBytes is >= 0 and < (long)1024 * 1024 * 1024 * 1024,
                $"进程 {p.Name} 的工作集异常: {p.WorkingSetBytes}");
        }
    }

    [Fact]
    public void GetAll_WorkingSetMatchesGroundTruth()
    {
        // ground-truth 交叉验证：枚举读出的自进程工作集，应与权威接口读出的真实
        // 工作集在容差内一致。这是唯一能确证字段偏移未漂移的测试——单纯"非空/正数"
        // 拦不住布局漂移后"看似合理"的错误读数。
        var all = ProcessEnumerator.GetAll();
        int selfPid = Environment.ProcessId;
        var self = Assert.Single(all, p => p.Pid == selfPid);

        using var proc = System.Diagnostics.Process.GetProcessById(selfPid);
        long truthBytes = proc.WorkingSet64;

        // 进程名也与 Process.ProcessName 对齐（不含 .exe）
        Assert.Equal(proc.ProcessName, self.Name, ignoreCase: true);

        // 枚举与权威读取存在毫秒级时间差，工作集可能微变；用 15% 相对容差
        long delta = Math.Abs(self.WorkingSetBytes - truthBytes);
        bool withinTolerance = delta <= Math.Max(1, truthBytes / 15 + 1024 * 1024);
        Assert.True(withinTolerance,
            $"枚举工作集 {self.WorkingSetBytes} 与权威值 {truthBytes} 偏差 {delta} 超出容差（偏移可能已漂移）");
    }

    [Fact]
    public void GetAll_ProtectsRealCriticalWindowsProcesses()
    {
        // 回归测试：此前 ImageName 带 .exe 而 CriticalProcesses 不带 .exe，
        // 导致 svchost/csrss/dwm/explorer 全部逃过保护名单。
        var all = ProcessEnumerator.GetAll();

        Assert.DoesNotContain(all, p => p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(all, p => ProcessFilter.IsSkipped(p.Name, ProcessProtection.CriticalProcesses, null));
    }

    [Fact]
    public async Task GetAll_ConcurrentCalls_AreThreadSafe()
    {
        int selfPid = Environment.ProcessId;
        var tasks = Enumerable.Range(0, 6)
            .Select(_ => Task.Run(ProcessEnumerator.GetAll))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        foreach (var list in results)
        {
            Assert.NotEmpty(list);
            Assert.Contains(list, p => p.Pid == selfPid);
        }
    }

    [Fact]
    public void MemoryListsReader_TryRead_ReturnsReasonableValues()
    {
        if (IntPtr.Size != 8) return;

        bool ok = MemoryListsReader.TryRead(out var lists);

        Assert.True(ok);
        Assert.True(lists.ZeroBytes >= 0);
        Assert.True(lists.FreeBytes >= 0);
        Assert.True(lists.ModifiedBytes >= 0);
        Assert.True(lists.StandbyBytes >= 0);
        Assert.True(lists.TotalBytes > 0);
    }
}