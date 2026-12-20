// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// 全局配置与依赖注入入口。
/// Android 端初始化时注入完整的 <see cref="IPathPolicy"/>、Shizuku executor 与 SAF 工厂。
/// </summary>
public static class LintFileConfiguration
{
    private static readonly object Sync = new();

    public static LintFileConfig Config { get; private set; } = new();

    public static IPathPolicy PathPolicy { get; private set; } = CorePathPolicy.Instance;

    public static Func<IShellExecutor> ShellExecutorFactory { get; private set; } = () =>
        throw new InvalidOperationException(
            "Shizuku 模式需要先配置 ShellExecutorFactory(Android 端 init 时会自动设置)");

    /// <summary>
    /// 路径策略判定需要走 SAF 时,通过该工厂创建 SAF 文件实例(Android 端注册)。
    /// </summary>
    public static Func<string, LintFile>? SafFileFactory { get; private set; }

    /// <summary>
    /// Creates an isolated configuration scope. The legacy static properties
    /// remain available for compatibility and are captured at this point.
    /// </summary>
    public static LintFileScope CreateScope(
        LintFileConfig? config = null,
        IPathPolicy? pathPolicy = null,
        Func<IShellExecutor>? shellExecutorFactory = null,
        Func<string, LintFile>? safFileFactory = null)
    {
        lock (Sync)
        {
            return new LintFileScope(
                new LintFileConfig { IoModel = (config ?? Config).IoModel },
                pathPolicy ?? PathPolicy,
                shellExecutorFactory ?? ShellExecutorFactory,
                safFileFactory ?? SafFileFactory);
        }
    }

    public static void Init(
        LintFileConfig? config = null,
        IPathPolicy? pathPolicy = null,
        Func<IShellExecutor>? shellExecutorFactory = null,
        Func<string, LintFile>? safFileFactory = null)
    {
        lock (Sync)
        {
            if (config != null) Config = config;
            if (pathPolicy != null) PathPolicy = pathPolicy;
            if (shellExecutorFactory != null) ShellExecutorFactory = shellExecutorFactory;
            if (safFileFactory != null) SafFileFactory = safFileFactory;
        }
    }

    /// <summary>
    /// 释放配置,恢复默认状态。
    /// </summary>
    public static void Destroy()
    {
        lock (Sync)
        {
            Config = new LintFileConfig();
            PathPolicy = CorePathPolicy.Instance;
            ShellExecutorFactory = () => throw new InvalidOperationException(
                "Shizuku 模式需要先配置 ShellExecutorFactory(Android 端 init 时会自动设置)");
            SafFileFactory = null;
        }
    }
}
