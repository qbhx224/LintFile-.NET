// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// 基于 shell 命令的文件实现(对应 Kotlin 版 ShizukuFile)。
/// 命令逻辑与平台无关,执行器可注入:Android 接 Shizuku,桌面可接 ProcessStartInfo。
/// </summary>
public class ShizukuFile : LintFile
{
    private const long ProcessWaitTimeoutMs = 5 * 60 * 1000L;

    private readonly IShellExecutor _executor;

    public ShizukuFile(string path) : base(path)
    {
        _executor = ResolveExecutor();
    }

    public ShizukuFile(string path, IShellExecutor executor) : base(path)
    {
        _executor = executor;
    }

    internal ShizukuFile(string path, IShellExecutor executor, IPathPolicy pathPolicy) : base(path, pathPolicy)
    {
        _executor = executor;
    }

    public ShizukuFile(LintFile file) : base(file)
    {
        _executor = ResolveExecutor();
    }

    public ShizukuFile(LintFile file, string child) : base(file, child)
    {
        _executor = ResolveExecutor();
    }

    private static IShellExecutor ResolveExecutor() => LintFileConfiguration.ShellExecutorFactory();

    // 注意:不能剥离零宽连接符!伪装路径是绕过 FUSE 对 /Android/data 拦截的关键。
    private string SafeArg(string value) => PathLogic.EscapeShellArg(value);

    private bool CmdBool(string cmd)
    {
        try
        {
            return _executor.DoCmdSync(cmd) == "1";
        }
        catch (ShellException)
        {
            return false;
        }
    }

    public override bool Exists() => CmdBool($"[ -e {SafeArg(Path)} ] && echo 1 || echo 0");

    public override string GetParent() => PathLogic.JavaParent(PathLogic.StripHiddenChar(Path)) ?? string.Empty;

    public override LintFile GetParentFile() => new ShizukuFile(GetParent());

    public override bool CanRead() => CmdBool($"[ -r {SafeArg(Path)} ] && echo 1 || echo 0");

    public override bool CanWrite() => CmdBool($"[ -w {SafeArg(Path)} ] && echo 1 || echo 0");

    public override bool IsDirectory() => CmdBool($"[ -d {SafeArg(Path)} ] && echo 1 || echo 0");

    public override bool IsFile() => CmdBool($"[ -f {SafeArg(Path)} ] && echo 1 || echo 0");

    public override long LastModified()
    {
        try
        {
            return LsParsers.ParseStatSecondsToMillis(_executor.DoCmdSync($"stat -c '%Y' {SafeArg(Path)}"));
        }
        catch
        {
            return 0;
        }
    }

    public override long Length()
    {
        try
        {
            return LsParsers.ParseStatSize(_executor.DoCmdSync($"stat -c '%s' {SafeArg(Path)}"));
        }
        catch
        {
            return 0;
        }
    }

    public override bool CreateNewFile() =>
        CmdBool($"[ ! -e {SafeArg(Path)} ] && echo -n > {SafeArg(Path)} && echo 1 || echo 0");

    public override bool Delete() => CmdBool(ShellCommands.BuildDeleteCommand(Path));

    public override bool DeleteRecursively() => CmdBool(ShellCommands.BuildDeleteRecursivelyCommand(Path));

    public override string[] List()
    {
        if (!IsDirectory()) return Array.Empty<string>();
        try
        {
            return LsParsers.ParseLsOutput(_executor.DoCmdSync($"ls -a {SafeArg(Path)}"));
        }
        catch (ShellException)
        {
            return Array.Empty<string>();
        }
    }

    public override string[] List(Func<string, bool> filter) =>
        List().Where(filter).ToArray();

    public override LintFile[] ListFiles() =>
        List().Select(name => new ShizukuFile(PathLogic.JavaResolve(Path, name)))
            .ToArray();

    public override LintFile[] ListFiles(Func<LintFile, bool> filter) =>
        ListFiles().Where(filter).ToArray();

    public override LintFileInfo[] ListFilesWithAttributes()
    {
        if (!IsDirectory()) return Array.Empty<LintFileInfo>();
        // 一次 shell 调用返回整目录条目,避免逐文件 stat 的串行往返
        try
        {
            return LsParsers.ParseLsLaOutput(_executor.DoCmdSync($"ls -la {SafeArg(Path)}"));
        }
        catch (ShellException)
        {
            return Array.Empty<LintFileInfo>();
        }
    }

