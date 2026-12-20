namespace LintFile.IO;

/// <summary>
/// Instance-scoped factory for applications and tests that need more than one
/// independent file configuration in the same process.
/// </summary>
public sealed class LintFileScope
{
    private readonly LintFileConfig _config;
    private readonly IPathPolicy _pathPolicy;
    private readonly Func<IShellExecutor> _shellExecutorFactory;
    private readonly Func<string, LintFile>? _safFileFactory;

    internal LintFileScope(
        LintFileConfig config,
        IPathPolicy pathPolicy,
        Func<IShellExecutor> shellExecutorFactory,
        Func<string, LintFile>? safFileFactory)
    {
        _config = config;
        _pathPolicy = pathPolicy;
        _shellExecutorFactory = shellExecutorFactory;
        _safFileFactory = safFileFactory;
    }

    public LintFile File(string path)
    {
        var normalized = _pathPolicy.Normalize(path);
        if (_config.IoModel == IoModel.Shizuku)
            return new ShizukuFile(normalized, _shellExecutorFactory(), _pathPolicy);
        if (_pathPolicy.IsSafDir(normalized))
        {
            if (_safFileFactory == null)
                throw new NotSupportedException("该路径需要 SAF 访问,但未注册 SafFileFactory");
            return _safFileFactory(normalized);
        }
        return new DefaultFile(normalized, _pathPolicy);
    }

    public LintFile File(LintFile directory, string child) =>
        File(PathLogic.JavaResolve(directory.Path, child));

    public Dictionary<string, LintFileInfo?> BatchStat(IEnumerable<string> paths)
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
}
