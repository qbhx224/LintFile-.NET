// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// LintFile 工厂,对应 Kotlin 版的 file() 顶层扩展函数。
/// 根据当前 IoModel 与路径策略自动创建合适的实现。
/// </summary>
public static class LintFiles
{
    public static LintFile File(string path) =>
        LintFileConfiguration.Config.IoModel switch
        {
            IoModel.Shizuku => new ShizukuFile(path),
            _ => CreateUserFile(path)
        };

    public static LintFile File(LintFile file) =>
        LintFileConfiguration.Config.IoModel switch
        {
            IoModel.Shizuku => new ShizukuFile(file),
            _ => CreateUserFile(file.Path)
        };

    public static LintFile File(LintFile dir, string child) =>
        LintFileConfiguration.Config.IoModel switch
        {
            IoModel.Shizuku => new ShizukuFile(dir, child),
            _ => CreateUserFile(PathLogic.JavaResolve(dir.Path, LintFileConfiguration.PathPolicy.Normalize(child)))
        };

    public static Dictionary<string, LintFileInfo?> BatchStat(IEnumerable<string> paths)
    {
        var result = new Dictionary<string, LintFileInfo?>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var f = File(path);
            result[path] = f.Exists()
                ? new LintFileInfo(f.Name, f.Length(), f.LastModified(), f.IsDirectory(), f.IsFile())
                : null;
        }
        return result;
    }

    private static LintFile CreateUserFile(string path)
    {
        var safFactory = LintFileConfiguration.SafFileFactory;
        if (LintFileConfiguration.PathPolicy.IsSafDir(path))
        {
            if (safFactory == null)
                throw new NotSupportedException("该路径需要 SAF 访问,但未注册 SafFileFactory(Android 端 init 时会自动注册)");
            return safFactory(path);
        }
        return new DefaultFile(path);
    }
}