    public override bool Mkdirs() => CmdBool($"mkdir -p {SafeArg(Path)} && echo 1 || echo 0");

    public override bool RenameTo(string dest) =>
        CmdBool($"mv -f {SafeArg(Path)} {SafeArg(PathLogic.StripHiddenChar(dest))} && echo 1 || echo 0");

    /// <summary>
    /// 清空文件内容。
    /// </summary>
    public bool Clear() => CmdBool($"(echo -n > {SafeArg(Path)}) && echo 1 || echo 0");

    public override Stream OpenInputStream()
    {
        if (IsDirectory() || !CanRead())
            throw new FileNotFoundException($"No such file or directory: {Path}");
        // path 原样传入 argv(保留零宽连接符伪装路径,shell 下同样可绕过 FUSE 拦截)
        IProcessHandle process;
        try
        {
            process = _executor.NewProcess("cat", Path);
        }
        catch (IOException e)
        {
            throw new FileNotFoundException($"Cannot open file: {Path}", e);
        }
        DrainStderr(process);
        return new ReadOnlyProcessStream(process, Path);
    }

    public override Stream OpenOutputStream()
    {
        if (IsDirectory()) throw new FileNotFoundException($"{Path} is not a file but a directory");
        if (!Exists() && !CreateNewFile())
            throw new FileNotFoundException($"Cannot create file {Path}");
        // exec 让 cat 取代 sh,信号与退出码语义更清晰
        var cmd = "exec cat > " + PathLogic.EscapeShellArg(Path);
        IProcessHandle process;
        try
        {
            process = _executor.NewProcess("sh", "-c", cmd);
        }
        catch (IOException e)
        {
            throw new FileNotFoundException($"Cannot open file for writing: {Path}", e);
        }
        DrainStderr(process);
        return new WriteOnlyProcessStream(process, Path);
    }

    /// <summary>
    /// 等待远程进程结束并校验退出码,失败时抛出明确错误,避免静默数据丢失。
    /// </summary>
    private static void FinishProcess(IProcessHandle process, string path, bool isRead)
    {
        var action = isRead ? "read" : "write";
        var finished = process.WaitFor(TimeSpan.FromMilliseconds(ProcessWaitTimeoutMs));
        if (!finished)
        {
            process.Destroy();
            throw new FileNotFoundException($"Timeout while {action} file: {path}");
        }
        int exitCode;
        try
        {
            exitCode = process.ExitValue;
        }
        catch (Exception e)
        {
            // 个别实现 WaitFor 返回 true 后 ExitValue 仍可能短暂失败,兜底处理
            process.Destroy();
            throw new FileNotFoundException($"Cannot {action} file: {path} (process still running)", e);
        }
        if (exitCode != 0)
            throw new FileNotFoundException($"Cannot {action} file: {path} (exit {exitCode})");
    }

    /// <summary>
    /// 后台排空 stderr,防止错误输出积压堵塞管道。
    /// </summary>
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
                // 流已关闭等正常情况,忽略
            }
        });
    }

    private sealed class ReadOnlyProcessStream : Stream
    {
        private readonly IProcessHandle _process;
        private readonly Stream _raw;
        private readonly string _path;
        private bool _closed;

        public ReadOnlyProcessStream(IProcessHandle process, string path)
        {
            _process = process;
            _raw = process.InputStream;
            _path = path;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            _raw.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _raw.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _raw.ReadAsync(buffer, cancellationToken);

        public override int ReadByte() => _raw.ReadByte();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                try
                {
                    _raw.Dispose();
                    FinishProcess(_process, _path, isRead: true);
                }
                finally
                {
                    _process.Destroy();
                    _process.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }

    private sealed class WriteOnlyProcessStream : Stream
    {
        private readonly IProcessHandle _process;
        private readonly Stream _raw;
        private readonly string _path;
        private bool _closed;

        public WriteOnlyProcessStream(IProcessHandle process, string path)
        {
            _process = process;
            _raw = process.OutputStream;
            _path = path;
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) =>
            _raw.Write(buffer, offset, count);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _raw.WriteAsync(buffer, offset, count, cancellationToken);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            _raw.WriteAsync(buffer, cancellationToken);

        public override void WriteByte(byte value) => _raw.WriteByte(value);

        public override void Flush() => _raw.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                try
                {
                    // 关闭 stdin 触发 EOF,cat 结束并落盘
                    _raw.Dispose();
                    FinishProcess(_process, _path, isRead: false);
                }
                finally
                {
                    _process.Destroy();
                    _process.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
