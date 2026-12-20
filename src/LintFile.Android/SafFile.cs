// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using Androidx.Documentfile.Provider;

namespace LintFile.IO.Android;

/// <summary>
/// SAF(Storage Access Framework)文件实现,移植自 Kotlin 版 StorageAccessFrameworkFile。
/// </summary>
public sealed class SafFile : LintFile
{
    private readonly DocumentFile? _documentFile;

    public SafFile(string path) : base(path)
    {
        _documentFile = DocumentFile.FromTreeUri(LintFileAndroid.Context!, SafUri.DocumentReallyUri(path, hide: false));
    }

    public SafFile(LintFile file) : base(file)
    {
        _documentFile = DocumentFile.FromTreeUri(LintFileAndroid.Context!, SafUri.DocumentReallyUri(Path, hide: false));
    }

    public SafFile(LintFile file, string child) : base(file, child)
    {
        _documentFile = DocumentFile.FromTreeUri(LintFileAndroid.Context!, SafUri.DocumentReallyUri(Path, hide: false));
    }

    private string RealPath => PathLogic.StripHiddenChar(Path);

    public override bool Exists() => _documentFile?.Exists() ?? false;

    public override string GetParent() => PathLogic.JavaParent(RealPath) ?? string.Empty;

    public override LintFile GetParentFile() => new SafFile(GetParent());

    public override bool CanRead() => _documentFile?.CanRead() ?? false;

    public override bool CanWrite() => _documentFile?.CanWrite() ?? false;

    public override bool IsDirectory() => _documentFile?.IsDirectory ?? false;

    public override bool IsFile() => _documentFile?.IsFile ?? false;

    public override long LastModified() => _documentFile?.LastModified() ?? 0;

    public override long Length() => _documentFile?.Length() ?? 0;

    public override bool CreateNewFile()
    {
        if (Exists()) return true;
        var parentFile = (SafFile)GetParentFile();
        if (!parentFile.Exists())
            throw new FileNotFoundException($"No such file or directory: {parentFile.Path}");
        return parentFile._documentFile?.CreateFile("*/*", Name) != null;
    }

    public override bool Delete() => _documentFile?.Delete() ?? false;

    // DocumentsProvider 的 deleteDocument 对目录递归删除整个子树
    public override bool DeleteRecursively() => _documentFile?.Delete() ?? false;

    public override string[] List() =>
        _documentFile?.ListFiles()
            .Select(f => f.Name ?? string.Empty)
            .ToArray() ?? Array.Empty<string>();

    public override string[] List(Func<string, bool> filter) =>
        List().Where(filter).ToArray();

    public override LintFile[] ListFiles() =>
        _documentFile?.ListFiles()
            .Select(f => new SafFile(PathLogic.JavaResolve(RealPath, f.Name ?? string.Empty)))
            .ToArray() ?? Array.Empty<LintFile>();

    public override LintFile[] ListFiles(Func<LintFile, bool> filter) =>
        ListFiles().Where(filter).ToArray();

    public override LintFileInfo[] ListFilesWithAttributes() =>
        _documentFile?.ListFiles()
            .Select(f => new LintFileInfo(
                Name: f.Name ?? string.Empty,
                Size: f.Length(),
                LastModified: f.LastModified(),
                IsDirectory: f.IsDirectory,
                IsFile: f.IsFile))
            .ToArray() ?? Array.Empty<LintFileInfo>();

    public override bool Mkdirs()
    {
        if (Exists()) return true;
        var childPath = SafUri.PrimaryChildPath(Path);
        if (childPath.Length == 0) return true;

        var current = SafUri.AuthorityRootPath(Path);
        foreach (var name in childPath.TrimStart('/').Split('/'))
        {
            if (name.Length == 0) continue;
            current = PathLogic.JavaResolve(current, name);
            var safFile = new SafFile(current);
            if (!safFile.Exists())
            {
                var parentDoc = new SafFile(PathLogic.JavaParent(current) ?? string.Empty)._documentFile;
                if (parentDoc?.CreateDirectory(name) == null)
                    throw new FileNotFoundException($"Cannot write to file {Path}");
            }
        }
        return new SafFile(current).Exists();
    }

    public override bool RenameTo(string dest) =>
        _documentFile?.RenameTo(PathLogic.JavaFileName(dest)) ?? false;

    public override Stream OpenInputStream()
    {
        var context = LintFileAndroid.Context
            ?? throw new IOException("LintFile is not initialized");
        var stream = context.ContentResolver?.OpenInputStream(SafUri.DocumentReallyUri(Path));
        return stream ?? throw new FileNotFoundException($"No such file or directory: {Path}");
    }

    public override Stream OpenOutputStream()
    {
        var context = LintFileAndroid.Context
            ?? throw new IOException("LintFile is not initialized");
        if (!Exists())
        {
            if (GetParentFile() is not SafFile parent || !parent.Exists())
                throw new FileNotFoundException($"No such file or directory: {GetParent()}");
            if (parent._documentFile?.CreateFile("application/octet-stream", Name) == null)
                throw new FileNotFoundException($"Cannot create file: {Path}");
        }
        var stream = context.ContentResolver?.OpenOutputStream(SafUri.DocumentReallyUri(Path), "rwt");
        return stream ?? throw new FileNotFoundException($"No such file or directory: {Path}");
    }
}
