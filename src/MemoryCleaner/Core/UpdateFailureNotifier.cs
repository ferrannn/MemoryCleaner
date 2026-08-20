namespace MemoryCleaner.Core;

/// <summary>
/// 自动更新失败标记：自替换脚本在重启失败时会写一个标记文件到 exe 同目录
/// （&lt;exe&gt;.update-failed），本程序下次启动时检测到就弹窗告知用户。
///
/// 解决"更新假完成"盲区：此前失败只写 %TEMP% 日志，用户完全无感知；现在
/// 重启后第一次运行就知道上次更新没成功。
/// </summary>
internal static class UpdateFailureNotifier
{
    public static void NotifyIfPending()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            string marker = exe + ".update-failed";
            if (!File.Exists(marker)) return;

            string reason = SanitizeForDisplay(File.ReadAllText(marker));
            try { File.Delete(marker); } catch { } // 读取即清除，避免每次启动都弹

            System.Windows.Forms.MessageBox.Show(
                "上次自动更新失败，程序未能自动重启。\n\n"
                + $"原因：{(reason.Length == 0 ? "未知" : reason)}\n\n"
                + "可查看 %TEMP% 下 mc-update-fail-*.log 日志，或到发布页手动下载。",
                "更新失败",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Warning);
        }
        catch
        {
            // 提示失败不致命，绝不能阻塞启动
        }
    }

    /// <summary>
    /// 标记文件内容来自脚本生成的异常消息，本机低权限用户也可在可写目录预置此文件
    /// 伪造文案。虽无代码执行风险（仅社交工程），仍做清洗：剥离控制字符（防伪造
    /// 换行/转义）并截断长度，避免弹窗被垃圾信息撑爆。
    /// </summary>
    private static string SanitizeForDisplay(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsControl(c)) sb.Append(' ');
            else sb.Append(c);
        }
        const int maxLen = 200;
        string cleaned = sb.ToString().Trim();
        return cleaned.Length > maxLen ? cleaned[..maxLen] + "…" : cleaned;
    }
}