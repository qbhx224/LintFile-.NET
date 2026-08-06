// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using Java.Util.Concurrent;

namespace LintFile.IO.Android;

/// <summary>
/// 基于 Shizuku 进程的 shell 执行器(对应 Kotlin 版 AdbShellPublic + ShellExecutor)。
/// </summary>
public sealed class ShizukuShellExecutor : IShellExecutor
{
    public string DoCmdSync(string command) => AdbShellPublic.DoCmdSync(command);

    public IProcessHandle NewProcess(params string[] argv) => new ShizukuProcessHandle(ShizukuBridge.NewProcess(argv));
}

/// <summary>
/// 共享 shell 公共入口(对应 Kotlin 版 AdbShellPublic):
/// 双实例池,大文件传输占用一个 shell 时其他命令走另一个,避免排队阻塞。
/// </summary>
public static class AdbShellPublic
{
    private static readonly AdbShell DefaultKeepShell = new();
    private static readonly AdbShell SecondaryKeepShell = new();

    public static AdbShell GetDefaultInstance() =>
        DefaultKeepShell.IsIdle
            ? DefaultKeepShell
            : (SecondaryKeepShell.IsIdle ? SecondaryKeepShell : DefaultKeepShell);

    public static string DoCmdSync(string cmd) => GetDefaultInstance().DoCmdSync(cmd);

    public static string DoCmdSync(string cmd, long timeoutMs) => GetDefaultInstance().DoCmdSync(cmd, timeoutMs);

    public static void TryExit()
    {
        DefaultKeepShell.TryExit();
        SecondaryKeepShell.TryExit();
    }
}

/// <summary>
/// 共享 shell:一次启动 sh 进程,通过 endTag 协议同步收发命令。
/// 移植自 Kotlin 版 AdbShell。
/// </summary>
public sealed class AdbShell
{
    private const long LockTimeoutMs = 10_000;
    private const string EndTag = "|<<SH|";

    private IProcessHandle? _process;
    private Stream? _out;
    private StreamReader? _reader;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private volatile bool _idle = true;

    public bool IsIdle => _idle;

    public void TryExit()
    {
        try
        {
            _out?.Dispose();
            _reader?.Dispose();
        }
        catch
        {
        }
        try
        {
            _process?.Destroy();
        }
        catch
        {
        }
        _out = null;
        _reader = null;
        _process = null;
        _idle = true;
    }

    private void GetRuntimeShell()
    {
        if (_process != null) return;
        if (!_lock.Wait(TimeSpan.FromMilliseconds(LockTimeoutMs)))
            throw new ShellException("Cannot acquire shell init lock");
        try
        {
            if (_process != null) return;
            _process = new ShizukuProcessHandle(ShizukuBridge.NewProcess("sh"));
            _out = _process.OutputStream;
            _reader = new StreamReader(_process.InputStream, System.Text.Encoding.Default);
            DrainStderr(_process);
            // 注入附加 PATH(与 Kotlin 版 getShizukuProcess 的 export 行为一致)
            var env = ShizukuBridge.GetEnvPath();
            if (env != null)
            {
                _out.Write(System.Text.Encoding.Default.GetBytes("export " + env + "\n"));
                _out.Flush();
            }
        }
        catch (Exception)
        {
            TryExit();
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static void DrainStderr(IProcessHandle process)
    {
        var stderr = process.StderrStream;
        if (stderr == null) return;
        _ = Task.Run(() =>
        {
            try
            {
                stderr.CopyTo(Stream.Null);
            }
            catch
            {
            }
        });
    }

    /// <summary>
    /// 等待锁有上限,但绝不中断正在执行的命令:kill 共享 shell 会导致正在进行的传输损坏。
    /// 每条命令本身有 timeoutMs 超时兜底。
    /// </summary>
    public string DoCmdSync(string cmd, long timeoutMs = 30_000)
    {
        GetRuntimeShell();
        if (!_lock.Wait(TimeSpan.FromMilliseconds(LockTimeoutMs)))
            throw new ShellException("Shell is busy, another command is still running");
        try
        {
            _idle = false;
            _out!.Write(System.Text.Encoding.Default.GetBytes(cmd + "\n"));
            _out.Write(System.Text.Encoding.Default.GetBytes($"echo '{EndTag}'\n"));
            _out.Flush();

            var output = new System.Text.StringBuilder();
            var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(timeoutMs);
            while (true)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    TryExit();
                    throw new ShellException($"Shell command timed out after {timeoutMs}ms: {cmd}");
                }
                var lineTask = _reader!.ReadLineAsync();
                if (!lineTask.Wait(remaining))
                {
                    TryExit();
                    throw new ShellException($"Shell command timed out after {timeoutMs}ms: {cmd}");
                }
                var line = lineTask.Result;
                if (line == null)
                {
                    TryExit();
                    throw new ShellException("Shell process terminated unexpectedly");
                }
                if (line.Contains(EndTag, StringComparison.Ordinal)) break;
                output.Append(line).Append('\n');
            }
            var result = output.ToString();
            return result.Length > 0 ? result.Substring(0, result.Length - 1) : result;
        }
        finally
        {
            _lock.Release();
            _idle = true;
        }
    }
}

/// <summary>
/// 一次性 Shizuku 进程句柄,包装 java.lang.Process。
/// </summary>
internal sealed class ShizukuProcessHandle : IProcessHandle
{
    private readonly Java.Lang.Process _process;

    public ShizukuProcessHandle(Java.Lang.Process process)
    {
        _process = process;
        // .NET Android 将 java.io.InputStream/OutputStream 直接绑定为 System.IO.Stream
        // Java Process 流非空是平台契约,绑定类型可空,用 Stream.Null 兜底避免可空性警告
        InputStream = process.InputStream ?? Stream.Null;
        OutputStream = process.OutputStream ?? Stream.Null;
        var stderr = process.ErrorStream;
        StderrStream = stderr;
    }

    public Stream InputStream { get; }
    public Stream OutputStream { get; }
    public Stream? StderrStream { get; }

    public bool WaitFor(TimeSpan timeout)
    {
        // ShizukuRemoteProcess 未 override waitFor(long, TimeUnit):
        // java.lang.Process 默认实现会轮询 exitValue,对远程进程不可靠,
        // 必须使用其专有的 waitForTimeout(直接远程等待,返回是否已退出)
        if (_process is Rikka.Shizuku.ShizukuRemoteProcess remote)
            return remote.WaitForTimeout((long)timeout.TotalMilliseconds, TimeUnit.Milliseconds);
        return _process.WaitFor((long)timeout.TotalMilliseconds, TimeUnit.Milliseconds);
    }

    public int ExitValue => _process.ExitValue();

    public void Destroy() => _process.Destroy();

    public void Dispose()
    {
        try
        {
            Destroy();
        }
        finally
        {
            InputStream.Dispose();
            OutputStream.Dispose();
        }
    }
}
