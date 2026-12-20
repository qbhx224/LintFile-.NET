// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// 文件操作抽象基类,API 语义与 java.io.File 对齐。
/// </summary>
public abstract class LintFile : IEquatable<LintFile>, IComparable<LintFile>
{
    /// <summary>
    /// 规范化后的真实路径(不含零宽连接符,由路径策略决定)。
    /// </summary>
    private readonly string _path;

    protected LintFile(string path)
    {
        _path = LintFileConfiguration.PathPolicy.Normalize(path);
    }

    protected LintFile(string path, IPathPolicy pathPolicy)
    {
        _path = pathPolicy.Normalize(path);
    }

    protected LintFile(LintFile file)
    {
        _path = file._path;
    }

    protected LintFile(LintFile file, string child)
    {
        var normalizedChild = LintFileConfiguration.PathPolicy.Normalize(child);
        _path = PathLogic.JavaResolve(file._path, normalizedChild);
    }

    public string Path => _path;

    public string Name => PathLogic.JavaFileName(_path);

    public abstract bool Exists();
    public abstract string GetParent();
    public abstract LintFile GetParentFile();
    public abstract bool CanRead();
    public abstract bool CanWrite();
    public abstract bool IsDirectory();
    public abstract bool IsFile();

    /// <summary>
    /// 文件最后修改时间,单位毫秒(与 java.io.File.LastModified 语义一致)。
    /// 文件不存在或获取失败时返回 0。
    /// </summary>
    public abstract long LastModified();

    /// <summary>
    /// 文件大小,单位字节。文件不存在或获取失败时返回 0。
    /// </summary>
    public abstract long Length();

    /// <exception cref="IOException">创建失败</exception>
    public abstract bool CreateNewFile();

    /// <summary>
    /// 与 java.io.File.Delete 语义一致:仅删除文件或空目录。
    /// </summary>
    public abstract bool Delete();

    /// <summary>
    /// 递归删除文件或整个目录树。调用前请确保目标正确,谨慎使用。
    /// </summary>
    public abstract bool DeleteRecursively();

    public abstract string[] List();
    public abstract string[] List(Func<string, bool> filter);
    public abstract LintFile[] ListFiles();
    public abstract LintFile[] ListFiles(Func<LintFile, bool> filter);

    /// <summary>
    /// 一次性批量获取所有子项的名称、大小、修改时间与类型。
    /// 遍历大目录时性能远优于逐项调用 IsDirectory/Length/LastModified。
    /// </summary>
    public abstract LintFileInfo[] ListFilesWithAttributes();

    public abstract bool Mkdirs();
    public abstract bool RenameTo(string dest);

    public bool RenameTo(LintFile dest) => RenameTo(dest.Path);

    public byte[] ReadBytes()
    {
        using var input = OpenInputStream();
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    public void WriteBytes(byte[] bytes)
    {
        using var output = OpenOutputStream();
        output.Write(bytes, 0, bytes.Length);
    }

    public string ReadText(System.Text.Encoding? encoding = null) =>
        (encoding ?? System.Text.Encoding.UTF8).GetString(ReadBytes());

    public void WriteText(string text, System.Text.Encoding? encoding = null) =>
        WriteBytes((encoding ?? System.Text.Encoding.UTF8).GetBytes(text));

    /// <summary>
    /// 打开输入流,读取完成后调用方负责关闭。
    /// </summary>
    /// <exception cref="IOException">文件不存在或无法打开</exception>
    public virtual Stream OpenInputStream()
    {
        try
        {
            return new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (FileNotFoundException)
        {
            throw;
        }
        catch (IOException e)
        {
            throw new FileNotFoundException("No such file or directory: " + _path, e);
        }
    }

    /// <summary>
    /// 打开输出流,写入完成后调用方负责关闭。
    /// </summary>
    /// <exception cref="IOException">文件不存在或无法打开</exception>
    public virtual Stream OpenOutputStream()
    {
        try
        {
            // Match Kotlin FileOutputStream semantics and replace the previous contents.
            return new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None);
        }
        catch (IOException e)
        {
            throw new FileNotFoundException("Cannot open file: " + _path, e);
        }
    }

    public int CompareTo(LintFile? other) =>
        other is null ? 1 : string.CompareOrdinal(_path, other._path);

    public bool Equals(LintFile? other) =>
        other is not null && string.Equals(_path, other._path, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as LintFile);

    public override int GetHashCode() => _path.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => _path;
}
