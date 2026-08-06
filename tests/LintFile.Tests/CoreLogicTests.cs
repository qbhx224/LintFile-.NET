using System.Globalization;
using LintFile.IO;
using Xunit;

namespace LintFile.Tests;

public class PathLogicTests
{
    [Theory]
    [InlineData("abc", "'abc'")]
    [InlineData("a'b", "'a'\\''b'")]
    [InlineData("'; rm -rf /; echo '", "''\\''; rm -rf /; echo '\\'''")]
    [InlineData("", "''")]
    public void EscapeShellArg(string input, string expected)
    {
        Assert.Equal(expected, PathLogic.EscapeShellArg(input));
    }

    [Fact]
    public void StripHiddenChar_removesZwj()
    {
        Assert.Equal("Android/data", PathLogic.StripHiddenChar("Android\u200D/data"));
        Assert.Equal("/sdcard/a.txt", PathLogic.StripHiddenChar("/sdcard/a.txt"));
    }

    [Fact]
    public void LockedSubtreeRoot_dataPackage()
    {
        Assert.Equal(
            "/storage/emulated/0/Android/data/com.example.app",
            PathLogic.LockedSubtreeRoot("/storage/emulated/0/Android/data/com.example.app/files/a.txt"));
    }

    [Fact]
    public void LockedSubtreeRoot_dataPackageExactDir()
    {
        Assert.Equal(
            "/storage/emulated/0/Android/data/com.example.app",
            PathLogic.LockedSubtreeRoot("/storage/emulated/0/Android/data/com.example.app"));
    }

    [Fact]
    public void LockedSubtreeRoot_obb()
    {
        Assert.Equal(
            "/storage/emulated/0/Android/obb",
            PathLogic.LockedSubtreeRoot("/storage/emulated/0/Android/obb/xxx.obb"));
    }

    [Fact]
    public void LockedSubtreeRoot_mediaIsNotLocked()
    {
        Assert.Null(PathLogic.LockedSubtreeRoot("/storage/emulated/0/Android/media/a.mp3"));
    }

    [Fact]
    public void LockedSubtreeRoot_nonAndroidIsNull()
    {
        Assert.Null(PathLogic.LockedSubtreeRoot("/sdcard/Download/a.txt"));
        Assert.Null(PathLogic.LockedSubtreeRoot("/storage/emulated/0/Android"));
    }
}

public class LsParsersTests
{
    [Fact]
    public void ParseStatSecondsToMillis_convertsSecondsToMillis()
    {
        Assert.Equal(1_785_820_297_000L, LsParsers.ParseStatSecondsToMillis("1785820297"));
    }

