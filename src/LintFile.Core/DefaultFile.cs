// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// java.io.File 语义的 System.IO 实现。
/// </summary>
public sealed class DefaultFile : LintFile
{
    public DefaultFile(string path) : base(path)
    {
    }

    internal DefaultFile(string path, IPathPolicy pathPolicy) : base(path, pathPolicy)
    {
    }

    public DefaultFile(LintFile file) : base(file)
    {
    }

    public DefaultFile(LintFile file, string child) : base(file, child)
    {
    }

    public override bool Exists() => File.Exists(Path) || Directory.Exists(Path);

    public override string GetParent() => PathLogic.JavaParent(Path) ?? string.Empty;

    public override LintFile GetParentFile() => new DefaultFile(GetParent());

    public override bool CanRead() => PathLogic.CanRead(Path);

    public override bool CanWrite()
    {
        try
        {
            if (Directory.Exists(Path))
                return (new DirectoryInfo(Path).Attributes & FileAttributes.ReadOnly) == 0;
            if (File.Exists(Path))
                return (new FileInfo(Path).Attributes & FileAttributes.ReadOnly) == 0;
            return false;
        }
        catch
        {
            return false;
        }
    }

    public override bool IsDirectory() => Directory.Exists(Path);

    public override bool IsFile() => File.Exists(Path);

    public override long LastModified()
    {
        try
        {
            var info = (FileSystemInfo?)null;
            if (File.Exists(Path)) info = new FileInfo(Path);
            else if (Directory.Exists(Path)) info = new DirectoryInfo(Path);
            return info == null ? 0 : ToUnixMillis(info.LastWriteTimeUtc);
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
            return File.Exists(Path) ? new FileInfo(Path).Length : 0;
        }
        catch
        {
            return 0;
        }
    }

    public override bool CreateNewFile()
    {
        if (Exists()) return false;
        try
        {
            using var fs = new FileStream(Path, FileMode.CreateNew, FileAccess.Write);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public override bool Delete() =>
        TryDelete(Path) || TryDelete(PathLogic.StripHiddenChar(Path));

    public override bool DeleteRecursively() =>
        TryDeleteRecursively(Path) || TryDeleteRecursively(PathLogic.StripHiddenChar(Path));

    public override string[] List() => ListEntries().Select(e => PathLogic.JavaFileName(e)).ToArray();

    public override string[] List(Func<string, bool> filter) =>
        ListEntries().Select(PathLogic.JavaFileName).Where(filter).ToArray();

    public override LintFile[] ListFiles() =>
        ListEntries().Select(e => new DefaultFile(e)).ToArray();

    public override LintFile[] ListFiles(Func<LintFile, bool> filter) =>
        ListFiles().Where(filter).ToArray();

    public override LintFileInfo[] ListFilesWithAttributes() =>
        ListEntries().Select(e =>
        {
            var isDir = Directory.Exists(e);
            var info = isDir
                ? (FileSystemInfo)new DirectoryInfo(e)
                : new FileInfo(e);
            return new LintFileInfo(
                Name: PathLogic.JavaFileName(e),
                Size: info is FileInfo fi ? fi.Length : 0,
                LastModified: ToUnixMillis(info.LastWriteTimeUtc),
                IsDirectory: isDir,
                IsFile: !isDir && File.Exists(e));
        }).ToArray();

    public override bool Mkdirs()
    {
        try
        {
            Directory.CreateDirectory(Path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public override bool RenameTo(string dest) =>
        TryRename(Path, dest) || TryRename(Path, PathLogic.StripHiddenChar(dest));

    private string[] ListEntries()
    {
        try
        {
            return Directory.Exists(Path)
                ? Directory.EnumerateFileSystemEntries(Path).ToArray()
                : Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) { File.Delete(path); return true; }
            if (Directory.Exists(path)) { Directory.Delete(path); return true; }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryDeleteRecursively(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return false;
            if (File.Exists(path)) File.Delete(path);
            else Directory.Delete(path, recursive: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryRename(string source, string dest)
    {
        if (source == dest) return true;
        try
        {
            if (File.Exists(source)) File.Move(source, dest, overwrite: false);
            else if (Directory.Exists(source)) Directory.Move(source, dest);
            else return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static long ToUnixMillis(DateTime utc) =>
        new DateTimeOffset(utc).ToUnixTimeMilliseconds();
}

