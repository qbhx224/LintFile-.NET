using LintFile.IO;
using Xunit;

namespace LintFile.Tests;

/// <summary>
/// 按命令前缀返回预置结果的 Fake 执行器,用于验证 ShizukuFile 的命令构建逻辑。
/// </summary>
public sealed class FakeShellExecutor : IShellExecutor
{
    public readonly List<string> Executed = new();

    public string? ExistsResult { get; set; }
    public string? StatResult { get; set; }
    public string? LsResult { get; set; }
    public string? LsLaResult { get; set; }
    public string? GeneralResult { get; set; } = "1";

    public string DoCmdSync(string command)
    {
        Executed.Add(command);
        if (command.StartsWith("[ -e ", StringComparison.Ordinal)) return ExistsResult ?? "1";
        if (command.StartsWith("stat -c '%Y'", StringComparison.Ordinal)) return StatResult ?? "0";
        if (command.StartsWith("stat -c '%s'", StringComparison.Ordinal)) return StatResult ?? "0";
        if (command.StartsWith("ls -a ", StringComparison.Ordinal)) return LsResult ?? "";
        if (command.StartsWith("ls -la ", StringComparison.Ordinal)) return LsLaResult ?? "";
        return GeneralResult ?? "1";
    }

    public IProcessHandle NewProcess(params string[] argv) =>
        throw new NotSupportedException("测试未使用");

    public sealed class Handle : IProcessHandle
    {
        public Stream InputStream => throw new NotSupportedException();
        public Stream OutputStream => throw new NotSupportedException();
        public Stream? StderrStream => null;
        public bool WaitFor(TimeSpan timeout) => true;
        public int ExitValue => 0;
        public void Destroy()
        {
        }

        public void Dispose()
        {
        }
    }
}

public class ShizukuFileLogicTests : IDisposable
{
    private readonly FakeShellExecutor _executor = new();
    private readonly ShizukuFile _file;

    public ShizukuFileLogicTests()
    {
        LintFileConfiguration.Init(shellExecutorFactory: () => _executor);
        _file = new ShizukuFile("/sdcard/Android/data/com.example.app/files", _executor);
    }

    public void Dispose() => LintFileConfiguration.Destroy();

    [Fact]
    public void Exists_usesZeroWidthPreservingArg()
    {
        var path = "/sdcard/Android\u200D/data/x";
        var f = new ShizukuFile(path, _executor);
        f.Exists();
        Assert.Contains("[ -e '", _executor.Executed[0]);
        Assert.Contains("\u200D", _executor.Executed[0]);
    }

    [Fact]
    public void LastModified_parsesSecondsToMillis()
    {
        _executor.StatResult = "1785820297";
        Assert.Equal(1_785_820_297_000L, _file.LastModified());
    }

    [Fact]
    public void LastModified_failureReturnsZero()
    {
        _executor.StatResult = "abc";
        Assert.Equal(0L, _file.LastModified());
    }

    [Fact]
    public void List_parsesAndFiltersDotEntries()
    {
        _executor.LsResult = ".\n..\na\nb c";
        Assert.Equal(new[] { "a", "b c" }, _file.List());
    }

    [Fact]
    public void ListFilesWithAttributes_batchParses()
    {
        _executor.LsLaResult = "total 1\n-rw-rw---- 1 u0_a210 media_rw 2 2026-08-04 14:41 report.txt";
        var infos = _file.ListFilesWithAttributes();
        Assert.Single(infos);
        Assert.Equal("report.txt", infos[0].Name);
        Assert.Equal(2L, infos[0].Size);
    }

    [Fact]
    public void Delete_usesJavaFileSemantics()
    {
        _file.Delete();
        Assert.Equal(
            "[ -e '/sdcard/Android/data/com.example.app/files' ] && (rm -f '/sdcard/Android/data/com.example.app/files' || rmdir '/sdcard/Android/data/com.example.app/files') && echo 1 || echo 0",
            _executor.Executed[0]);
    }

    [Fact]
    public void RenameTo_stripsHiddenCharOnDest()
    {
        _file.RenameTo("/sdcard/Android\u200D/data/new");
        Assert.Contains("'/sdcard/Android/data/new'", _executor.Executed[0]);
    }
}

public class DefaultFileTests : IDisposable
{
    private readonly string _root;

    public DefaultFileTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "lintfile-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public void RoundTrip_createWriteReadDelete()
    {
        var f = new DefaultFile(Path.Combine(_root, "a.txt"));
        Assert.True(f.CreateNewFile());
        Assert.False(f.CreateNewFile());
        Assert.True(f.Exists());
        Assert.True(f.IsFile());

        using (var s = f.OpenOutputStream())
        using (var w = new StreamWriter(s))
            w.Write("hello lintfile");

        Assert.Equal("hello lintfile".Length, f.Length());

        using (var s = f.OpenInputStream())
        using (var r = new StreamReader(s))
            Assert.Equal("hello lintfile", r.ReadToEnd());

        Assert.True(f.Delete());
        Assert.False(f.Exists());
    }

    [Fact]
    public void MkdirsAndList()
    {
        var dir = new DefaultFile(Path.Combine(_root, "sub", "deep"));
        Assert.True(dir.Mkdirs());
        Assert.True(dir.IsDirectory());

        var sub = new DefaultFile(dir, "x.txt");
        Assert.True(sub.CreateNewFile());

        var names = dir.List();
        Assert.Contains("x.txt", names);

        var attrs = dir.ListFilesWithAttributes();
        var info = Assert.Single(attrs);
        Assert.Equal("x.txt", info.Name);
        Assert.True(info.IsFile);
        Assert.Equal(0L, info.Size);
    }

    [Fact]
    public void DeleteRecursively_removesTree()
    {
        var root = new DefaultFile(Path.Combine(_root, "tree"));
        Assert.True(root.Mkdirs());
        Assert.True(new DefaultFile(root, "1.txt").CreateNewFile());
        Assert.True(new DefaultFile(root, "nested").Mkdirs());

        Assert.True(root.DeleteRecursively());
        Assert.False(root.Exists());
    }

    [Fact]
    public void Delete_emptySemantics_matchesJavaFile()
    {
        var dir = new DefaultFile(Path.Combine(_root, "nonempty"));
        Assert.True(dir.Mkdirs());
        Assert.True(new DefaultFile(dir, "f.txt").CreateNewFile());

        Assert.False(dir.Delete());
        Assert.True(dir.Exists());
    }

    [Fact]
    public void Equals_comparesByPath()
    {
        var a = new DefaultFile("/sdcard/x/a.txt");
        var b = new DefaultFile("/sdcard/x/a.txt");
        var c = new DefaultFile("/sdcard/x/b.txt");
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
    }
}
