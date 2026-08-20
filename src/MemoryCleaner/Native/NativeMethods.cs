using System.Runtime.InteropServices;

namespace MemoryCleaner.Native;

/// <summary>
/// 所有 Win32 / Ntdll P/Invoke 声明集中在此。
/// 仅做声明，不含业务逻辑。
/// </summary>
internal static class NativeMethods
{
    // ---------- 进程访问权限 ----------
    internal const uint PROCESS_QUERY_INFORMATION = 0x0400;
    internal const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    internal const uint PROCESS_SET_QUOTA = 0x0100;
    internal const uint PROCESS_TERMINATE = 0x0001;
    internal const uint PROCESS_VM_READ = 0x0010;

    // ---------- 令牌特权 ----------
    internal const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    internal const uint TOKEN_QUERY = 0x0008;
    internal const uint SE_PRIVILEGE_ENABLED = 0x00000002;

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr GetCurrentProcess();

    // ---------- 工作集清理 ----------
    [DllImport("psapi.dll", SetLastError = true)]
    internal static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    // ---------- 内存状态 ----------
    [StructLayout(LayoutKind.Sequential)]
    internal struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;          // 0-100 占用百分比
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    // ---------- 进程内存信息（工作集大小）----------
    [StructLayout(LayoutKind.Sequential)]
    internal struct PROCESS_MEMORY_COUNTERS
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
    }

    [DllImport("psapi.dll", SetLastError = true)]
    internal static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS ppsmemCounters, uint cb);

    // ---------- 特权提升（系统缓存清理需要）----------
    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges,
        ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

    [StructLayout(LayoutKind.Sequential)]
    internal struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LUID_AND_ATTRIBUTES
    {
        public LUID Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID_AND_ATTRIBUTES Privileges;
    }

    // ---------- 进程信息枚举（一次调用拿全部进程工作集，替代逐进程 OpenProcess） ----------
    internal const int SystemProcessInformation = 5;

    [StructLayout(LayoutKind.Sequential)]
    internal struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [DllImport("ntdll.dll")]
    internal static extern int NtQuerySystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength, out int ReturnLength);

    // ---------- 系统缓存 / 待机列表清理 ----------
    // SystemMemoryListInformation = 0x50
    internal enum SYSTEM_INFORMATION_CLASS
    {
        SystemFileCacheInformationEx = 0x51,
        SystemMemoryListInformation = 0x50,
    }

    /// <summary>
    /// SYSTEM_FILECACHE_INFORMATION。x64 下 SIZE_T 为 8 字节、ULONG 为 4 字节，
    /// PageFaultCount 后有 4 字节对齐填充，整体 64 字节——必须与内核一致，
    /// 否则 NtSetSystemInformation 会以 STATUS_INFO_LENGTH_MISMATCH 失败。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SYSTEM_FILECACHE_INFORMATION
    {
        internal nuint CurrentSize;
        internal nuint PeakSize;
        internal uint PageFaultCount;
        internal nuint MinimumWorkingSet;
        internal nuint MaximumWorkingSet;
        internal nuint CurrentSizeIncludingTransitionInPages;
        internal nuint PeakSizeIncludingTransitionInPages;
        internal uint TransitionRePurposeCount;
        internal uint Flags;
    }

    // MemoryList 子命令
    internal enum MEMORY_LIST_COMMAND
    {
        MemoryCaptureAccessedBits = 0,
        MemoryCaptureAndResetAccessedBits = 1,
        MemoryEmptyWorkingSets = 2,
        MemoryFlushModifiedList = 3,
        MemoryPurgeStandbyList = 4,
        MemoryPurgeLowPriorityStandbyList = 5,
    }

    [DllImport("ntdll.dll", SetLastError = true)]
    internal static extern int NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength);

    // ---------- 用户忙碌状态（全屏 / 演示模式检测） ----------
    internal enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1,             // 屏保运行或已锁屏
        QUNS_BUSY = 2,                    // 有全屏程序在运行
        QUNS_RUNNING_D3D_FULL_SCREEN = 3, // D3D 独占全屏（多数游戏）
        QUNS_PRESENTATION_MODE = 4,       // 用户开启了演示模式
        QUNS_ACCEPTS_NOTIFICATIONS = 5,   // 空闲，可打扰
        QUNS_QUIET_TIME = 6,              // 安静时间
        QUNS_APP = 7,                     // 全屏的商店应用（Win8+）
    }

    [DllImport("shell32.dll")]
    internal static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    // ---------- 全局热键 ----------
    internal const uint MOD_ALT = 0x0001;
    internal const uint MOD_CONTROL = 0x0002;
    internal const uint MOD_SHIFT = 0x0004;
    internal const uint MOD_WIN = 0x0008;
    internal const uint MOD_NOREPEAT = 0x4000; // 按住不放只触发一次
    internal const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ---------- 是否管理员 ----------
    [DllImport("shell32.dll")]
    internal static extern bool IsUserAnAdmin();

    // ---------- DPI（Win10 1607+，托盘图标缩放用） ----------
    [DllImport("user32.dll")]
    internal static extern int GetDpiForSystem();
}
