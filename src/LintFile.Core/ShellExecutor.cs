// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// shell 命令执行器。Android 端接 Shizuku,桌面端可接 ProcessStartInfo(adb/本地 shell)。
/// </summary>
public interface IShellExecutor
{
    /// <summary>
    /// 同步执行命令并返回 trim 后的 stdout。执行失败抛 <see cref="ShellException"/>。
    /// </summary>
    string DoCmdSync(string command);

    /// <summary>
    /// 以 argv 方式启动一次性远程进程,用于流式读写(避免参数转义问题)。
    /// </summary>
    IProcessHandle NewProcess(params string[] argv);
}

/// <summary>
/// 远程进程句柄(对应 ShizukuRemoteProcess / System.Diagnostics.Process)。
/// </summary>
public interface IProcessHandle : IDisposable
{
    Stream InputStream { get; }
    Stream OutputStream { get; }
    Stream? StderrStream { get; }

    /// <summary>
    /// 等待进程结束,返回是否在超时内结束。
    /// </summary>
    bool WaitFor(TimeSpan timeout);

    /// <summary>
    /// 进程退出码,仅在 WaitFor 返回 true 后有效。
    /// </summary>
    int ExitValue { get; }

    void Destroy();
}