    [Fact]
    public void ParseStatSecondsToMillis_trimsWhitespace()
    {
        Assert.Equal(1_785_820_297_000L, LsParsers.ParseStatSecondsToMillis(" 1785820297 \n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-")]
    public void ParseStatSecondsToMillis_invalidReturnsZero(string input)
    {
        Assert.Equal(0L, LsParsers.ParseStatSecondsToMillis(input));
    }

    [Fact]
    public void ParseStatSize_parsesBytes()
    {
        Assert.Equal(3452L, LsParsers.ParseStatSize("3452"));
        Assert.Equal(0L, LsParsers.ParseStatSize(""));
        Assert.Equal(0L, LsParsers.ParseStatSize("abc"));
    }

    [Fact]
    public void ParseLsOutput_filtersDotEntriesAndEmpties()
    {
        Assert.Equal(new[] { "a", "b c" }, LsParsers.ParseLsOutput(".\n..\na\nb c"));
    }

    [Fact]
    public void ParseLsOutput_empty()
    {
        Assert.Empty(LsParsers.ParseLsOutput(""));
        Assert.Empty(LsParsers.ParseLsOutput(".\n..\n"));
    }

    [Fact]
    public void ParseLsOutput_singleFile()
    {
        Assert.Equal(new[] { "README.md" }, LsParsers.ParseLsOutput("README.md"));
    }

    [Fact]
    public void ParseLsLaLine_regularFile()
    {
        var expected = ParseLocal("2026-08-04 14:41", "yyyy-MM-dd HH:mm");
        var line = "-rw-rw---- 1 u0_a210 media_rw    2 2026-08-04 14:41 report.txt";
        var info = LsParsers.ParseLsLaLine(line);
        Assert.NotNull(info);
        Assert.Equal("report.txt", info.Name);
        Assert.Equal(2, info.Size);
        Assert.Equal(expected, info.LastModified);
        Assert.False(info.IsDirectory);
        Assert.True(info.IsFile);
    }

    [Fact]
    public void ParseLsLaLine_directory()
    {
        var line = "drwxrws--- 2 u0_a210 media_rw 3452 2026-08-04 14:41 subdir";
        var info = LsParsers.ParseLsLaLine(line);
        Assert.NotNull(info);
        Assert.True(info.IsDirectory);
        Assert.False(info.IsFile);
        Assert.Equal(3452L, info.Size);
        Assert.Equal("subdir", info.Name);
    }

    [Fact]
    public void ParseLsLaLine_nameWithSpaces()
    {
        var line = "-rw-rw---- 1 u0_a210 media_rw 2 2026-08-04 14:41 my file.txt";
        Assert.Equal("my file.txt", LsParsers.ParseLsLaLine(line)?.Name);
    }

    [Fact]
    public void ParseLsLaLine_hiddenAndOldFiles()
    {
        var old = ParseLocal("2020-01-01 10:30", "yyyy-MM-dd HH:mm");
        var hidden = LsParsers.ParseLsLaLine("-rw-rw---- 1 u0_a210 media_rw 0 2020-01-01 10:30 .hidden");
        Assert.NotNull(hidden);
        Assert.Equal(".hidden", hidden.Name);
        Assert.Equal(old, hidden.LastModified);
    }

    [Fact]
    public void ParseLsLaLine_yearOnlyFallback()
    {
        var expected = ParseLocal("2020-01-01", "yyyy-MM-dd");
        var info = LsParsers.ParseLsLaLine("-rw-rw---- 1 u0_a210 media_rw 0 2020-01-01 2020 legacy.txt");
        Assert.NotNull(info);
        Assert.Equal("legacy.txt", info.Name);
        Assert.Equal(expected, info.LastModified);
    }

    [Fact]
    public void ParseLsLaLine_symlinkNameTrimmed()
    {
        var info = LsParsers.ParseLsLaLine("lrwxrwxrwx 1 root root 6 2026-08-04 14:41 link -> report.txt");
        Assert.NotNull(info);
        Assert.Equal("link", info.Name);
        Assert.False(info.IsDirectory);
        Assert.False(info.IsFile);
    }

    [Fact]
    public void ParseLsLaOutput_skipsTotalAndDotEntries()
    {
        var raw = """
            total 11
            drwxrws--- 2 u0_a210 media_rw 3452 2026-08-04 14:41 .
            drwxrws--- 2 u0_a210 media_rw 3452 2026-08-04 14:41 ..
            -rw-rw---- 1 u0_a210 media_rw    3 2026-08-04 14:41 report.txt
            """;
        var infos = LsParsers.ParseLsLaOutput(raw);
        Assert.Single(infos);
        Assert.Equal("report.txt", infos[0].Name);
    }

    [Fact]
    public void ParseLsLaOutput_emptyDir()
    {
        Assert.Empty(LsParsers.ParseLsLaOutput("total 0"));
        Assert.Empty(LsParsers.ParseLsLaOutput(""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("total 11")]
    [InlineData("short line")]
    [InlineData("-rw-rw---- 1 u0_a210 media_rw abc 2026-08-04 14:41 x.txt")]
    public void ParseLsLaLine_invalidLines(string line)
    {
        Assert.Null(LsParsers.ParseLsLaLine(line));
    }

    private static long ParseLocal(string value, string format) =>
        new DateTimeOffset(
            DateTime.ParseExact(value, format, CultureInfo.InvariantCulture)).ToUnixTimeMilliseconds();
}

public class ShellCommandsTests
{
    [Fact]
    public void BuildDeleteCommand_matchesJavaFileSemantics()
    {
        var path = "/sdcard/Download/a'b";
        var arg = PathLogic.EscapeShellArg(path);
        Assert.Equal(
            $"[ -e {arg} ] && (rm -f {arg} || rmdir {arg}) && echo 1 || echo 0",
            ShellCommands.BuildDeleteCommand(path));
    }

    [Fact]
    public void BuildDeleteCommand_neverRecursive()
    {
        Assert.DoesNotContain("-rf", ShellCommands.BuildDeleteCommand("/sdcard/a"));
    }

    [Fact]
    public void BuildDeleteCommand_injectionSafe()
    {
        var cmd = ShellCommands.BuildDeleteCommand("/sdcard/';rm -rf /;");
        Assert.Contains("'\\'';rm", cmd);
        Assert.EndsWith("echo 1 || echo 0", cmd);
    }

    [Fact]
    public void BuildDeleteRecursivelyCommand_matches()
    {
        var path = "/sdcard/Download/target";
        var arg = PathLogic.EscapeShellArg(path);
        Assert.Equal($"[ -e {arg} ] && rm -rf {arg} && echo 1 || echo 0",
            ShellCommands.BuildDeleteRecursivelyCommand(path));
        Assert.Contains("rm -rf", ShellCommands.BuildDeleteRecursivelyCommand(path));
    }
}
